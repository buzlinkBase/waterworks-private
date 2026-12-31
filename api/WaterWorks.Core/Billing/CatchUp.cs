using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>How a bill that covers several months prices the water.</summary>
public enum CatchUpPricing
{
    /// <summary>Every month is priced on its own, as if it had been billed on time.</summary>
    ByMonth,

    /// <summary>All of it is priced as the water of one month.</summary>
    Together,
}

/// <param name="Enabled">A month that was read but never billed goes on the next bill. Off: it is left for staff to bill or correct.</param>
public sealed record CatchUpRulesDto(bool Enabled, CatchUpPricing Pricing);

public static class CatchUpRules
{
    public static readonly CatchUpRulesDto Default = new(true, CatchUpPricing.ByMonth);

    public static async Task<CatchUpRulesDto> ReadAsync(WaterWorksContext db, CancellationToken token)
    {
        var values = await db.LocationSettings.AsNoTracking().Where(s => s.Key == SettingKeys.CatchUp || s.Key == SettingKeys.CatchUpPricing).ToDictionaryAsync(s => s.Key, s => s.Value, token);
        return new CatchUpRulesDto(
            values.TryGetValue(SettingKeys.CatchUp, out var on) ? on == "true" : Default.Enabled,
            Enum.TryParse<CatchUpPricing>(values.GetValueOrDefault(SettingKeys.CatchUpPricing), out var pricing) && Enum.IsDefined(pricing) ? pricing : Default.Pricing);
    }

    /// <summary>Checks the rules and writes them. The caller saves.</summary>
    public static async Task WriteAsync(WaterWorksContext db, CatchUpRulesDto rules, CancellationToken token)
    {
        if (!Enum.IsDefined(rules.Pricing)) throw new RuleException("Choose how the water of several months is priced.");
        (string Key, string Value, string Description)[] rows =
        [
            (SettingKeys.CatchUp, rules.Enabled ? "true" : "false", "A month that was read but never billed goes on the consumer's next bill."),
            (SettingKeys.CatchUpPricing, rules.Pricing.ToString(), "How a bill that covers several months prices the water: ByMonth or Together."),
        ];
        var have = await db.LocationSettings.Where(s => s.Key == SettingKeys.CatchUp || s.Key == SettingKeys.CatchUpPricing).ToDictionaryAsync(s => s.Key, token);
        foreach (var (key, value, description) in rows)
            if (have.TryGetValue(key, out var setting)) setting.Value = value;
            else db.LocationSettings.Add(new LocationSetting { Key = key, Value = value, Description = description });
    }
}

/// <summary>One month on a bill: how much water it is charged for, and the reading it comes from when there is one.</summary>
public sealed record BilledMonth(Guid PeriodId, string Name, decimal Usage, Guid? ReadingId);

/// <summary>What a bill charges when it covers more than its own month. The last month is the bill's own.</summary>
public sealed record CatchUpPlan(decimal PreviousReading, IReadOnlyList<BilledMonth> Months, CatchUpPricing Pricing)
{
    public decimal Usage => Months.Sum(m => m.Usage);
    public IEnumerable<BilledMonth> Earlier => Months.SkipLast(1);

    /// <summary>The months as the bill prices them. Null: as one.</summary>
    public IReadOnlyList<UsagePart>? Parts => Months.Count > 1 && Pricing == CatchUpPricing.ByMonth ? Months.Select(m => new UsagePart(m.Name, m.Usage)).ToList() : null;
}

/// <summary>
/// Finds the earlier months a consumer was never billed for, so the next bill can include them: months that were read
/// but not billed, and months that were not read, whose water is already in this month's reading. It loads the
/// readings of a whole run at once.
/// </summary>
public sealed class CatchUpBook
{
    private sealed record Past(Guid Id, Guid Assignment, Guid PeriodId, int Order, decimal Previous, decimal Current, bool HasConsumption);
    private sealed record Month(Guid Id, int Order, string Name, bool Settled);

    private CatchUpRulesDto _rules = CatchUpRules.Default;
    private int _current;
    private Month _own = null!;
    private List<Month> _months = [];
    private ILookup<Guid, Past> _past = null!;
    private ILookup<Guid, (Guid PeriodId, int Order)> _billed = null!;
    private ILookup<Guid, Guid> _covered = null!;
    private ILookup<Guid, (int From, int To)> _cut = null!;
    private ILookup<Guid, Guid> _exceptions = null!;
    private ILookup<Guid, Guid> _unscheduled = null!;
    private ILookup<Guid, Guid> _touched = null!;
    private HashSet<Guid> _onLaterBill = [];
    private HashSet<Guid> _billedReadings = [];

