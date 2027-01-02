using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Aging;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Analytics;

public sealed record ConsumerCounts(int Active, int Disconnected, int Closed, int Applicants);

public sealed record DashboardZone(string Name, int Metered, int Read);

public sealed record DashboardPeriod(Guid Id, string Name, int Metered, int Read, decimal ReadPercent, int DraftBills, int PostedBills, IReadOnlyList<DashboardZone> Zones);

public sealed record RecentPayment(Guid Id, string ReceiptNumber, Guid ConsumerId, string Consumer, string Channel, DateOnly Date, decimal Amount);

/// <summary>What is happening today and what waits on someone. Trends over months belong to the analytics page, not here.</summary>
public sealed record DashboardDto(
    ConsumerCounts Consumers,
    DashboardPeriod? Period,
    decimal CollectedToday, int PaymentsToday, decimal CollectedMonth,
    decimal Outstanding, decimal Overdue,
    int PendingApprovals, int OpenDisputes, int PendingMemos,
    IReadOnlyList<RecentPayment> RecentPayments,
    DateOnly Today);

public interface IAnalyticsService
{
    Task<DashboardDto> DashboardAsync(CancellationToken token);

    /// <summary>The headline figures, monthly series and breakdowns of one area.</summary>
    Task<AnalyticsResult> GetAsync(AnalyticsArea area, AnalyticsQuery query, CancellationToken token);

    /// <summary>The bills, payments, orders or consumers behind one figure. They add up to it, because both are worked out from the same rows.</summary>
    Task<AnalyticsRecords> RecordsAsync(AnalyticsArea area, AnalyticsQuery query, AnalyticsDrill drill, CancellationToken token);
}

internal interface IAnalyticsArea
{
    Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token);
    Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token);
}

/// <summary>
/// Figures for the dashboard and the analytics page. Revenue counts posted and released bills only (drafts can still change)
/// and collections count posted payments only (a reversed payment is money that never stayed).
/// </summary>
public sealed class AnalyticsService(IUnitOfWorkService uow, IAgingService aging, TimeProvider clock) : IAnalyticsService
{
    private readonly WaterWorksContext db = uow.Context;

    private DateOnly Today => LocalClock.Today(clock);

    public async Task<AnalyticsResult> GetAsync(AnalyticsArea area, AnalyticsQuery query, CancellationToken token) =>
        await (await OpenAsync(area, query, token)).GetAsync(AnalyticsPeriod.Of(query, Today), token);

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsArea area, AnalyticsQuery query, AnalyticsDrill drill, CancellationToken token) =>
        await (await OpenAsync(area, query, token)).RecordsAsync(AnalyticsPeriod.Of(query, Today), drill, token);

    private async Task<IAnalyticsArea> OpenAsync(AnalyticsArea area, AnalyticsQuery query, CancellationToken token)
    {
        if (area == AnalyticsArea.Approvals) return new ApprovalAnalytics(db, Today);
        var scope = await AnalyticsScope.LoadAsync(db, query, token);
        return area switch
        {
            AnalyticsArea.Billing => new BillingAnalytics(db, scope, query, Today),
            AnalyticsArea.Collections => new CollectionAnalytics(db, scope, Today),
            AnalyticsArea.Receivables => new ReceivablesAnalytics(db, aging, scope, Today),
            AnalyticsArea.Water => new WaterAnalytics(db, scope, Today),
            AnalyticsArea.Service => new ServiceAnalytics(db, scope, Today),
            AnalyticsArea.Corrections => new CorrectionAnalytics(db, scope, Today),
            AnalyticsArea.Maintenance => new MaintenanceAnalytics(db, scope, Today, clock.GetUtcNow().UtcDateTime),
            AnalyticsArea.Classifications => new ClassificationAnalytics(db, aging, scope, Today),
            _ => throw new NotFoundException("That page"),
        };
    }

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
            view = new DashboardPeriod(period.Id, period.Name, metered, read, metered == 0 ? 0m : Math.Round(100m * read / metered, 1),
                bills.Where(b => b.Draft).Sum(b => b.N), bills.Where(b => !b.Draft).Sum(b => b.N), zones);
        }

        var recent = await db.Payments.AsNoTracking().Where(p => p.PaymentState == PaymentStatus.Posted).OrderByDescending(p => p.CreatedAt).Take(8)
            .Select(p => new RecentPayment(p.Id, p.ReceiptNumber, p.ConsumerId, p.Consumer.Name, p.Channel.Name, p.TransactionDate, p.Amount)).ToListAsync(token);

        return new DashboardDto(counts, view,
            collected.Where(p => p.TransactionDate == today).Sum(p => p.Amount), collected.Count(p => p.TransactionDate == today), collected.Sum(p => p.Amount),
            agingReport.Total, overdue,
            await db.ApprovalInstances.AsNoTracking().CountAsync(a => a.State == ApprovalState.InProgress, token),
            await db.BillDisputes.AsNoTracking().CountAsync(d => d.DisputeState == DisputeStatus.Open, token),
            await db.Adjustments.AsNoTracking().CountAsync(a => a.AdjustmentState == AdjustmentStatus.Pending, token),
            recent, today);
    }

    private async Task<ConsumerCounts> CountsAsync(CancellationToken token)
    {
        var rows = await db.Consumers.AsNoTracking().GroupBy(c => c.ConsumerState).Select(g => new { g.Key, N = g.Count() }).ToListAsync(token);
        int Of(ConsumerStatus s) => rows.Where(r => r.Key == s).Sum(r => r.N);
        return new ConsumerCounts(Of(ConsumerStatus.Active), Of(ConsumerStatus.Disconnected), Of(ConsumerStatus.Closed), Of(ConsumerStatus.Applicant));
    }
}
