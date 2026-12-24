using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Aging;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Analytics;

/// <summary>One calendar month: what was billed, what was collected, and the water used. Efficiency is a percentage, null when nothing was billed.</summary>
public sealed record MonthPoint(string Month, decimal Billed, decimal Collected, decimal Consumption, decimal? Efficiency);

public sealed record BreakdownItem(string Name, decimal Amount, decimal Consumption, int Bills);

public sealed record BucketItem(string Label, decimal Amount);

public sealed record DelinquentItem(Guid ConsumerId, string AccountNo, string Name, string Route, decimal Total, decimal Oldest);

public sealed record ConsumerCounts(int Active, int Disconnected, int Closed, int Applicants);

public sealed record AnalyticsDto(
    string From, string To,
    IReadOnlyList<MonthPoint> Months,
    decimal Billed, decimal Collected, decimal Consumption, decimal? Efficiency,
    IReadOnlyList<BreakdownItem> ByClassification,
    IReadOnlyList<BreakdownItem> ByZone,
    IReadOnlyList<BreakdownItem> ByChannel,
    IReadOnlyList<BucketItem> Arrears,
    decimal ArrearsTotal,
    IReadOnlyList<DelinquentItem> TopDelinquent,
    ConsumerCounts Consumers,
    int BillCount, decimal AverageBill, decimal AverageUse, int Payers, int PaymentCount, decimal AveragePayment);

public sealed record DashboardZone(string Name, int Metered, int Read);

public sealed record DashboardPeriod(string Name, int Metered, int Read, decimal ReadPercent, int DraftBills, int PostedBills, IReadOnlyList<DashboardZone> Zones);

public sealed record RecentPayment(string ReceiptNumber, string Consumer, string Channel, DateOnly Date, decimal Amount);

/// <summary>What is happening today and what waits on someone. Trends over months belong to the analytics page, not here.</summary>
public sealed record DashboardDto(
    ConsumerCounts Consumers,
    DashboardPeriod? Period,
    decimal CollectedToday, int PaymentsToday, decimal CollectedMonth,
    decimal Outstanding, decimal Overdue,
    int PendingApprovals, int OpenDisputes, int PendingMemos,
    IReadOnlyList<RecentPayment> RecentPayments);

public interface IAnalyticsService
{
    Task<DashboardDto> DashboardAsync(CancellationToken token);
    Task<AnalyticsDto> AnalyticsAsync(DateOnly? from, DateOnly? to, CancellationToken token);
}

/// <summary>
/// Figures for the dashboard and the analytics page. Revenue counts posted and released bills only (drafts can still change)
/// and collections count posted payments only (a reversed payment is money that never stayed).
/// </summary>
public sealed class AnalyticsService(IUnitOfWorkService uow, IAgingService aging, TimeProvider clock) : IAnalyticsService
{
    private readonly WaterWorksContext db = uow.Context;

    public const int MaxMonths = 36;

