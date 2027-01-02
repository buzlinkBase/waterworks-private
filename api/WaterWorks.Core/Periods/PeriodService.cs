using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Periods;

public interface IPeriodService
{
    Task<IReadOnlyList<PeriodListItem>> ListAsync(CancellationToken token);
    Task<PeriodDetail> GetAsync(Guid id, CancellationToken token);
    /// <param name="copySchedules">Also schedules every active zone from its previous schedule, as <see cref="CopyForwardAsync"/> does, in the same save.</param>
    Task<PeriodDetail> CreateAsync(int year, int month, CancellationToken token, bool copySchedules = false);
    Task<ScheduleDto> SaveScheduleAsync(Guid periodId, ScheduleRequest request, CancellationToken token);

    /// <summary>Gives every active zone without a schedule the previous schedule of that zone, moved to this month.</summary>
    Task<CopyForwardResult> CopyForwardAsync(Guid periodId, CancellationToken token);

    /// <summary>Locking needs every bill of the month posted; reopening needs a <paramref name="reason"/>, which is kept.</summary>
    /// <param name="reason">Reopening needs one, and so does locking while consumers have no bill.</param>
    Task<PeriodDetail> SetLockedAsync(Guid periodId, bool locked, CancellationToken token, string? reason = null, bool carryUnbilled = true);

    /// <summary>Removes an open month nothing was recorded in, with its zones' dates.</summary>
    Task DeleteAsync(Guid periodId, CancellationToken token);

    /// <summary>Who has no bill for the month, and why.</summary>
    Task<UnbilledResult> GetUnbilledAsync(Guid periodId, CancellationToken token);
}

