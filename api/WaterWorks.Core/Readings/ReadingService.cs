using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Readings;

public interface IReadingService
{
    /// <summary>The reading sheet of a route for a period: every active consumer in reading order, with what to compare against.</summary>
    Task<ReadingSheet> GetSheetAsync(Guid periodId, Guid routeId, CancellationToken token);

    /// <summary>The same rows for the active consumers of any route whose account number, name or meter number has the text. Only the first ones of many.</summary>
    Task<ReadingFind> FindAsync(Guid periodId, string? search, CancellationToken token);

    /// <summary>Saves readings (one or a whole route). An entry that can't be saved is reported and the rest still are.</summary>
    Task<IReadOnlyList<CaptureOutcome>> CaptureAsync(CaptureRequest request, CancellationToken token);

    /// <summary>
    /// Works out the readings of a meter again after its starting reading was corrected. Refused when one is approved or its
    /// month is locked. The caller saves.
    /// </summary>
    Task RecountAsync(MeterAssignment assignment, CancellationToken token);

    Task<PagedResult<ReadingListItem>> SearchAsync(ReadingQuery query, CancellationToken token);
    Task<IReadOnlyList<ReviewOutcome>> ApproveAsync(IReadOnlyList<Guid> ids, CancellationToken token);
    Task<IReadOnlyList<ReviewOutcome>> RejectAsync(IReadOnlyList<Guid> ids, string? reason, CancellationToken token);
}

public static class ReadingSettings
{
    /// <summary>A reading is flagged when the consumption is more than this many times the consumer's average.</summary>
    public const string HighFactor = "readings.high-consumption-factor";
    public const decimal HighFactorDefault = 2m;

    /// <summary>...and at least this many cubic metres, so a small consumer going from 2 to 5 is not flagged.</summary>
    public const string HighMinVolume = "readings.high-consumption-min-volume";
    public const decimal HighMinVolumeDefault = 10m;

    /// <summary>How many of the consumer's last approved readings make the average.</summary>
    public const int AverageOf = 3;

    public static async Task<decimal> ReadAsync(WaterWorksContext db, string key, decimal fallback, CancellationToken token)
    {
        var value = await db.LocationSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(token);
        return decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;
    }
}

