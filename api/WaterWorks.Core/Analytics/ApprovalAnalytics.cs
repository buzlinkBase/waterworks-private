using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Analytics;

/// <summary>What was asked for, how it was decided and how long that took, by the day it was asked. Requests belong to the office, so no zone filter applies.</summary>
internal sealed class ApprovalAnalytics(WaterWorksContext db, DateOnly today) : IAnalyticsArea
{
    private static readonly Dictionary<ApprovalType, string> Labels = new()
    {
        [ApprovalType.Memo] = "Memos", [ApprovalType.Discount] = "Discounts", [ApprovalType.Connection] = "New connections", [ApprovalType.Disconnection] = "Disconnections",
        [ApprovalType.Transfer] = "Connection transfers", [ApprovalType.JobOrder] = "Job orders",
    };

    private sealed record Step(ApprovalActionKind Kind, string By, DateTime At);
    private sealed record Request(Guid Id, ApprovalType Type, ApprovalState State, string Title, string Detail, decimal? Amount, string AskedBy, DateTime At, List<Step> Steps)
    {
        public DateOnly On { get; } = LocalClock.DateOf(At);
        public DateTime? DecidedAt => State is ApprovalState.Approved or ApprovalState.Declined ? Steps.Where(s => s.Kind != ApprovalActionKind.Reassigned).Select(s => (DateTime?)s.At).Max() : null;
        public decimal? Days => DecidedAt is { } at ? Math.Max(0, (decimal)(at - At).TotalDays) : null;
        public IEnumerable<string> Deciders => Steps.Where(s => s.Kind != ApprovalActionKind.Reassigned).Select(s => s.By).Distinct();
    }

    private async Task<List<Request>> LoadAsync(DateOnly from, DateOnly to, CancellationToken token)
    {
        var period = new AnalyticsPeriod(from, to);
        var (after, before) = period.Times;
        return (await db.ApprovalInstances.AsNoTracking().Where(a => a.RequestedAt >= after && a.RequestedAt < before)
            .Select(a => new Request(a.Id, a.Type, a.State, a.Title, a.Detail, a.Amount, a.RequestedBy, a.RequestedAt, a.Actions.Select(s => new Step(s.Kind, s.ActorName, s.CreatedAt)).ToList())).ToListAsync(token)).Where(a => period.Covers(a.On)).ToList();
    }

    private static decimal? DaysOf(IEnumerable<Request> requests) => Average(requests.Where(r => r.Days is not null).Select(r => r.Days!.Value));
    private static int Count(IEnumerable<Request> requests, ApprovalState state) => requests.Count(r => r.State == state);

    public async Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var before = period.Before(today);
        var all = await LoadAsync(before.From, period.To, token);
        var now = all.Where(r => period.Covers(r.On)).ToList();
        var waiting = await db.ApprovalInstances.AsNoTracking().CountAsync(a => a.State == ApprovalState.InProgress, token);
        AnalyticsKpi Of(string key, string label, Func<List<Request>, decimal?> of, AnalyticsUnit unit = AnalyticsUnit.Count) => new(key, label, of(now), of(all.Where(r => before.Covers(r.On)).ToList()), unit);
        AnalyticsKpi[] kpis =
        [
            Of("sent", "Requests", r => r.Count),
            Of("rate", "Approved, of those decided", r => Percent(Count(r, ApprovalState.Approved), Count(r, ApprovalState.Approved) + Count(r, ApprovalState.Declined)), AnalyticsUnit.Percent),
            Of("days", "Average days to decide", DaysOf, AnalyticsUnit.Days),
            Of("declined", "Declined", r => Count(r, ApprovalState.Declined)),
            new("pending", "Waiting", waiting, null, AnalyticsUnit.Count, true),
        ];
        (string, decimal?)[] Sum(List<Request> r) => [("sent", r.Count), ("approved", Count(r, ApprovalState.Approved)), ("declined", Count(r, ApprovalState.Declined)), ("waiting", Count(r, ApprovalState.InProgress)), ("cancelled", Count(r, ApprovalState.Cancelled)), ("days", DaysOf(r))];
        var points = period.Months.Select(month => { var part = period.Of(month); return new AnalyticsPoint(AnalyticsPeriod.Label(month), Values(Sum(now.Where(r => part.Covers(r.On)).ToList()))); }).ToList();
        AnalyticsColumn[] columns = [Number("sent", "Requests"), Number("approved", "Approved"), Number("declined", "Declined"), Number("waiting", "Waiting"), Number("cancelled", "Cancelled"), Days("days", "Days to decide")];
        return new AnalyticsResult(period.From, period.To, kpis, columns, points,
        [
            By("kind", "By kind of request", columns, now, r => (r.Type.ToString(), Labels[r.Type]), Sum),
            By("approver", "By who decided", [Number("decided", "Requests"), Number("approved", "Approved"), Number("declined", "Declined")], now.SelectMany(r => r.Steps.Where(s => s.Kind != ApprovalActionKind.Reassigned).DistinctBy(s => (s.By, s.Kind)).Select(s => (r.Id, s.By, s.Kind))), x => (x.By, x.By),
                x => [("decided", x.Select(i => i.Id).Distinct().Count()), ("approved", x.Count(i => i.Kind == ApprovalActionKind.Approved)), ("declined", x.Count(i => i.Kind == ApprovalActionKind.Declined))]),
            By("asker", "By who asked", columns, now, r => (r.AskedBy, r.AskedBy), Sum),
        ]);
    }

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token)
    {
        var part = period.In(drill.Month);
        // Waiting today is whatever still waits, however long ago it was asked.
        var requests = drill.Figure == "pending" ? await LoadAsync(new DateOnly(2000, 1, 1), today, token) : await LoadAsync(part.From, part.To, token);
        Func<Request, bool> of = drill.Figure switch
        {
            "sent" => _ => true,
            "approved" => r => r.State == ApprovalState.Approved,
            "declined" => r => r.State == ApprovalState.Declined,
            "waiting" or "pending" => r => r.State == ApprovalState.InProgress,
            "cancelled" => r => r.State == ApprovalState.Cancelled,
            "rate" => r => r.State is ApprovalState.Approved or ApprovalState.Declined,
            "days" => r => r.Days is not null,
            "kind" => r => r.Type.ToString() == drill.Key,
            "approver" => r => r.Deciders.Contains(drill.Key ?? ""),
            "asker" => r => r.AskedBy == (drill.Key ?? ""),
            _ => throw NoSuchFigure(),
        };
        // The amounts are of different things (a memo, fees, what is owed), so they are not added up.
        return AnalyticsRecords.Of(requests.Where(of).Select(r => new AnalyticsRecord($"approval-{r.Type.ToString().ToLowerInvariant()}", r.Id, null, r.Title, r.On, r.Detail, r.State == ApprovalState.InProgress ? "Waiting" : r.State.ToString(), r.Amount,
            r.Days is { } days ? $"Decided in {days:0.#} days" : $"Asked by {r.AskedBy}"))) with { TotalAmount = null };
    }
}
