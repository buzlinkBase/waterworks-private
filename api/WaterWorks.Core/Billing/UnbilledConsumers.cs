using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Periods;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>The consumers a month would be locked without a bill for, and why each has none.</summary>
public static class UnbilledConsumers
{
    public const string NotMade = "NotMade";

    public static async Task<IReadOnlyList<UnbilledConsumer>> FindAsync(WaterWorksContext db, BillingPeriod period, CancellationToken token)
    {
        var first = new DateOnly(period.Year, period.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var end = last.ToDateTime(TimeOnly.MaxValue);

        // Active, with service that month: a meter fitted by then, or a flat rate on an account that existed.
        var consumers = await db.Consumers.AsNoTracking().Include(c => c.Route).ThenInclude(r => r.Zone)
            .Where(c => c.ConsumerState == ConsumerStatus.Active
                && ((c.FlatRateAmount != null && c.FlatRateAmount > 0) ? c.CreatedAt <= end : db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null && a.FromDate <= last))
                && !db.Bills.Any(b => b.ConsumerId == c.Id && b.BillingPeriodId == period.Id && b.BillState != BillStatus.Draft)
                && !db.BillCoveredMonths.Any(m => m.ConsumerId == c.Id && m.BillingPeriodId == period.Id && m.Bill.BillState != BillStatus.Draft)
                && !db.DisconnectionOrders.Any(o => o.ConsumerId == c.Id && o.DisconnectedOn != null && o.DisconnectedOn < first && (o.ReconnectedOn == null || o.ReconnectedOn > last)))
            .OrderBy(c => c.Route.Zone.SortOrder).ThenBy(c => c.Route.Zone.Name).ThenBy(c => c.Route.SortOrder).ThenBy(c => c.Route.Name).ThenBy(c => c.Sequence).ThenBy(c => c.AccountNo).ToListAsync(token);
        if (consumers.Count == 0) return [];

        var ids = consumers.Select(c => c.Id).ToList();
        var schedules = await db.ReadingSchedules.AsNoTracking().Where(s => s.BillingPeriodId == period.Id).ToDictionaryAsync(s => s.ZoneId, token);
        var readings = await db.Readings.AsNoTracking().Where(r => r.BillingPeriodId == period.Id && ids.Contains(r.ConsumerId)).ToDictionaryAsync(r => r.ConsumerId, token);
        var assignments = (await db.MeterAssignments.AsNoTracking().Where(a => ids.Contains(a.ConsumerId) && a.ToDate == null).ToListAsync(token))
            .GroupBy(a => a.ConsumerId).ToDictionary(g => g.Key, g => g.First());
        // A missing rate is only known to the bill run that looked for it.
        var noRate = (await db.BillExceptions.AsNoTracking().Where(e => e.BillRun.BillingPeriodId == period.Id && e.Kind == BillExceptionKind.NoRate && ids.Contains(e.ConsumerId))
            .Select(e => new { e.ConsumerId, e.Message }).ToListAsync(token)).GroupBy(e => e.ConsumerId).ToDictionary(g => g.Key, g => g.First().Message);

        return consumers.Select(c =>
        {
            var (kind, message) = Why(c);
            return new UnbilledConsumer(c.Id, c.AccountNo, c.Name, c.Route.Name, kind, message,
                readings.GetValueOrDefault(c.Id) is { ReadingState: ReadingStatus.Entered or ReadingStatus.Approved } r ? r.Consumption : null);
        }).ToList();

        (string Kind, string Message) Why(Consumer c)
        {
            if (c.FlatRateAmount is > 0)
                return schedules.ContainsKey(c.ZoneId) ? (NotMade, "The bill was not made.") : (nameof(BillExceptionKind.NoSchedule), $"Zone {c.Route.Zone.Name} has no schedule for this period.");
            if (BillRunService.Diagnose(c, readings, schedules, assignments).Problem is { } problem) return (problem.Kind.ToString(), problem.Message);
            return noRate.TryGetValue(c.Id, out var why) ? (nameof(BillExceptionKind.NoRate), why) : (NotMade, "The reading is approved, but the bill was not made.");
        }
    }
}
