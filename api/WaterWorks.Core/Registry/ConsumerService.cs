using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Numbering;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Registry;

public interface IConsumerService
{
    Task<PagedResult<ConsumerListItem>> SearchAsync(ConsumerQuery query, bool includeBalance, CancellationToken token);
    Task<ConsumerDetail> GetAsync(Guid id, bool includeBalance, CancellationToken token);

    /// <summary>The consumer's ledger entries that match, newest first.</summary>
    Task<PagedResult<LedgerLine>> LedgerAsync(Guid id, LedgerQuery query, CancellationToken token);
    Task<ConsumerDetail> CreateAsync(ConsumerRequest request, CancellationToken token);
    Task<ConsumerDetail> UpdateAsync(Guid id, ConsumerRequest request, CancellationToken token);
    Task<ConsumerDetail> AddOpeningBalanceAsync(Guid id, OpeningBalanceRequest request, CancellationToken token);

    /// <summary>Marks two accounts as connections of one owner. Accounts already linked to either join them.</summary>
    Task<ConsumerDetail> LinkConnectionAsync(Guid id, Guid otherId, CancellationToken token);

    /// <summary>Takes this account out of its owner's connections; the others stay linked.</summary>
    Task<ConsumerDetail> UnlinkConnectionAsync(Guid id, CancellationToken token);
}