public sealed class PeriodService(IUnitOfWorkService uow, TimeProvider clock, ICurrentUser? user = null) : IPeriodService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<PeriodListItem>> ListAsync(CancellationToken token)
    {
        var activeZones = await db.Zones.CountAsync(z => z.IsActive, token);
        var counts = await db.ReadingSchedules.GroupBy(s => s.BillingPeriodId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, token);
        var periods = await db.BillingPeriods.AsNoTracking().OrderByDescending(p => p.Year).ThenByDescending(p => p.Month).ToListAsync(token);
        var unused = (await Unused().Select(p => p.Id).ToListAsync(token)).ToHashSet();
        return periods.Select(p => new PeriodListItem(p.Id, p.Year, p.Month, p.Name, p.IsLocked, counts.GetValueOrDefault(p.Id), activeZones, !p.IsLocked && unused.Contains(p.Id))).ToList();
    }

    /// <summary>Months nothing was recorded in. Zone dates don't count: they are only a plan.</summary>
    private IQueryable<BillingPeriod> Unused() => db.BillingPeriods.Where(p =>
        !db.Readings.Any(r => r.BillingPeriodId == p.Id)
        && !db.BillRuns.Any(r => r.BillingPeriodId == p.Id)
        && !db.Bills.Any(b => b.BillingPeriodId == p.Id)
        && !db.BillCoveredMonths.Any(m => m.BillingPeriodId == p.Id)
        && !db.ProductionLogs.Any(l => l.BillingPeriodId == p.Id));

    public async Task DeleteAsync(Guid periodId, CancellationToken token)
    {
        var period = await db.BillingPeriods.Include(p => p.Schedules).FirstOrDefaultAsync(p => p.Id == periodId, token) ?? throw new NotFoundException("The billing period");
        if (period.IsLocked) throw new RuleException($"{period.Name} is locked, so it can't be removed.");
        if (!await Unused().AnyAsync(p => p.Id == periodId, token))
            throw new RuleException($"{period.Name} is in use, so it can't be removed. It already has readings, bills or water production.");
        db.ReadingSchedules.RemoveRange(period.Schedules.ToList());
        db.BillingPeriods.Remove(period);
        await uow.CommitChangesAsync("", token);
    }

    public async Task<PeriodDetail> GetAsync(Guid id, CancellationToken token)
    {
        var period = await db.BillingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, token) ?? throw new NotFoundException("The billing period");
        var schedules = await db.ReadingSchedules.AsNoTracking().Where(s => s.BillingPeriodId == id).ToDictionaryAsync(s => s.ZoneId, token);
        var zones = await db.Zones.AsNoTracking().Include(z => z.Barangay)
            .Where(z => z.IsActive || db.ReadingSchedules.Any(s => s.BillingPeriodId == id && s.ZoneId == z.Id))
            .OrderBy(z => z.Barangay.Name).ThenBy(z => z.SortOrder).ThenBy(z => z.Name).ToListAsync(token);

        var rows = zones.Select(z => new ZoneScheduleRow(z.Id, z.Name, z.Barangay.Name, schedules.TryGetValue(z.Id, out var s) ? ToDto(s) : null)).ToList();
        var drafts = await db.Bills.AsNoTracking().CountAsync(b => b.BillingPeriodId == id && b.BillState == BillStatus.Draft, token);
        return new PeriodDetail(period.Id, period.Year, period.Month, period.Name, period.IsLocked, rows,
            period.LockedAt, period.LockedBy, period.UnlockedAt, period.UnlockedBy, period.UnlockReason, drafts,
            period.UnbilledCount, period.UnbilledReason, period.CarryUnbilled);
    }

    public async Task<PeriodDetail> CreateAsync(int year, int month, CancellationToken token, bool copySchedules = false)
    {
        if (month is < 1 or > 12) throw new RuleException("The month must be 1 to 12.");
        var thisYear = clock.GetUtcNow().Year;
        if (year < thisYear - 5 || year > thisYear + 2) throw new RuleException($"The year must be between {thisYear - 5} and {thisYear + 2}.");
        if (await db.BillingPeriods.AnyAsync(p => p.Year == year && p.Month == month, token))
            throw new RuleException($"{new DateOnly(year, month, 1):MMMM yyyy} already exists.");

        var period = new BillingPeriod { Year = year, Month = month };
        db.BillingPeriods.Add(period);
        if (copySchedules) await AddCopiesAsync(period, token);
        await uow.CommitChangesAsync("", token);
        return await GetAsync(period.Id, token);
    }

    public async Task<ScheduleDto> SaveScheduleAsync(Guid periodId, ScheduleRequest r, CancellationToken token)
    {
        var period = await db.BillingPeriods.FirstOrDefaultAsync(p => p.Id == periodId, token) ?? throw new NotFoundException("The billing period");
        if (period.IsLocked) throw new RuleException($"{period.Name} is locked. Unlock it to change its schedule.");
        var zone = await db.Zones.FirstOrDefaultAsync(z => z.Id == r.ZoneId, token) ?? throw new RuleException("Choose the zone.");
        CheckOrder(r);

        var schedule = await db.ReadingSchedules.FirstOrDefaultAsync(s => s.BillingPeriodId == periodId && s.ZoneId == zone.Id, token);
        if (schedule is null)
        {
            if (!zone.IsActive) throw new RuleException("This zone is inactive.");
            schedule = new ReadingSchedule { BillingPeriodId = periodId, ZoneId = zone.Id };
            db.ReadingSchedules.Add(schedule);
        }
        Apply(schedule, r);
        await uow.CommitChangesAsync("", token);
        return ToDto(schedule);
    }

    public async Task<CopyForwardResult> CopyForwardAsync(Guid periodId, CancellationToken token)
    {
        var period = await db.BillingPeriods.FirstOrDefaultAsync(p => p.Id == periodId, token) ?? throw new NotFoundException("The billing period");
        if (period.IsLocked) throw new RuleException($"{period.Name} is locked. Unlock it to change its schedule.");
        var result = await AddCopiesAsync(period, token);
        await uow.CommitChangesAsync("", token);
        return result;
    }

    /// <summary>Adds the copied schedules to the context; the caller saves.</summary>
    private async Task<CopyForwardResult> AddCopiesAsync(BillingPeriod period, CancellationToken token)
    {
        var here = period.Year * 12 + period.Month;

        var scheduled = await db.ReadingSchedules.Where(s => s.BillingPeriodId == period.Id).Select(s => s.ZoneId).ToListAsync(token);
        var zones = await db.Zones.Include(z => z.Barangay).Where(z => z.IsActive && !scheduled.Contains(z.Id)).OrderBy(z => z.Barangay.Name).ThenBy(z => z.SortOrder).ThenBy(z => z.Name).ToListAsync(token);

        var created = 0;
        var need = new List<string>();
        foreach (var zone in zones)
        {
            // The latest schedule this zone had in an earlier period, and the one before it.
            var earlier = await db.ReadingSchedules.AsNoTracking().Include(s => s.BillingPeriod)
                .Where(s => s.ZoneId == zone.Id && s.BillingPeriod.Year * 12 + s.BillingPeriod.Month < here)
                .OrderByDescending(s => s.BillingPeriod.Year * 12 + s.BillingPeriod.Month).Take(2).ToListAsync(token);
            if (earlier.Count == 0) { need.Add($"{zone.Name} ({zone.Barangay.Name})"); continue; }

            var dates = MoveTo(here, earlier[0], earlier.ElementAtOrDefault(1));
            db.ReadingSchedules.Add(new ReadingSchedule
            {
                BillingPeriod = period, ZoneId = zone.Id, ReaderName = earlier[0].ReaderName,
                ReadingFrom = dates[0], ReadingTo = dates[1], BillDate = dates[2], DueDate = dates[3], PenaltyDate = dates[4], DisconnectionDate = dates[5],
            });
            created++;
        }
        return new CopyForwardResult(created, need);
    }

    /// <summary>
    /// The dates of <paramref name="previous"/> moved to month <paramref name="here"/>. A date that a short month cut
    /// (the 31st became 28 February) goes back to its own day, which <paramref name="before"/> still shows.
    /// </summary>
    private static DateOnly[] MoveTo(int here, ReadingSchedule previous, ReadingSchedule? before)
    {
        static int MonthOf(ReadingSchedule s) => s.BillingPeriod.Year * 12 + s.BillingPeriod.Month;
        static DateOnly[] DatesOf(ReadingSchedule s) => [s.ReadingFrom, s.ReadingTo, s.BillDate, s.DueDate, s.PenaltyDate, s.DisconnectionDate];

        var last = DatesOf(previous);
        var moved = last.Select(d => d.AddMonths(here - MonthOf(previous))).ToArray();
        if (before is null) return moved;

        var gap = MonthOf(previous) - MonthOf(before);
        var restored = DatesOf(before).Select((d, i) => d.AddMonths(gap) == last[i] ? d.AddMonths(here - MonthOf(before)) : moved[i]).ToArray();
        // Beside dates changed by hand, a restored day could pass the step after it. Then the plain move stands.
        return restored.Zip(restored.Skip(1)).All(p => p.First <= p.Second) ? restored : moved;
    }

    public async Task<UnbilledResult> GetUnbilledAsync(Guid periodId, CancellationToken token)
    {
        var period = await db.BillingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == periodId, token) ?? throw new NotFoundException("The billing period");
        return new UnbilledResult(await UnbilledConsumers.FindAsync(db, period, token), (await CatchUpRules.ReadAsync(db, token)).Enabled);
    }

    public async Task<PeriodDetail> SetLockedAsync(Guid periodId, bool locked, CancellationToken token, string? reason = null, bool carryUnbilled = true)
    {
        var period = await db.BillingPeriods.FirstOrDefaultAsync(p => p.Id == periodId, token) ?? throw new NotFoundException("The billing period");
        if (period.IsLocked != locked)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            if (locked)
            {
                var drafts = await db.Bills.CountAsync(b => b.BillingPeriodId == periodId && b.BillState == BillStatus.Draft, token);
                if (drafts > 0)
                    throw new RuleException($"{period.Name} still has {drafts} draft bill{(drafts == 1 ? "" : "s")}. Post them, or make the bills again and post, before locking the month.");
                var unbilled = await GetUnbilledAsync(periodId, token);
                period.UnbilledCount = unbilled.Consumers.Count;
                period.UnbilledReason = unbilled.Consumers.Count == 0 ? null
                    : Text.Required(reason, $"A reason for locking {period.Name} while {unbilled.Consumers.Count} consumer{(unbilled.Consumers.Count == 1 ? " has" : "s have")} no bill", 500);
                period.CarryUnbilled = unbilled.CanCarry && unbilled.Consumers.Count > 0 && carryUnbilled;
                period.IsLocked = true; period.LockedAt = now; period.LockedBy = user?.Name ?? "Unknown";
            }
            else
            {
                period.UnlockReason = Text.Required(reason, "The reason for reopening the month", 500);
                period.IsLocked = false; period.LockedAt = null; period.LockedBy = null;
                period.UnlockedAt = now; period.UnlockedBy = user?.Name ?? "Unknown";
            }
            await uow.CommitChangesAsync("", token);
        }
        return await GetAsync(periodId, token);
    }

    // Reading comes first, then the bill, then it falls due, then penalties start, then service may be cut.
    private static void CheckOrder(ScheduleRequest r)
    {
        if (r.ReadingTo < r.ReadingFrom) throw new RuleException("The last day of reading can't be before the first.");
        if (r.BillDate < r.ReadingTo) throw new RuleException("The bill date can't be before the last day of reading.");
        if (r.DueDate < r.BillDate) throw new RuleException("The due date can't be before the bill date.");
        if (r.PenaltyDate < r.DueDate) throw new RuleException("The penalty date can't be before the due date.");
        if (r.DisconnectionDate < r.PenaltyDate) throw new RuleException("The disconnection date can't be before the penalty date.");
    }

    private static void Apply(ReadingSchedule s, ScheduleRequest r)
    {
        s.ReaderName = Text.Optional(r.ReaderName, "Reader", 200);
        s.ReadingFrom = r.ReadingFrom; s.ReadingTo = r.ReadingTo; s.BillDate = r.BillDate; s.DueDate = r.DueDate;
        s.PenaltyDate = r.PenaltyDate; s.DisconnectionDate = r.DisconnectionDate;
    }

    private static ScheduleDto ToDto(ReadingSchedule s) =>
        new(s.Id, s.ZoneId, s.ReaderName, s.ReadingFrom, s.ReadingTo, s.BillDate, s.DueDate, s.PenaltyDate, s.DisconnectionDate);
}