    private static int Ordinal(int year, int month) => year * 12 + month;
    private static int Ordinal(DateOnly date) => Ordinal(date.Year, date.Month);

    public static async Task<CatchUpBook> LoadAsync(WaterWorksContext db, BillingPeriod period, IReadOnlyCollection<Guid> consumerIds, IReadOnlyCollection<Guid> assignmentIds, CancellationToken token)
    {
        var current = Ordinal(period.Year, period.Month);
        var book = new CatchUpBook { _rules = await CatchUpRules.ReadAsync(db, token), _current = current };

        book._months = (await db.BillingPeriods.AsNoTracking().Where(p => p.Year * 12 + p.Month <= current).ToListAsync(token))
            .Select(p => new Month(p.Id, Ordinal(p.Year, p.Month), p.Name, p.LeftUnbilled)).OrderBy(m => m.Order).ToList();
        book._own = book._months.Single(m => m.Id == period.Id);

        // Bills of other months, and the months they caught up on.
        var bills = await db.Bills.AsNoTracking().Where(b => consumerIds.Contains(b.ConsumerId) && b.BillingPeriodId != period.Id && b.BillingPeriod.Year * 12 + b.BillingPeriod.Month < current)
            .Select(b => new { b.ConsumerId, b.BillingPeriodId, Order = b.BillingPeriod.Year * 12 + b.BillingPeriod.Month, b.ReadingId }).ToListAsync(token);
        book._billed = bills.ToLookup(b => b.ConsumerId, b => (b.BillingPeriodId, b.Order));
        book._billedReadings = bills.Where(b => b.ReadingId != null).Select(b => b.ReadingId!.Value).ToHashSet();
        var covered = await db.BillCoveredMonths.AsNoTracking().Where(m => consumerIds.Contains(m.ConsumerId) && m.Bill.BillingPeriodId != period.Id)
            .Select(m => new { m.ConsumerId, m.BillingPeriodId, m.Bill.BillState }).ToListAsync(token);
        book._covered = covered.ToLookup(m => m.ConsumerId, m => m.BillingPeriodId);
        book._onLaterBill = covered.Where(m => m.BillingPeriodId == period.Id && m.BillState != BillStatus.Draft).Select(m => m.ConsumerId).ToHashSet();

        book._past = (await db.Readings.AsNoTracking()
                .Where(r => r.MeterAssignmentId != null && assignmentIds.Contains(r.MeterAssignmentId.Value) && r.CurrentReading != null
                    && (r.ReadingState == ReadingStatus.Entered || r.ReadingState == ReadingStatus.Approved) && r.BillingPeriod.Year * 12 + r.BillingPeriod.Month < current)
                .Select(r => new Past(r.Id, r.MeterAssignmentId!.Value, r.BillingPeriodId, r.BillingPeriod.Year * 12 + r.BillingPeriod.Month, r.PreviousReading, r.CurrentReading!.Value, r.Consumption != null))
                .ToListAsync(token))
            .OrderByDescending(r => r.Order).ToLookup(r => r.Assignment);

        book._cut = (await db.DisconnectionOrders.AsNoTracking().Where(o => consumerIds.Contains(o.ConsumerId) && o.DisconnectedOn != null)
                .Select(o => new { o.ConsumerId, From = o.DisconnectedOn!.Value, To = o.ReconnectedOn }).ToListAsync(token))
            .ToLookup(o => o.ConsumerId, o => (Ordinal(o.From), o.To is { } to ? Ordinal(to) : int.MaxValue));

        var exceptions = await db.BillExceptions.AsNoTracking().Where(e => consumerIds.Contains(e.ConsumerId) && e.BillRun.BillingPeriodId != period.Id)
            .Select(e => new { e.ConsumerId, e.BillRun.BillingPeriodId, e.Kind }).ToListAsync(token);
        book._exceptions = exceptions.ToLookup(e => e.ConsumerId, e => e.BillingPeriodId);
        book._unscheduled = exceptions.Where(e => e.Kind == BillExceptionKind.NoSchedule).ToLookup(e => e.ConsumerId, e => e.BillingPeriodId);
        book._touched = (await db.Readings.AsNoTracking().Where(r => consumerIds.Contains(r.ConsumerId) && (r.ReadingState == ReadingStatus.Unread || r.ReadingState == ReadingStatus.Rejected)).Select(r => new { r.ConsumerId, r.BillingPeriodId }).ToListAsync(token))
            .ToLookup(r => r.ConsumerId, r => r.BillingPeriodId);
        return book;
    }