public sealed class ConsumerService(IUnitOfWorkService uow, INumberSeriesService numbers, TimeProvider clock) : IConsumerService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxPageSize = 100;

    public async Task<PagedResult<ConsumerListItem>> SearchAsync(ConsumerQuery query, bool includeBalance, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var q = db.Consumers.AsNoTracking().AsQueryable();

        if (Text.Clean(query.Search) is { } search)
            q = q.Where(c => c.Name.Contains(search) || c.AccountNo.Contains(search) || (c.Address != null && c.Address.Contains(search))
                || db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null && a.Meter.MeterNo.Contains(search)));
        if (query.BarangayId is { } b) q = q.Where(c => c.BarangayId == b);
        if (query.ZoneId is { } z) q = q.Where(c => c.ZoneId == z);
        if (query.RouteId is { } r) q = q.Where(c => c.RouteId == r);
        if (query.ClassificationId is { } k) q = q.Where(c => c.ClassificationId == k);
        if (query.State is { } s) q = q.Where(c => c.ConsumerState == s);

        var total = await q.CountAsync(token);
        var rows = await q.OrderBy(c => c.Route.Zone.Barangay.Name).ThenBy(c => c.Route.Zone.SortOrder).ThenBy(c => c.Route.Zone.Name).ThenBy(c => c.Route.SortOrder).ThenBy(c => c.Route.Name).ThenBy(c => c.Sequence).ThenBy(c => c.AccountNo)
            .Skip((page - 1) * size).Take(size)
            .Select(c => new
            {
                c.Id, c.AccountNo, c.Name, c.Address, c.Sequence, c.ConsumerState,
                Classification = c.Classification.Name,
                Barangay = c.Route.Zone.Barangay.Name, Zone = c.Route.Zone.Name, Route = c.Route.Name,
            }).ToListAsync(token);

        var ids = rows.Select(x => x.Id).ToList();
        var meters = await db.MeterAssignments.AsNoTracking().Where(a => ids.Contains(a.ConsumerId) && a.ToDate == null)
            .Select(a => new { a.ConsumerId, a.Meter.MeterNo }).ToListAsync(token);
        var meterOf = meters.GroupBy(m => m.ConsumerId).ToDictionary(g => g.Key, g => g.First().MeterNo);
        var balances = includeBalance ? await BalancesAsync(ids, token) : null;

        var items = rows.Select(x => new ConsumerListItem(
            x.Id, x.AccountNo, x.Name, x.Address, x.Classification, x.Barangay, x.Zone, x.Route, x.Sequence,
            x.ConsumerState.ToString(), meterOf.GetValueOrDefault(x.Id),
            balances is null ? null : balances.GetValueOrDefault(x.Id))).ToList();
        return new PagedResult<ConsumerListItem>(items, total, page, size);
    }

    public async Task<ConsumerDetail> GetAsync(Guid id, bool includeBalance, CancellationToken token)
    {
        var c = await db.Consumers.AsNoTracking()
            .Include(x => x.Classification).Include(x => x.Route).ThenInclude(r => r.Zone).ThenInclude(z => z.Barangay)
            .FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The consumer");

        var meters = await db.MeterAssignments.AsNoTracking().Where(a => a.ConsumerId == id)
            .OrderByDescending(a => a.FromDate)
            .Select(a => new MeterHistoryItem(a.Id, a.MeterId, a.Meter.MeterNo, a.Meter.Brand == null ? null : a.Meter.Brand.Name, a.Meter.Size,
                a.FromDate, a.ToDate, a.InitialReading, a.FinalReading, a.LastCharge, a.UnreadableReason)).ToListAsync(token);

        decimal? balance = null;
        bool? hasOpening = null;
        if (includeBalance)
        {
            balance = (await BalancesAsync([id], token)).GetValueOrDefault(id);
            hasOpening = await db.LedgerEntries.AnyAsync(l => l.ConsumerId == id && l.Kind == LedgerEntryKind.Opening, token);
        }

        var route = c.Route; var zone = route.Zone;
        return new ConsumerDetail(c.Id, c.AccountNo, c.Name, c.Address, c.ContactNo, c.Email, c.CareOf,
            c.ClassificationId, c.Classification.Name, zone.BarangayId, zone.Barangay.Name, zone.Id, zone.Name, route.Id, route.Name,
            c.Sequence, c.ConsumerState.ToString(), c.Latitude, c.Longitude, c.Notes, meters, balance, hasOpening, c.PenaltyExempt, c.FlatRateAmount, c.VatExempt,
            await ConnectionsAsync(c, includeBalance, token), c.NoInterruptionEmails);
    }

    public async Task<PagedResult<LedgerLine>> LedgerAsync(Guid id, LedgerQuery query, CancellationToken token)
    {
        if (!await db.Consumers.AnyAsync(c => c.Id == id, token)) throw new NotFoundException("The consumer");
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var q = Matching(db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == id), query);
        var total = await q.CountAsync(token);
        // The id settles entries saved together, so none is repeated or skipped between pages.
        var rows = await q.OrderByDescending(l => l.EntryDate).ThenByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id).Skip((page - 1) * size).Take(size)
            .Select(l => new LedgerLine(l.Id, l.EntryDate, l.Kind.ToString(), l.Description, l.Reference, l.Debit, l.Credit)).ToListAsync(token);
        return new PagedResult<LedgerLine>(rows, total, page, size);
    }

    /// <summary>The entries a ledger filter keeps; the page and its export share it.</summary>
    internal static IQueryable<LedgerEntry> Matching(IQueryable<LedgerEntry> entries, LedgerQuery query)
    {
        if (query.From is { } from) entries = entries.Where(l => l.EntryDate >= from);
        if (query.To is { } to) entries = entries.Where(l => l.EntryDate <= to);
        if (query.Kind is { } kind) entries = entries.Where(l => l.Kind == kind);
        if (Text.Clean(query.Search) is { } search) entries = entries.Where(l => l.Description.Contains(search) || (l.Reference != null && l.Reference.Contains(search)));
        return entries;
    }

    private async Task<IReadOnlyList<ConnectionItem>> ConnectionsAsync(Consumer consumer, bool includeBalance, CancellationToken token)
    {
        if (consumer.OwnerGroupId is not { } group) return [];
        var rows = await db.Consumers.AsNoTracking().Where(c => c.OwnerGroupId == group && c.Id != consumer.Id).OrderBy(c => c.AccountNo)
            .Select(c => new
            {
                c.Id, c.AccountNo, c.Name, c.Address, Classification = c.Classification.Name, c.ConsumerState,
                MeterNo = c.MeterAssignments.Where(a => a.ToDate == null).Select(a => a.Meter.MeterNo).FirstOrDefault(),
            }).ToListAsync(token);
        var balances = includeBalance ? await BalancesAsync(rows.Select(r => r.Id).ToList(), token) : null;
        return rows.Select(r => new ConnectionItem(r.Id, r.AccountNo, r.Name, r.Address, r.Classification, r.ConsumerState.ToString(), r.MeterNo,
            balances is null ? null : balances.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<ConsumerDetail> LinkConnectionAsync(Guid id, Guid otherId, CancellationToken token)
    {
        if (id == otherId) throw new RuleException("Choose another account to link.");
        var consumer = await db.Consumers.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The consumer");
        await JoinAsync(consumer, otherId, token);
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, includeBalance: true, token);
    }

    public async Task<ConsumerDetail> UnlinkConnectionAsync(Guid id, CancellationToken token)
    {
        var consumer = await db.Consumers.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The consumer");
        if (consumer.OwnerGroupId is not { } group) throw new RuleException("This account is not linked to another one.");
        var others = await db.Consumers.Where(c => c.OwnerGroupId == group && c.Id != id).ToListAsync(token);
        consumer.OwnerGroupId = null;
        if (others.Count == 1) others[0].OwnerGroupId = null; // a group of one links nothing
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, includeBalance: true, token);
    }

    private async Task JoinAsync(Consumer consumer, Guid otherId, CancellationToken token)
    {
        var other = await db.Consumers.FirstOrDefaultAsync(x => x.Id == otherId, token) ?? throw new RuleException("Choose the account to link from the list.");
        if (consumer.OwnerGroupId is { } same && same == other.OwnerGroupId) throw new RuleException($"Account {other.AccountNo} is already linked to this one.");
        var group = consumer.OwnerGroupId ?? other.OwnerGroupId ?? Guid.CreateVersion7();
        if (other.OwnerGroupId is { } joining && joining != group)
            foreach (var member in await db.Consumers.Where(c => c.OwnerGroupId == joining).ToListAsync(token)) member.OwnerGroupId = group;
        consumer.OwnerGroupId = group;
        other.OwnerGroupId = group;
    }

    public async Task<ConsumerDetail> CreateAsync(ConsumerRequest request, CancellationToken token)
    {
        var consumer = new Consumer();
        await ApplyAsync(consumer, request, isNew: true, token);
        if (request.ConnectionOfId is { } ownerAccount) await JoinAsync(consumer, ownerAccount, token);
        db.Consumers.Add(consumer);
        if (request.Opening is { } opening) await AddBeginningAsync(consumer, opening, token);
        await SaveAsync(token); // one save: the consumer with its beginning entry, or nothing
        return await GetAsync(consumer.Id, includeBalance: true, token);
    }

    public async Task<ConsumerDetail> UpdateAsync(Guid id, ConsumerRequest request, CancellationToken token)
    {
        var consumer = await db.Consumers.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The consumer");
        await ApplyAsync(consumer, request, isNew: false, token);
        await SaveAsync(token);
        return await GetAsync(id, includeBalance: true, token);
    }

    public async Task<ConsumerDetail> AddOpeningBalanceAsync(Guid id, OpeningBalanceRequest request, CancellationToken token)
    {
        CheckAmount(request.Amount);
        if (!await db.Consumers.AnyAsync(c => c.Id == id, token)) throw new NotFoundException("The consumer");
        if (await db.LedgerEntries.AnyAsync(e => e.ConsumerId == id && e.Kind == LedgerEntryKind.Opening, token))
            throw new RuleException("This consumer already has an opening balance. Correct it with a debit or credit memo.");

        db.LedgerEntries.Add(BeginningEntry.OpeningBalance(id, request.Date, request.Amount,
            Text.Optional(request.Description, "Description", 300) ?? "Opening balance"));
        await uow.CommitChangesAsync("", token);
        return await GetAsync(id, includeBalance: true, token);
    }

    private static void CheckAmount(decimal amount)
    {
        if (amount == 0) throw new RuleException("The opening balance can't be zero.");
        if (decimal.Round(amount, 2) != amount) throw new RuleException("The opening balance can have at most two decimals.");
    }

    private async Task AddBeginningAsync(Consumer consumer, OpeningEntryRequest r, CancellationToken token)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (Text.Optional(r.MeterNo, "Meter number", 50) is { } meterNo)
        {
            if (r.LastReading is < 0) throw new RuleException("The last reading can't be negative.");
            if (await db.Meters.AnyAsync(m => m.MeterNo == meterNo, token)) throw new RuleException($"Meter number {meterNo} already exists.");
            if (r.BrandId is { } brandId && !await db.MeterBrands.AnyAsync(b => b.Id == brandId, token)) throw new RuleException("Choose a meter brand from the list.");
            var (meter, assignment) = BeginningEntry.NewMeter(consumer.Id, consumer.ConsumerState, meterNo, r.BrandId,
                Text.Optional(r.MeterSize, "Meter size", 16), r.LastReading ?? 0, r.LastReadingDate ?? today);
            db.Meters.Add(meter);
            db.MeterAssignments.Add(assignment);
        }
        else if (r.LastReading is not null || r.BrandId is not null || Text.Clean(r.MeterSize) is not null)
            throw new RuleException("Enter the meter number for this reading.");

        if (r.Balance is { } balance && balance != 0)
        {
            CheckAmount(balance);
            var asOf = r.BalanceDate ?? throw new RuleException("Enter the date the balance is as of.");
            db.LedgerEntries.Add(BeginningEntry.OpeningBalance(consumer.Id, asOf, balance));
        }
    }

    private async Task ApplyAsync(Consumer consumer, ConsumerRequest r, bool isNew, CancellationToken token)
    {
        var name = Text.Required(r.Name, "Name", 200);
        var classification = await db.Classifications.FirstOrDefaultAsync(x => x.Id == r.ClassificationId, token) ?? throw new RuleException("Choose the classification.");
        var route = await db.Routes.Include(x => x.Zone).FirstOrDefaultAsync(x => x.Id == r.RouteId, token) ?? throw new RuleException("Choose the route.");
        if ((isNew || consumer.ClassificationId != classification.Id) && !classification.IsActive) throw new RuleException("This classification is inactive.");
        if ((isNew || consumer.RouteId != route.Id) && !route.IsActive) throw new RuleException("This route is inactive.");
        if (r.Latitude is < -90 or > 90) throw new RuleException("Latitude must be between -90 and 90.");
        if (r.Longitude is < -180 or > 180) throw new RuleException("Longitude must be between -180 and 180.");
        if (r.Sequence is < 0) throw new RuleException("The sequence can't be negative.");

        var accountNo = Text.Optional(r.AccountNo, "Account number", 32);
        if (accountNo is null)
        {
            if (!isNew) throw new RuleException("Account number is required.");
            accountNo = await BeginningEntry.NextAccountNoAsync(db, numbers, null, token);
        }
        if (await db.Consumers.AnyAsync(x => x.AccountNo == accountNo && x.Id != consumer.Id, token))
            throw new RuleException($"Account number {accountNo} is already used.");

        var routeChanged = isNew || consumer.RouteId != route.Id;
        consumer.AccountNo = accountNo;
        consumer.Name = name;
        consumer.Address = Text.Optional(r.Address, "Address", 300);
        consumer.ContactNo = Text.Optional(r.ContactNo, "Contact number", 50);
        // One kept from before emails were checked doesn't stop the rest from being saved.
        if (isNew || Text.Clean(r.Email) != consumer.Email) consumer.Email = Text.Email(r.Email);
        consumer.CareOf = Text.Optional(r.CareOf, "Care of", 200);
        consumer.Notes = Text.Optional(r.Notes, "Notes", 1000);
        consumer.PenaltyExempt = r.PenaltyExempt;
        consumer.VatExempt = r.VatExempt;
        consumer.NoInterruptionEmails = r.NoInterruptionEmails ?? consumer.NoInterruptionEmails;
        if (r.FlatRateAmount is { } flat && (flat <= 0 || decimal.Round(flat, 2) != flat)) throw new RuleException("The flat rate must be more than 0, with at most two decimals. Leave it empty for a metered consumer.");
        consumer.FlatRateAmount = r.FlatRateAmount;
        consumer.ClassificationId = classification.Id;
        consumer.RouteId = route.Id;
        consumer.ZoneId = route.ZoneId;
        consumer.BarangayId = route.Zone.BarangayId;
        consumer.Latitude = r.Latitude;
        consumer.Longitude = r.Longitude;
        consumer.Sequence = r.AfterConsumerId is { } after ? await PlaceAfterAsync(consumer.Id, route.Id, after, token)
            : r.Sequence is > 0 ? r.Sequence.Value
            : routeChanged || consumer.Sequence == 0 ? await NextSequenceAsync(route.Id, token) : consumer.Sequence;
    }

    private async Task<int> NextSequenceAsync(Guid routeId, CancellationToken token) =>
        WalkingOrder.Next(await db.Consumers.Where(c => c.RouteId == routeId).MaxAsync(c => (int?)c.Sequence, token) ?? 0);

    /// <summary>
    /// A number between the neighbor and the next one on the route. When there is no room, the route is
    /// numbered again in tens, in the same order; that is saved together with the consumer.
    /// </summary>
    private async Task<int> PlaceAfterAsync(Guid consumerId, Guid routeId, Guid afterId, CancellationToken token)
    {
        var stops = await db.Consumers.Where(c => c.RouteId == routeId && c.ConsumerState != ConsumerStatus.Closed && c.Id != consumerId)
            .OrderBy(c => c.Sequence).ThenBy(c => c.AccountNo).ToListAsync(token);
        var at = stops.FindIndex(c => c.Id == afterId);
        if (at < 0) throw new RuleException("Choose the neighbor from the consumers on this route.");
        if (at == stops.Count - 1) return await NextSequenceAsync(routeId, token);

        var gap = stops[at + 1].Sequence - stops[at].Sequence;
        if (gap >= 2) return stops[at].Sequence + gap / 2;
        for (var i = 0; i < stops.Count; i++) stops[i].Sequence = (i <= at ? i + 1 : i + 2) * WalkingOrder.Step;
        return (at + 2) * WalkingOrder.Step;
    }

    private async Task SaveAsync(CancellationToken token)
    {
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException(NumberSeriesService.ConcurrencyMessage); }
    }

    /// <summary>Balance = debits minus credits of the consumers' ledgers.</summary>
    private async Task<Dictionary<Guid, decimal>> BalancesAsync(List<Guid> ids, CancellationToken token) =>
        await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.ConsumerId))
            .GroupBy(l => l.ConsumerId)
            .Select(g => new { Id = g.Key, Balance = g.Sum(l => l.Debit) - g.Sum(l => l.Credit) })
            .ToDictionaryAsync(x => x.Id, x => x.Balance, token);
}