    public async Task<DashboardDto> DashboardAsync(CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var counts = await CountsAsync(token);

        var collected = await db.Payments.AsNoTracking().Where(p => p.PaymentState == PaymentStatus.Posted && p.TransactionDate >= monthStart && p.TransactionDate <= today)
            .Select(p => new { p.TransactionDate, p.Amount }).ToListAsync(token);

        var agingReport = await aging.GetAsync(today, token);
        // Everything past the first bucket is older than the shortest boundary: that is what is overdue.
        var overdue = agingReport.Totals.Skip(1).Sum();

        var period = await db.BillingPeriods.AsNoTracking().Where(p => !p.IsLocked).OrderBy(p => p.Year).ThenBy(p => p.Month).FirstOrDefaultAsync(token);
        DashboardPeriod? view = null;
        if (period is not null)
        {
            var consumers = await db.Consumers.AsNoTracking().Where(c => c.ConsumerState == ConsumerStatus.Active && c.FlatRateAmount == null
                && db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null))
                .Select(c => new { c.Id, Zone = c.Route.Zone.Name }).ToListAsync(token);
            var readIds = (await db.Readings.AsNoTracking().Where(r => r.BillingPeriodId == period.Id).Select(r => r.ConsumerId).ToListAsync(token)).ToHashSet();
            var metered = consumers.Count;
            var read = consumers.Count(c => readIds.Contains(c.Id));
            var zones = consumers.GroupBy(c => c.Zone).OrderBy(g => g.Key).Select(g => new DashboardZone(g.Key, g.Count(), g.Count(c => readIds.Contains(c.Id)))).ToList();
            var bills = await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id).GroupBy(b => b.BillState == BillStatus.Draft).Select(g => new { Draft = g.Key, N = g.Count() }).ToListAsync(token);
            view = new DashboardPeriod(period.Name, metered, read, metered == 0 ? 0m : Math.Round(100m * read / metered, 1),
                bills.Where(b => b.Draft).Sum(b => b.N), bills.Where(b => !b.Draft).Sum(b => b.N), zones);
        }

        var recent = await db.Payments.AsNoTracking().Where(p => p.PaymentState == PaymentStatus.Posted).OrderByDescending(p => p.CreatedAt).Take(8)
            .Select(p => new RecentPayment(p.ReceiptNumber, p.Consumer.Name, p.Channel.Name, p.TransactionDate, p.Amount)).ToListAsync(token);

        return new DashboardDto(counts, view,
            collected.Where(p => p.TransactionDate == today).Sum(p => p.Amount), collected.Count(p => p.TransactionDate == today), collected.Sum(p => p.Amount),
            agingReport.Total, overdue,
            await db.ApprovalInstances.AsNoTracking().CountAsync(a => a.State == ApprovalState.InProgress, token),
            await db.BillDisputes.AsNoTracking().CountAsync(d => d.DisputeState == DisputeStatus.Open, token),
            await db.Adjustments.AsNoTracking().CountAsync(a => a.AdjustmentState == AdjustmentStatus.Pending, token),
            recent);
    }

    public async Task<AnalyticsDto> AnalyticsAsync(DateOnly? from, DateOnly? to, CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var end = to ?? today;
        var start = from ?? new DateOnly(end.Year, end.Month, 1).AddMonths(-11);
        if (end < start) throw new RuleException("The end date can't be before the start date.");
        start = new DateOnly(start.Year, start.Month, 1);
        if ((end.Year - start.Year) * 12 + end.Month - start.Month + 1 > MaxMonths) throw new RuleException($"Choose at most {MaxMonths} months.");

        var months = await SeriesAsync(start, end, token);
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.BillDate >= start && b.BillDate <= end)
            .Select(b => new { b.Classification, b.ZoneName, b.CurrentCharges, b.Consumption }).ToListAsync(token);
        var payments = await db.Payments.AsNoTracking().Where(p => p.PaymentState == PaymentStatus.Posted && p.TransactionDate >= start && p.TransactionDate <= end)
            .Select(p => new { Channel = p.Channel.Name, p.Amount, p.ConsumerId }).ToListAsync(token);

        static IReadOnlyList<BreakdownItem> Group<T>(IEnumerable<T> items, Func<T, string> key, Func<T, decimal> amount, Func<T, decimal> use) =>
            items.GroupBy(key).Select(g => new BreakdownItem(g.Key, g.Sum(amount), g.Sum(use), g.Count())).OrderByDescending(i => i.Amount).ToList();

        var report = await aging.GetAsync(today, token);
        var billed = months.Sum(m => m.Billed);
        var collected = months.Sum(m => m.Collected);
        return new AnalyticsDto(start.ToString("yyyy-MM-dd"), end.ToString("yyyy-MM-dd"), months,
            billed, collected, months.Sum(m => m.Consumption), Efficiency(billed, collected),
            Group(bills, b => b.Classification, b => b.CurrentCharges, b => b.Consumption),
            Group(bills, b => b.ZoneName, b => b.CurrentCharges, b => b.Consumption),
            Group(payments, p => p.Channel, p => p.Amount, _ => 0m),
            report.Buckets.Select((label, i) => new BucketItem(label, report.Totals[i])).ToList(), report.Total,
            report.Rows.OrderByDescending(r => r.Total).Take(10).Select(r => new DelinquentItem(r.ConsumerId, r.AccountNo, r.Name, r.Route, r.Total, r.Amounts[^1])).ToList(),
            await CountsAsync(token),
            bills.Count, bills.Count == 0 ? 0m : Math.Round(bills.Sum(b => b.CurrentCharges) / bills.Count, 2), bills.Count == 0 ? 0m : Math.Round(bills.Sum(b => b.Consumption) / bills.Count, 1),
            payments.Select(p => p.ConsumerId).Distinct().Count(), payments.Count, payments.Count == 0 ? 0m : Math.Round(payments.Sum(p => p.Amount) / payments.Count, 2));
    }

    private static decimal? Efficiency(decimal billed, decimal collected) => billed <= 0 ? null : Math.Round(100m * collected / billed, 1);

    private async Task<ConsumerCounts> CountsAsync(CancellationToken token)
    {
        var rows = await db.Consumers.AsNoTracking().GroupBy(c => c.ConsumerState).Select(g => new { g.Key, N = g.Count() }).ToListAsync(token);
        int Of(ConsumerStatus s) => rows.Where(r => r.Key == s).Sum(r => r.N);
        return new ConsumerCounts(Of(ConsumerStatus.Active), Of(ConsumerStatus.Disconnected), Of(ConsumerStatus.Closed), Of(ConsumerStatus.Applicant));
    }

    /// <summary>A point for every month from the month of <paramref name="from"/> to the month of <paramref name="to"/>, empty months included so a chart has no gaps.</summary>
    private async Task<IReadOnlyList<MonthPoint>> SeriesAsync(DateOnly from, DateOnly to, CancellationToken token)
    {
        var start = new DateOnly(from.Year, from.Month, 1);
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.BillDate >= start && b.BillDate <= to)
            .Select(b => new { b.BillDate, b.CurrentCharges, b.Consumption }).ToListAsync(token);
        var payments = await db.Payments.AsNoTracking().Where(p => p.PaymentState == PaymentStatus.Posted && p.TransactionDate >= start && p.TransactionDate <= to)
            .Select(p => new { p.TransactionDate, p.Amount }).ToListAsync(token);
        var points = new List<MonthPoint>();
        for (var m = start; m <= to; m = m.AddMonths(1))
        {
            var billed = bills.Where(b => b.BillDate.Year == m.Year && b.BillDate.Month == m.Month).Sum(b => b.CurrentCharges);
            var collected = payments.Where(p => p.TransactionDate.Year == m.Year && p.TransactionDate.Month == m.Month).Sum(p => p.Amount);
            var use = bills.Where(b => b.BillDate.Year == m.Year && b.BillDate.Month == m.Month).Sum(b => b.Consumption);
            points.Add(new MonthPoint(m.ToString("yyyy-MM"), billed, collected, use, Efficiency(billed, collected)));
        }
        return points;
    }
}
