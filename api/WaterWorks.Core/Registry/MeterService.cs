using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Registry;

public interface IMeterService
{
    Task<PagedResult<MeterListItem>> SearchAsync(MeterQuery query, CancellationToken token);
    Task<MeterListItem> SaveAsync(Guid? id, MeterRequest request, CancellationToken token);
    Task AssignAsync(Guid consumerId, AssignMeterRequest request, CancellationToken token);

    /// <summary>Corrects an installation date or a starting reading that was typed wrong, until a bill or a charge has counted from it.</summary>
    Task CorrectInstallationAsync(Guid assignmentId, CorrectInstallationRequest request, CancellationToken token);

    /// <summary>Takes the meter off and charges the usage since the last bill. No later bill could: the next meter counts from its own reading.</summary>
    Task UnassignAsync(Guid assignmentId, UnassignMeterRequest request, CancellationToken token);
    Task<TakeOffPreview> PreviewUnassignAsync(Guid assignmentId, DateOnly? on, decimal? reading, CancellationToken token);
    Task<MeterListItem> SetConditionAsync(Guid id, MeterConditionRequest request, CancellationToken token);
    Task<IReadOnlyList<MeterConditionItem>> HistoryAsync(Guid id, CancellationToken token);
}

public sealed class MeterService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock, IReadingService readings) : IMeterService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<PagedResult<MeterListItem>> SearchAsync(MeterQuery query, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);
        var q = db.Meters.AsNoTracking().AsQueryable();
        if (Text.Clean(query.Search) is { } search)
            q = q.Where(m => m.MeterNo.Contains(search)
                || db.MeterAssignments.Any(a => a.MeterId == m.Id && a.ToDate == null && (a.Consumer.Name.Contains(search) || a.Consumer.AccountNo.Contains(search))));
        if (query.State is { } state) q = q.Where(m => m.MeterState == state);
        if (query.Free) q = q.Where(m => m.MeterState != MeterStatus.Defective && !db.MeterAssignments.Any(a => a.MeterId == m.Id && a.ToDate == null));

        var total = await q.CountAsync(token);
        var rows = await q.OrderBy(m => m.MeterNo).Skip((page - 1) * size).Take(size)
            .Select(m => new { m.Id, m.MeterNo, m.BrandId, Brand = m.Brand == null ? null : m.Brand.Name, m.Size, m.MeterState, m.Remarks }).ToListAsync(token);

        var ids = rows.Select(r => r.Id).ToList();
        var holders = (await db.MeterAssignments.AsNoTracking().Where(a => ids.Contains(a.MeterId) && a.ToDate == null)
            .Select(a => new { a.MeterId, a.ConsumerId, a.Consumer.Name, a.Consumer.AccountNo }).ToListAsync(token))
            .GroupBy(h => h.MeterId).ToDictionary(g => g.Key, g => g.First());

        var items = rows.Select(r => holders.TryGetValue(r.Id, out var h)
            ? new MeterListItem(r.Id, r.MeterNo, r.BrandId, r.Brand, r.Size, r.MeterState.ToString(), r.Remarks, h.ConsumerId, h.Name, h.AccountNo)
            : new MeterListItem(r.Id, r.MeterNo, r.BrandId, r.Brand, r.Size, r.MeterState.ToString(), r.Remarks, null, null, null)).ToList();
        return new PagedResult<MeterListItem>(items, total, page, size);
    }

    public async Task<MeterListItem> SaveAsync(Guid? id, MeterRequest request, CancellationToken token)
    {
        var meterNo = Text.Required(request.MeterNo, "Meter number", 50);
        var row = id is null ? new Meter() : await db.Meters.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The meter");
        if (await db.Meters.AnyAsync(x => x.MeterNo == meterNo && x.Id != row.Id, token)) throw new RuleException($"Meter number {meterNo} already exists.");
        if (request.BrandId is { } brandId && !await db.MeterBrands.AnyAsync(b => b.Id == brandId, token)) throw new RuleException("Choose a meter brand from the list.");

        row.MeterNo = meterNo;
        row.BrandId = request.BrandId;
        row.Size = Text.Optional(request.Size, "Size", 16);
        row.Remarks = Text.Optional(request.Remarks, "Remarks", 500);
        if (id is null) db.Meters.Add(row);
        await uow.CommitChangesAsync("", token);
        return (await SearchAsync(new MeterQuery(Search: meterNo, PageSize: 5), token)).Items.First(m => m.Id == row.Id);
    }

    public async Task AssignAsync(Guid consumerId, AssignMeterRequest request, CancellationToken token)
    {
        var consumer = await db.Consumers.FirstOrDefaultAsync(c => c.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        var meter = await db.Meters.FirstOrDefaultAsync(m => m.Id == request.MeterId, token) ?? throw new RuleException("Choose the meter.");
        if (consumer.ConsumerState == ConsumerStatus.Closed) throw new RuleException("This account is closed.");
        if (meter.MeterState == MeterStatus.Defective) throw new RuleException("This meter is marked defective.");
        if (request.InitialReading < 0) throw new RuleException("The initial reading can't be negative.");
        if (await db.MeterAssignments.AnyAsync(a => a.MeterId == meter.Id && a.ToDate == null, token)) throw new RuleException($"Meter {meter.MeterNo} is already on another consumer.");
        if (await db.MeterAssignments.AnyAsync(a => a.ConsumerId == consumerId && a.ToDate == null, token)) throw new RuleException("This consumer already has a meter. Remove it first.");

        db.MeterAssignments.Add(new MeterAssignment
        {
            ConsumerId = consumerId, MeterId = meter.Id, FromDate = request.FromDate, InitialReading = request.InitialReading,
        });
        meter.MeterState = MeterStatus.Installed;
        await uow.CommitChangesAsync("", token);
    }

    public async Task CorrectInstallationAsync(Guid assignmentId, CorrectInstallationRequest request, CancellationToken token)
    {
        var assignment = await db.MeterAssignments.FirstOrDefaultAsync(a => a.Id == assignmentId, token) ?? throw new NotFoundException("The meter assignment");
        if (assignment.ToDate is not null) throw new RuleException("This meter was already removed, so its installation can't change.");
        if (request.InitialReading < 0) throw new RuleException("The starting reading can't be negative.");
        if (decimal.Round(request.InitialReading, 3) != request.InitialReading) throw new RuleException("A reading can have at most three decimals.");
        var (oldDate, oldReading) = (assignment.FromDate, assignment.InitialReading);
        if (request.InitialReading == oldReading && request.FromDate == oldDate) return;
        if (request.FromDate != oldDate) await CheckInstalledOnAsync(assignment, request.FromDate, token);

        // Money already counted from it: a cut, a move that settled the old place, or a final bill.
        if (await db.DisconnectionOrders.AnyAsync(o => o.MeterAssignmentId == assignmentId && o.FinalReading != null, token))
            throw new RuleException("The usage of this meter was already charged at a disconnection, so its installation can't change. Correct the charge with a credit or debit memo.");
        if (await db.ConnectionTransfers.AnyAsync(t => t.ConsumerId == assignment.ConsumerId && t.LastUsage != null && t.NewMeterId == null && t.MovedOn == assignment.FromDate, token))
            throw new RuleException("This meter started here at the reading charged when the connection moved, so its installation can't change. Correct the charge with a credit or debit memo.");
        if (await db.Bills.AnyAsync(b => b.BillState != BillStatus.Draft && db.Readings.Any(r => r.Id == b.ReadingId && r.MeterAssignmentId == assignmentId), token))
            throw new RuleException("A posted bill already counted from this installation, so it can't change. Correct the bill with a credit or debit memo.");

        assignment.FromDate = request.FromDate;
        assignment.InitialReading = request.InitialReading;
        if (request.InitialReading != oldReading) await readings.RecountAsync(assignment, token); // the date alone changes no usage
        // The application keeps a copy of what was typed when the meter was installed.
        var application = await db.ServiceApplications.FirstOrDefaultAsync(a => a.ConsumerId == assignment.ConsumerId && a.MeterId == assignment.MeterId && a.InstalledOn == oldDate, token);
        if (application is not null) { application.InstalledOn = request.FromDate; application.InitialReading = request.InitialReading; }
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("Someone else just changed this meter or its readings. Reload the page."); }
    }

    /// <summary>The meter can't have been installed in the future, after it was read here, or while it or this consumer's last meter was still elsewhere.</summary>
    private async Task CheckInstalledOnAsync(MeterAssignment assignment, DateOnly on, CancellationToken token)
    {
        if (on > LocalClock.Today(clock)) throw new RuleException("The installation can't be dated in the future.");
        var read = await db.Readings.Where(r => r.MeterAssignmentId == assignment.Id && r.CurrentReading != null && r.ReadOn != null
            && (r.ReadingState == ReadingStatus.Entered || r.ReadingState == ReadingStatus.Approved)).MinAsync(r => r.ReadOn, token);
        if (read is { } first && on > first) throw new RuleException($"This meter was already read on {Day(first)}, so it can't have been installed after that.");
        var removed = await db.MeterAssignments.Where(a => a.Id != assignment.Id && a.ToDate != null && a.FromDate <= assignment.FromDate
            && (a.ConsumerId == assignment.ConsumerId || a.MeterId == assignment.MeterId)).MaxAsync(a => a.ToDate, token);
        if (removed is { } last && on < last) throw new RuleException($"The installation can't be before {Day(last)}, when this consumer's last meter, or this meter at its last consumer, was taken off.");

        static string Day(DateOnly d) => d.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<MeterListItem> SetConditionAsync(Guid id, MeterConditionRequest request, CancellationToken token)
    {
        var meter = await db.Meters.FirstOrDefaultAsync(m => m.Id == id, token) ?? throw new NotFoundException("The meter");
        var reason = Text.Required(request.Reason, "Reason", 300);
        var before = meter.MeterState;
        if (request.Defective)
        {
            if (before == MeterStatus.Defective) throw new RuleException($"Meter {meter.MeterNo} is already marked faulty.");
            if (before == MeterStatus.Installed) throw new RuleException($"Meter {meter.MeterNo} is on a consumer. Remove it from the consumer first, marking it faulty.");
            meter.MeterState = MeterStatus.Defective;
        }
        else
        {
            if (before is not (MeterStatus.Defective or MeterStatus.Removed)) throw new RuleException($"Meter {meter.MeterNo} is not marked faulty.");
            meter.MeterState = MeterStatus.InStock;
        }
        Log(meter, before, reason);
        await uow.CommitChangesAsync("", token);
        return (await SearchAsync(new MeterQuery(Search: meter.MeterNo, PageSize: 5), token)).Items.First(m => m.Id == meter.Id);
    }

    public async Task<IReadOnlyList<MeterConditionItem>> HistoryAsync(Guid id, CancellationToken token)
    {
        if (!await db.Meters.AsNoTracking().AnyAsync(m => m.Id == id, token)) throw new NotFoundException("The meter");
        var rows = await db.MeterConditionLogs.AsNoTracking().Where(l => l.MeterId == id).OrderByDescending(l => l.ChangedAt).ThenByDescending(l => l.CreatedAt).ToListAsync(token);
        return rows.Select(l => new MeterConditionItem(l.Id, l.ChangedAt, l.FromState.ToString(), l.ToState.ToString(), l.Reason, l.ChangedBy)).ToList();
    }

    /// <summary>A working meter that comes off a consumer is stock again, ready for the next one. Either way its history says where it came from.</summary>
    internal static void TakeOff(WaterWorksContext db, ICurrentUser user, TimeProvider clock, MeterAssignment assignment, bool defective)
    {
        var before = assignment.Meter.MeterState;
        assignment.Meter.MeterState = defective ? MeterStatus.Defective : MeterStatus.InStock;
        var from = $"{assignment.Consumer.Name} ({assignment.Consumer.AccountNo})";
        var reason = defective ? $"Found faulty when taken off {from}." : $"Taken off {from}, working.";
        Log(db, user, clock, assignment.Meter, before, reason.Length > 300 ? reason[..300] : reason);
    }

    private void Log(Meter meter, MeterStatus from, string reason) => Log(db, user, clock, meter, from, reason);

    /// <summary>Writes the audit line for a change of condition: who, when, from what to what, and why.</summary>
    private static void Log(WaterWorksContext db, ICurrentUser user, TimeProvider clock, Meter meter, MeterStatus from, string reason) => db.MeterConditionLogs.Add(new MeterConditionLog
    {
        MeterId = meter.Id, FromState = from, ToState = meter.MeterState, Reason = reason,
        ChangedByUserId = user.UserId, ChangedBy = user.Name ?? "Unknown", ChangedAt = clock.GetUtcNow().UtcDateTime,
    });

    public async Task UnassignAsync(Guid assignmentId, UnassignMeterRequest request, CancellationToken token)
    {
        var assignment = await db.MeterAssignments.Include(a => a.Meter).Include(a => a.Consumer).FirstOrDefaultAsync(a => a.Id == assignmentId, token) ?? throw new NotFoundException("The meter assignment");
        if (assignment.ToDate is not null) throw new RuleException("This meter was already removed.");
        if (request.ToDate < assignment.FromDate) throw new RuleException("The removal date can't be before the installation date.");
        if (request.ToDate > LocalClock.Today(clock)) throw new RuleException("The removal can't be dated in the future.");
        if (await db.BillingPeriods.AnyAsync(p => p.IsLocked && p.Year == request.ToDate.Year && p.Month == request.ToDate.Month, token))
            throw new RuleException($"{request.ToDate.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} is locked, so the removal can't be dated in it.");
        if (request.FinalReading is { } final && final < assignment.InitialReading) throw new RuleException("The final reading can't be below the initial reading.");

        assignment.FinalReading = request.FinalReading;
        await SettleUsageAsync(db, user, clock, assignment, request.ToDate, request.FinalReading, request.UnreadableReason, token);
        assignment.ToDate = request.ToDate;
        TakeOff(db, user, clock, assignment, request.Defective);
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("Someone else just took this meter off. Reload the page."); }
    }

    /// <summary>
    /// Charges what was used since the last bill, in place of the readings no bill has used yet. A meter that can't be read
    /// is settled at the last reading known, since it won't be read again here. Returns the amount; the caller saves.
    /// </summary>
    internal static async Task<decimal> SettleUsageAsync(WaterWorksContext db, ICurrentUser user, TimeProvider clock, MeterAssignment assignment, DateOnly on, decimal? reading, string? unreadableReason, CancellationToken token)
    {
        var consumer = assignment.Consumer;
        var charge = await FinalCharge.WorkOutAsync(db, consumer, on, reading, token);
        if (!charge.NeedsReading) return 0m; // a flat rate: nothing is billed by reading
        if (reading is null)
        {
            assignment.UnreadableReason = Text.Optional(unreadableReason, "The reason", 200) ?? throw new RuleException("Enter the meter reading, or say why the meter could not be read.");
            assignment.FinalReading = charge.LastReading;
            charge = await FinalCharge.WorkOutAsync(db, consumer, on, charge.LastReading, token);
        }

        assignment.LastUsage = charge.Usage; assignment.LastCharge = charge.Amount;
        assignment.LastChargeDetail = charge.Detail is { Length: > 2000 } d ? d[..2000] : charge.Detail;
        var meterNo = assignment.Meter.MeterNo;
        if (charge.Amount > 0)
        {
            var entry = new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = consumer.Id, EntryDate = on, Kind = LedgerEntryKind.Bill, Reference = $"Meter {meterNo}", Debit = charge.Amount,
                Description = $"Last usage of meter {meterNo}, {charge.From:0.###} to {assignment.FinalReading:0.###} ({charge.Usage:0.###} m³)",
            };
            db.LedgerEntries.Add(entry);
            assignment.LastChargeEntryId = entry.Id;
        }
        await charge.TakeBackCoveredAsync(db, consumer.Id, $"Charged when meter {meterNo} was taken off.", user.UserId, clock.GetUtcNow().UtcDateTime, token);
        return charge.Amount;
    }

    public async Task<TakeOffPreview> PreviewUnassignAsync(Guid assignmentId, DateOnly? on, decimal? reading, CancellationToken token)
    {
        var assignment = await db.MeterAssignments.AsNoTracking().Include(a => a.Consumer).FirstOrDefaultAsync(a => a.Id == assignmentId, token) ?? throw new NotFoundException("The meter assignment");
        if (assignment.ToDate is not null) throw new RuleException("This meter was already removed.");
        var charge = await FinalCharge.WorkOutAsync(db, assignment.Consumer, on ?? LocalClock.Today(clock), reading, token);
        return Describe(charge);
    }

    internal static TakeOffPreview Describe(FinalCharge charge) => new(charge.NeedsReading, charge.From, charge.LastReading, charge.Usage,
        charge.Computation?.Lines.Select(l => new FinalChargeLine(l.Description, l.Amount)).ToList() ?? [], charge.Amount);
}