    /// <summary>This month is already on the consumer's posted bill of a later month, so it is not billed again.</summary>
    public bool IsOnLaterBill(Guid consumerId) => _onLaterBill.Contains(consumerId);

    /// <summary>What the bill of this reading covers when that is more than the reading's own month. Null: the usual one month.</summary>
    public CatchUpPlan? For(Reading reading, MeterAssignment assignment)
    {
        var consumer = reading.ConsumerId;
        var now = reading.CurrentReading!.Value;
        var billedMonths = _billed[consumer].Select(b => b.PeriodId).Concat(_covered[consumer]).ToHashSet();

        // Back from this reading to the last month that was settled: everything between was read and never billed.
        var open = new List<Past>();
        Past? settled = null;
        foreach (var past in _past[assignment.Id])
        {
            if (!_rules.Enabled || _billedReadings.Contains(past.Id) || billedMonths.Contains(past.PeriodId) || _months.First(m => m.Id == past.PeriodId).Settled) { settled = past; break; }
            open.Add(past);
        }

        var start = open.Count > 0 ? open[^1].Previous : reading.PreviousReading;
        // The earlier reading was corrected after this one was entered: count from the corrected one.
        if (settled is { HasConsumption: true }) start = Math.Max(start, settled.Current);
        // Below what was already billed: the bill run refuses it.
        if (start > now) return new CatchUpPlan(start, [new BilledMonth(_own.Id, _own.Name, now - start, reading.Id)], _rules.Pricing);

        // The readings in between tell how much each month used. One that goes backwards tells nothing.
        var points = new List<Past>();
        foreach (var past in Enumerable.Reverse(open))
            if (past.HasConsumption && past.Current >= (points.Count > 0 ? points[^1].Current : start) && past.Current <= now) points.Add(past);

        var months = new List<BilledMonth>();
        var from = settled?.Order ?? Ordinal(assignment.FromDate);
        var value = start;
        foreach (var (period, order, current, readingId) in points.Select(p => (p.PeriodId, p.Order, p.Current, (Guid?)p.Id)).Append((_own.Id, _current, now, reading.Id)))
        {
            var span = _months.Where(m => m.Id == period || (m.Order > from && m.Order < order && WasSkipped(consumer, m, settled is not null || points.Count > 0, billedMonths))).ToList();
            var usage = Split(current - value, span.Count);
            months.AddRange(span.Select((m, i) => new BilledMonth(m.Id, m.Name, usage[i], m.Id == period ? readingId : null)));
            from = order;
            value = current;
        }
        return months.Count == 1 && start == reading.PreviousReading ? null : new CatchUpPlan(start, months, _rules.Pricing);
    }

    /// <summary>The earlier months a flat-rate consumer was left out of, oldest first, and this one. Null when there are none.</summary>
    public CatchUpPlan? ForFlat(Guid consumerId)
    {
        if (!_rules.Enabled) return null;
        var last = _billed[consumerId].Select(b => b.Order).DefaultIfEmpty(0).Max();
        var skipped = _months.Where(m => m.Order > last && m.Order < _current && !m.Settled && _unscheduled[consumerId].Contains(m.Id) && !_covered[consumerId].Contains(m.Id)).ToList();
        return skipped.Count == 0 ? null : new CatchUpPlan(0m, [.. skipped.Append(_own).Select(m => new BilledMonth(m.Id, m.Name, 0m, null))], CatchUpPricing.ByMonth);
    }

    /// <summary>The consumer had service that month and no bill. Before the first reading, only a month they were listed in counts: the location may have months older than the account.</summary>
    private bool WasSkipped(Guid consumer, Month month, bool billedBefore, HashSet<Guid> billedMonths) =>
        !billedMonths.Contains(month.Id)
        && !_cut[consumer].Any(c => c.From < month.Order && month.Order < c.To)
        && (billedBefore || _exceptions[consumer].Contains(month.Id) || _touched[consumer].Contains(month.Id));

    /// <summary>Shares the water evenly. Whole cubic metres stay whole, and what is left over goes to the last months.</summary>
    public static IReadOnlyList<decimal> Split(decimal total, int months)
    {
        if (months <= 1) return [total];
        var unit = total == decimal.Truncate(total) ? 1m : 0.001m;
        var units = total / unit;
        var each = Math.Floor(units / months);
        var extra = (int)(units - each * months);
        return Enumerable.Range(0, months).Select(i => (each + (i >= months - extra ? 1 : 0)) * unit).ToList();
    }
}