public sealed class ReadingService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock) : IReadingService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxFound = 50;
    private DateOnly Today => LocalClock.Today(clock);
    private static int Ordinal(int year, int month) => year * 12 + month;

    // ── Sheet ──────────────────────────────────────────────────────────────────────────────────────

    public async Task<ReadingSheet> GetSheetAsync(Guid periodId, Guid routeId, CancellationToken token)
    {
        var period = await db.BillingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == periodId, token) ?? throw new NotFoundException("The billing period");
        var route = await db.Routes.AsNoTracking().FirstOrDefaultAsync(r => r.Id == routeId, token) ?? throw new NotFoundException("The route");

        var consumers = await db.Consumers.AsNoTracking().Where(c => c.RouteId == routeId && c.ConsumerState == ConsumerStatus.Active)
            .OrderBy(c => c.Sequence).ThenBy(c => c.AccountNo).ToListAsync(token);
        return new ReadingSheet(new SheetPeriod(period.Id, period.Name, period.IsLocked), route.Id, route.Name, await RowsAsync(period, consumers, _ => null, token));
    }

    public async Task<ReadingFind> FindAsync(Guid periodId, string? search, CancellationToken token)
    {
        var period = await db.BillingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == periodId, token) ?? throw new NotFoundException("The billing period");
        var sheetPeriod = new SheetPeriod(period.Id, period.Name, period.IsLocked);
        if (Text.Clean(search) is not { } text) return new ReadingFind(sheetPeriod, [], false);

        var found = await db.Consumers.AsNoTracking().Include(c => c.Route).ThenInclude(r => r.Zone).ThenInclude(z => z.Barangay)
            .Where(c => c.ConsumerState == ConsumerStatus.Active)
            .Where(c => c.AccountNo.Contains(text) || c.Name.Contains(text) || db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null && a.Meter.MeterNo.Contains(text)))
            .OrderBy(c => c.Route.Zone.SortOrder).ThenBy(c => c.Route.Zone.Name).ThenBy(c => c.Route.SortOrder).ThenBy(c => c.Route.Name).ThenBy(c => c.Sequence).ThenBy(c => c.AccountNo)
            .Take(MaxFound + 1).ToListAsync(token);
        var rows = await RowsAsync(period, found.Take(MaxFound).ToList(), c => $"{c.Route.Zone.Barangay.Name} · {c.Route.Zone.Name} · {c.Route.Name}", token);
        return new ReadingFind(sheetPeriod, rows, found.Count > MaxFound);
    }

    private async Task<List<SheetRow>> RowsAsync(BillingPeriod period, List<Consumer> consumers, Func<Consumer, string?> routeOf, CancellationToken token)
    {
        var ids = consumers.Select(c => c.Id).ToList();

        var assignments = (await db.MeterAssignments.AsNoTracking().Include(a => a.Meter).Where(a => ids.Contains(a.ConsumerId) && a.ToDate == null).ToListAsync(token))
            .GroupBy(a => a.ConsumerId).ToDictionary(g => g.Key, g => g.First());
        var readings = (await db.Readings.AsNoTracking().Where(r => r.BillingPeriodId == period.Id && ids.Contains(r.ConsumerId)).ToListAsync(token))
            .ToDictionary(r => r.ConsumerId);
        var previous = await PreviousReadingsAsync(assignments.Values.ToList(), Ordinal(period.Year, period.Month), token);
        var averages = await AveragesAsync(ids, Ordinal(period.Year, period.Month), token);

        return consumers.Select(c =>
        {
            assignments.TryGetValue(c.Id, out var a);
            readings.TryGetValue(c.Id, out var r);
            return new SheetRow(
                c.Id, c.AccountNo, c.Name, c.Address, c.Sequence, a?.Meter.MeterNo, a?.Meter.Size, a?.Id, a is not null,
                a is null ? null : previous.GetValueOrDefault(a.Id), averages.GetValueOrDefault(c.Id),
                r?.Id, r?.CurrentReading, r?.Consumption, r?.ReadingState.ToString() ?? "None", FlagNames(r?.Flags ?? ReadingFlags.None),
                r?.Remarks, r?.UnreadReason, r?.RejectionReason, routeOf(c));
        }).ToList();
    }

    // ── Capture ────────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<CaptureOutcome>> CaptureAsync(CaptureRequest request, CancellationToken token)
    {
        var period = await db.BillingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.BillingPeriodId, token) ?? throw new NotFoundException("The billing period");
        if (period.IsLocked) throw new RuleException($"{period.Name} is locked, so readings can't be changed.");
        if (request.Entries.Count == 0) throw new RuleException("There is nothing to save.");
        if (request.Entries.Count > 1000) throw new RuleException("Save at most 1000 readings at a time.");

        var highFactor = await SettingAsync(ReadingSettings.HighFactor, ReadingSettings.HighFactorDefault, token);
        var highMin = await SettingAsync(ReadingSettings.HighMinVolume, ReadingSettings.HighMinVolumeDefault, token);
        var ym = Ordinal(period.Year, period.Month);

        var outcomes = new List<CaptureOutcome>();
        var saved = new List<(Reading Reading, string AccountNo)>();
        foreach (var entry in request.Entries)
        {
            var consumer = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == entry.ConsumerId, token);
            if (consumer is null) { outcomes.Add(Failed(entry.ConsumerId, "?", "This consumer was not found.")); continue; }
            try
            {
                var reading = await CaptureOneAsync(period, ym, consumer, entry, highFactor, highMin, token);
                saved.Add((reading, consumer.AccountNo));
            }
            catch (RuleException ex) { outcomes.Add(Failed(consumer.Id, consumer.AccountNo, ex.Message)); }
        }

        await uow.CommitChangesAsync("", token);
        outcomes.AddRange(saved.Select(s => new CaptureOutcome(
            s.Reading.ConsumerId, s.AccountNo, s.Reading.Id, s.Reading.ReadingState.ToString(), s.Reading.PreviousReading,
            s.Reading.CurrentReading, s.Reading.Consumption, FlagNames(s.Reading.Flags), null)));
        return outcomes;
    }

    private async Task<Reading> CaptureOneAsync(BillingPeriod period, int ym, Consumer consumer, CaptureEntry entry, decimal highFactor, decimal highMin, CancellationToken token)
    {
        // A phone that retries an upload sends the same ClientUuid: answer with what was stored, store nothing new.
        if (entry.ClientUuid is { } uuid && await db.Readings.FirstOrDefaultAsync(r => r.ClientUuid == uuid, token) is { } stored) return stored;

        if (consumer.ConsumerState != ConsumerStatus.Active) throw new RuleException($"This consumer is {consumer.ConsumerState.ToString().ToLowerInvariant()}: its meter isn't read.");
        var assignment = await db.MeterAssignments.Include(a => a.Meter).FirstOrDefaultAsync(a => a.ConsumerId == consumer.Id && a.ToDate == null, token)
            ?? throw new RuleException("This consumer has no meter.");

        var existing = await db.Readings.FirstOrDefaultAsync(r => r.ConsumerId == consumer.Id && r.BillingPeriodId == period.Id, token);
        if (await db.Bills.AnyAsync(b => b.ConsumerId == consumer.Id && b.BillingPeriodId == period.Id && b.BillState != BillStatus.Draft, token))
            throw new RuleException("A bill for this period is already posted, so its reading can't change.");
        if (await CaughtUpAsync(consumer.Id, period.Id, token) is { } later) throw new RuleException($"This month is already on the bill of {later}, so its reading can't change.");
        if (existing?.ReadingState == ReadingStatus.Approved) throw new RuleException("This reading is already approved. Reject it first to change it.");

        var unreadReason = Text.Optional(entry.UnreadReason, "Reason", 100);
        if (entry.CurrentReading is null && unreadReason is null) throw new RuleException("Enter the reading, or say why the meter was not read.");
        if (entry.CurrentReading is < 0) throw new RuleException("The reading can't be negative.");
        if (entry.CurrentReading is { } c && decimal.Round(c, 3) != c) throw new RuleException("A reading can have at most three decimals.");

        var previous = (await PreviousReadingsAsync([assignment], ym, token)).GetValueOrDefault(assignment.Id);
        var reading = existing ?? new Reading { ConsumerId = consumer.Id, BillingPeriodId = period.Id };
        if (existing is null) db.Readings.Add(reading);

        reading.MeterAssignmentId = assignment.Id;
        reading.PreviousReading = previous;
        reading.Source = entry.ClientUuid is null ? ReadingSource.Manual : ReadingSource.Mobile;
        reading.ClientUuid = entry.ClientUuid;
        reading.ReadOn = entry.ReadOn ?? Today;
        reading.Remarks = Text.Optional(entry.Remarks, "Remarks", 500);
        reading.ReviewedBy = null; reading.ReviewedAt = null; reading.RejectionReason = null;

        if (entry.CurrentReading is { } current)
        {
            reading.CurrentReading = current;
            reading.UnreadReason = null;
            reading.ReadingState = ReadingStatus.Entered;
            reading.Consumption = current >= previous ? current - previous : null;
            reading.Flags = await FlagsAsync(consumer.Id, ym, current, previous, highFactor, highMin, token);
        }
        else
        {
            reading.CurrentReading = null; reading.Consumption = null; reading.Flags = ReadingFlags.None;
            reading.UnreadReason = unreadReason;
            reading.ReadingState = ReadingStatus.Unread;
        }
        return reading;
    }

    public async Task RecountAsync(MeterAssignment assignment, CancellationToken token)
    {
        var readings = await db.Readings.Include(r => r.BillingPeriod).Where(r => r.MeterAssignmentId == assignment.Id).ToListAsync(token);
        var counted = readings.Where(r => r.ReadingState is ReadingStatus.Entered or ReadingStatus.Approved).OrderBy(r => Ordinal(r.BillingPeriod.Year, r.BillingPeriod.Month)).ToList();
        if (counted.FirstOrDefault(r => r.BillingPeriod.IsLocked) is { } locked)
            throw new RuleException($"{locked.BillingPeriod.Name} is locked and has a reading of this meter, so its starting reading can't change.");
        if (counted.FirstOrDefault(r => r.ReadingState == ReadingStatus.Approved) is { } approved)
            throw new RuleException($"The reading of {approved.BillingPeriod.Name} is already approved. Reject it on the Readings page first, then correct the starting reading.");

        var highFactor = await SettingAsync(ReadingSettings.HighFactor, ReadingSettings.HighFactorDefault, token);
        var highMin = await SettingAsync(ReadingSettings.HighMinVolume, ReadingSettings.HighMinVolumeDefault, token);
        foreach (var reading in readings.Where(r => !r.BillingPeriod.IsLocked))
        {
            var ym = Ordinal(reading.BillingPeriod.Year, reading.BillingPeriod.Month);
            var previous = (await PreviousReadingsAsync([assignment], ym, token)).GetValueOrDefault(assignment.Id);
            reading.PreviousReading = previous;
            if (reading.CurrentReading is not { } current) continue;
            reading.Consumption = current >= previous ? current - previous : null;
            reading.Flags = await FlagsAsync(reading.ConsumerId, ym, current, previous, highFactor, highMin, token);
        }
    }

    /// <summary>Why a reading needs a second look: it went backwards, nothing was used, or far more than usual.</summary>
    private async Task<ReadingFlags> FlagsAsync(Guid consumerId, int ym, decimal current, decimal previous, decimal highFactor, decimal highMin, CancellationToken token)
    {
        if (current < previous) return ReadingFlags.BelowPrevious;
        var consumption = current - previous;
        var flags = ReadingFlags.None;
        if (consumption == 0) flags |= ReadingFlags.Zero;
        var average = (await AveragesAsync([consumerId], ym, token)).GetValueOrDefault(consumerId);
        if (average is > 0 && consumption >= highMin && consumption > average * highFactor) flags |= ReadingFlags.HighConsumption;
        return flags;
    }

    // ── Review ─────────────────────────────────────────────────────────────────────────────────────

    public async Task<PagedResult<ReadingListItem>> SearchAsync(ReadingQuery query, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);
        var q = db.Readings.AsNoTracking().AsQueryable();
        if (query.PeriodId is { } p) q = q.Where(r => r.BillingPeriodId == p);
        if (query.ZoneId is { } z) q = q.Where(r => r.Consumer.ZoneId == z);
        if (query.RouteId is { } rt) q = q.Where(r => r.Consumer.RouteId == rt);
        if (query.State is { } s) q = q.Where(r => r.ReadingState == s);
        if (query.FlaggedOnly) q = q.Where(r => r.Flags != ReadingFlags.None);
        if (Text.Clean(query.Search) is { } search) q = q.Where(r => r.Consumer.Name.Contains(search) || r.Consumer.AccountNo.Contains(search));

        var total = await q.CountAsync(token);
        var rows = await q.OrderBy(r => r.Consumer.Route.Zone.SortOrder).ThenBy(r => r.Consumer.Route.Zone.Name).ThenBy(r => r.Consumer.Route.SortOrder).ThenBy(r => r.Consumer.Route.Name).ThenBy(r => r.Consumer.Sequence)
            .Skip((page - 1) * size).Take(size)
            .Select(r => new
            {
                r.Id, r.ConsumerId, r.Consumer.AccountNo, r.Consumer.Name, Zone = r.Consumer.Route.Zone.Name, Route = r.Consumer.Route.Name,
                Year = r.BillingPeriod.Year, Month = r.BillingPeriod.Month, r.PreviousReading, r.CurrentReading, r.Consumption,
                r.ReadingState, r.Flags, r.ReadOn, r.Remarks, r.UnreadReason, r.RejectionReason,
            }).ToListAsync(token);

        var items = rows.Select(r => new ReadingListItem(r.Id, r.ConsumerId, r.AccountNo, r.Name, r.Zone, r.Route,
            new DateOnly(r.Year, r.Month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture),
            r.PreviousReading, r.CurrentReading, r.Consumption, r.ReadingState.ToString(), FlagNames(r.Flags), r.ReadOn, r.Remarks, r.UnreadReason, r.RejectionReason)).ToList();
        return new PagedResult<ReadingListItem>(items, total, page, size);
    }

    public Task<IReadOnlyList<ReviewOutcome>> ApproveAsync(IReadOnlyList<Guid> ids, CancellationToken token) =>
        ReviewAsync(ids, token, reading =>
        {
            if (reading.ReadingState == ReadingStatus.Approved) return null; // already done: approving twice is harmless
            if (reading.ReadingState != ReadingStatus.Entered) return "Only a reading that was entered can be approved.";
            if (reading.Flags.HasFlag(ReadingFlags.BelowPrevious)) return "This reading is below the previous one. Correct it first.";
            reading.ReadingState = ReadingStatus.Approved;
            reading.RejectionReason = null;
            return null;
        });

    public Task<IReadOnlyList<ReviewOutcome>> RejectAsync(IReadOnlyList<Guid> ids, string? reason, CancellationToken token)
    {
        var text = Text.Required(reason, "The reason", 500);
        return ReviewAsync(ids, token, reading =>
        {
            if (reading.ReadingState is not (ReadingStatus.Entered or ReadingStatus.Approved)) return "Only an entered or approved reading can be rejected.";
            reading.ReadingState = ReadingStatus.Rejected;
            reading.RejectionReason = text;
            return null;
        });
    }

    private async Task<IReadOnlyList<ReviewOutcome>> ReviewAsync(IReadOnlyList<Guid> ids, CancellationToken token, Func<Reading, string?> apply)
    {
        if (ids.Count == 0) throw new RuleException("Choose at least one reading.");
        var readings = await db.Readings.Include(r => r.BillingPeriod).Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, token);
        var outcomes = new List<ReviewOutcome>();
        foreach (var id in ids.Distinct())
        {
            if (!readings.TryGetValue(id, out var reading)) { outcomes.Add(new ReviewOutcome(id, false, "This reading was not found.")); continue; }
            if (reading.BillingPeriod.IsLocked) { outcomes.Add(new ReviewOutcome(id, false, $"{reading.BillingPeriod.Name} is locked.")); continue; }
            if (await db.Bills.AnyAsync(b => b.ReadingId == id && b.BillState != BillStatus.Draft, token)) { outcomes.Add(new ReviewOutcome(id, false, "A posted bill used this reading, so it can't change.")); continue; }
            if (await CaughtUpAsync(reading.ConsumerId, reading.BillingPeriodId, token) is { } later) { outcomes.Add(new ReviewOutcome(id, false, $"This month is already on the bill of {later}, so its reading can't change.")); continue; }
            var error = apply(reading);
            if (error is null)
            {
                reading.ReviewedBy = user.UserId;
                reading.ReviewedAt = clock.GetUtcNow().UtcDateTime;
            }
            outcomes.Add(new ReviewOutcome(id, error is null, error));
        }
        await uow.CommitChangesAsync("", token);
        return outcomes;
    }

    /// <summary>The later month whose posted bill already charged this one, or null.</summary>
    private async Task<string?> CaughtUpAsync(Guid consumerId, Guid periodId, CancellationToken token) =>
        (await db.BillCoveredMonths.AsNoTracking().Where(m => m.ConsumerId == consumerId && m.BillingPeriodId == periodId && m.Bill.BillState != BillStatus.Draft)
            .Select(m => m.Bill.BillingPeriod).FirstOrDefaultAsync(token))?.Name;

    // ── Helpers ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Where each meter stood at its last reading before the period (entered or approved), or where it
    /// started when it has never been read. Keyed by assignment, so a replaced meter starts from its own
    /// initial reading.
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> PreviousReadingsAsync(IReadOnlyList<MeterAssignment> assignments, int ym, CancellationToken token)
    {
        var ids = assignments.Select(a => a.Id).ToList();
        var last = (await db.Readings.AsNoTracking()
                .Where(r => r.MeterAssignmentId != null && ids.Contains(r.MeterAssignmentId.Value) && r.CurrentReading != null
                    && (r.ReadingState == ReadingStatus.Entered || r.ReadingState == ReadingStatus.Approved)
                    && r.BillingPeriod.Year * 12 + r.BillingPeriod.Month < ym)
                .Select(r => new { Assignment = r.MeterAssignmentId!.Value, Order = r.BillingPeriod.Year * 12 + r.BillingPeriod.Month, Value = r.CurrentReading!.Value })
                .ToListAsync(token))
            .GroupBy(r => r.Assignment).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Order).First().Value);
        // Usage up to a disconnection was charged at the cut, so it is counted from there on.
        var cuts = await Disconnections.CutReadings.UpToAsync(db, ids, ym, token);
        return assignments.ToDictionary(a => a.Id, a => Math.Max(last.GetValueOrDefault(a.Id, a.InitialReading), cuts.GetValueOrDefault(a.Id)));
    }

    /// <summary>The mean of each consumer's last approved consumptions before the period; absent when there are none.</summary>
    private async Task<Dictionary<Guid, decimal>> AveragesAsync(IReadOnlyList<Guid> consumerIds, int ym, CancellationToken token) =>
        (await db.Readings.AsNoTracking()
            .Where(r => consumerIds.Contains(r.ConsumerId) && r.ReadingState == ReadingStatus.Approved && r.Consumption != null
                && r.BillingPeriod.Year * 12 + r.BillingPeriod.Month < ym)
            .Select(r => new { r.ConsumerId, Order = r.BillingPeriod.Year * 12 + r.BillingPeriod.Month, Value = r.Consumption!.Value })
            .ToListAsync(token))
        .GroupBy(r => r.ConsumerId)
        .ToDictionary(g => g.Key, g => decimal.Round(g.OrderByDescending(r => r.Order).Take(ReadingSettings.AverageOf).Average(r => r.Value), 3));

    private Task<decimal> SettingAsync(string key, decimal fallback, CancellationToken token) => ReadingSettings.ReadAsync(db, key, fallback, token);

    private static CaptureOutcome Failed(Guid consumerId, string accountNo, string error) =>
        new(consumerId, accountNo, null, "Failed", null, null, null, [], error);

    internal static IReadOnlyList<string> FlagNames(ReadingFlags flags) =>
        Enum.GetValues<ReadingFlags>().Where(f => f != ReadingFlags.None && flags.HasFlag(f)).Select(f => f.ToString()).ToList();
}
