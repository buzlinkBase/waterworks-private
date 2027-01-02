using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Maintenance;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Analytics;

/// <summary>
/// Problems reported and repairs made. What came in goes by the day it was reported; time, cost and being on time go by the day the work was
/// finished. A problem at no consumer belongs to its zone, and to no classification.
/// </summary>
internal sealed class MaintenanceAnalytics(WaterWorksContext db, AnalyticsScope scope, DateOnly today, DateTime now) : IAnalyticsArea
{


    private sealed record Job(JobOrder J, DateTime Now)
    {
        public DateOnly ReportedOn { get; } = LocalClock.DateOf(J.ReportedAt);
        public DateOnly? DoneOn { get; } = J.DoneAt is { } d ? LocalClock.DateOf(d) : null;
        public bool IsOpen => JobTargets.IsOpen(J.JobState);
        public Timeliness Timing => JobTargets.Repair(J, Now, 0);
        public bool IsLate => IsOpen && (Timing == Timeliness.Late && J.DoneAt is null || JobTargets.Response(J, Now, 0) == Timeliness.Late && J.StartedAt is null);
        public (string, string) ByType => (J.ProblemTypeId.ToString(), J.ProblemType.Name);
        public (string, string) ByZone => J.Zone is { } z ? (z.Id.ToString(), $"{z.Name}, {z.Barangay.Name}") : ("none", "No zone");
        public (string, string) ByCrew => J.Crew is { } c ? (c.Id.ToString(), c.Name) : ("none", "Not assigned");
        public (string, string) ByCause => (J.Cause ?? "none", J.Cause ?? "No cause recorded");
    }
    private sealed record Call(Guid Id, string Number, Guid? ConsumerId, DateOnly On, string Who, string Problem, ServiceRequestStatus State, RequestSource Source);

    private bool Has(Guid? zone, Guid? classification) => scope.IsEveryone || (zone is { } z && scope.Has(z, classification ?? Guid.Empty));

    private async Task<List<Job>> JobsAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var (after, before) = period.Times;
        return (await db.JobOrders.AsNoTracking().Include(j => j.ProblemType).Include(j => j.Zone!.Barangay).Include(j => j.Crew).Include(j => j.Consumer)
                .Where(j => (j.ReportedAt >= after && j.ReportedAt < before) || (j.DoneAt >= after && j.DoneAt < before) || JobTargets.Open.Contains(j.JobState)).ToListAsync(token))
            .Where(j => Has(j.ZoneId, j.Consumer?.ClassificationId)).Select(j => new Job(j, now)).ToList();
    }

    private async Task<List<Call>> CallsAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var (after, before) = period.Times;
        return (await db.ServiceRequests.AsNoTracking().Where(r => r.ReportedAt >= after && r.ReportedAt < before)
                .Select(r => new { r.Id, r.RequestNumber, r.ConsumerId, r.ReportedAt, r.ReporterName, Problem = r.ProblemType.Name, r.RequestState, r.Source, r.ZoneId, Kind = r.Consumer == null ? (Guid?)null : r.Consumer.ClassificationId }).ToListAsync(token))
            .Where(r => Has(r.ZoneId, r.Kind)).Select(r => new Call(r.Id, r.RequestNumber, r.ConsumerId, LocalClock.DateOf(r.ReportedAt), r.ReporterName, r.Problem, r.RequestState, r.Source)).ToList();
    }

    private static decimal? OnTime(IReadOnlyCollection<Job> done) => Percent(done.Count(j => j.Timing == Timeliness.OnTime), done.Count(j => j.Timing is Timeliness.OnTime or Timeliness.Late));
    private static decimal? HoursOf(IEnumerable<Job> done) => Average(done.Select(j => JobTargets.RepairHours(j.J)!.Value));
    private static AnalyticsColumn HoursColumn(string key, string label) => new(key, label, AnalyticsUnit.Hours);
    private static decimal Lost(IEnumerable<Job> done) => done.Sum(j => j.J.WaterLost ?? 0m);

    public async Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var before = period.Before(today);
        var all = new AnalyticsPeriod(before.From, period.To);
        var (jobs, calls) = (await JobsAsync(all, token), await CallsAsync(all, token));
        List<Job> Done(AnalyticsPeriod p) => jobs.Where(j => p.Covers(j.DoneOn)).ToList();
        AnalyticsKpi Of(string key, string label, Func<AnalyticsPeriod, decimal?> of, AnalyticsUnit unit = AnalyticsUnit.Count) => new(key, label, of(period), of(before), unit);
        AnalyticsKpi[] kpis =
        [
            Of("requests", "Problems reported", p => calls.Count(c => p.Covers(c.On))),
            Of("jobs", "Jobs taken on", p => jobs.Count(j => p.Covers(j.ReportedOn))),
            Of("finished", "Jobs finished", p => Done(p).Count),
            Of("ontime", "Finished on time", p => OnTime(Done(p)), AnalyticsUnit.Percent),
            Of("hours", "Average hours from report to repair", p => HoursOf(Done(p)), AnalyticsUnit.Hours),
            Of("cost", "Cost of the work", p => Done(p).Sum(j => j.J.ActualCost), AnalyticsUnit.Currency),
            Of("lost", "Water lost, estimated", p => Lost(Done(p)), AnalyticsUnit.Volume),
            new("open", "Open jobs", jobs.Count(j => j.IsOpen), null, AnalyticsUnit.Count, true),
            new("late", "Late now", jobs.Count(j => j.IsLate), null, AnalyticsUnit.Count, true),
        ];
        var points = period.Months.Select(month =>
        {
            var part = period.Of(month);
            var done = Done(part);
            return new AnalyticsPoint(AnalyticsPeriod.Label(month), Values(("requests", calls.Count(c => part.Covers(c.On))), ("jobs", jobs.Count(j => part.Covers(j.ReportedOn))), ("finished", done.Count), ("ontime", OnTime(done)), ("hours", HoursOf(done)),
                ("cost", done.Sum(j => j.J.ActualCost)), ("lost", Lost(done)), ("rework", done.Count(j => j.J.ReworkCount > 0))));
        }).ToList();

        var finished = Done(period);
        AnalyticsColumn[] columns = [Number("finished", "Finished"), Rate("ontime", "On time"), HoursColumn("hours", "Average hours"), Money("cost", "Cost")];
        (string, decimal?)[] Sum(List<Job> g) => [("finished", g.Count), ("ontime", OnTime(g)), ("hours", HoursOf(g)), ("cost", g.Sum(j => j.J.ActualCost))];
        return new AnalyticsResult(period.From, period.To, kpis, [Number("requests", "Problems reported"), Number("jobs", "Jobs taken on"), Number("finished", "Jobs finished"), Rate("ontime", "Finished on time"),
            HoursColumn("hours", "Hours from report to repair"), Money("cost", "Cost of the work"), Volume("lost", "Water lost, estimated"), Number("rework", "Sent back")], points,
        [
            Listing("state", "Open jobs by status, today", [Number("jobs", "Jobs"), Number("late", "Late")], JobTargets.Open.Select(s => (s.ToString(), s == JobOrderStatus.Done ? "To be checked" : Words(s))).ToList(), jobs, j => j.J.JobState.ToString(), g => [("jobs", g.Count), ("late", g.Count(j => j.IsLate))]),
            By("type", "By kind of problem", columns, finished, j => j.ByType, Sum),
            By("zone", "By zone", columns, finished, j => j.ByZone, Sum),
            By("crew", "By crew", columns, finished, j => j.ByCrew, Sum),
            By("cause", "Causes found", [Number("finished", "Repairs"), Volume("lost", "Water lost"), Money("cost", "Cost")], finished.Where(j => j.J.Kind == JobOrderKind.Corrective), j => j.ByCause, g => [("finished", g.Count), ("lost", Lost(g)), ("cost", g.Sum(j => j.J.ActualCost))]),
            By("source", "How problems were reported", [Number("requests", "Reports")], calls.Where(c => period.Covers(c.On)), c => (c.Source.ToString(), Words(c.Source)), g => [("requests", g.Count)]),
        ]);
    }

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token)
    {
        var part = period.In(drill.Month);
        if (drill.Figure is "requests" or "source")
            return AnalyticsRecords.Of((await CallsAsync(part, token)).Where(c => part.Covers(c.On) && (drill.Figure == "requests" || c.Source.ToString() == drill.Key)).Select(c => new AnalyticsRecord("request", c.Id, c.ConsumerId, c.Number, c.On, c.Problem, Words(c.State), null, c.Who)));

        bool Done(Job j) => part.Covers(j.DoneOn);
        (Func<Job, bool> Of, Func<Job, decimal?>? Amount, AnalyticsUnit Unit) chosen = drill.Figure switch
        {
            "jobs" => (j => part.Covers(j.ReportedOn), null, AnalyticsUnit.Count),
            "finished" => (Done, null, AnalyticsUnit.Count),
            "ontime" => (j => Done(j) && j.Timing is Timeliness.OnTime or Timeliness.Late, null, AnalyticsUnit.Count),
            "hours" => (Done, j => JobTargets.RepairHours(j.J), AnalyticsUnit.Hours),
            "cost" => (j => Done(j) && j.J.ActualCost != 0, j => j.J.ActualCost, AnalyticsUnit.Currency),
            "lost" => (j => Done(j) && j.J.WaterLost > 0, j => j.J.WaterLost, AnalyticsUnit.Volume),
            "rework" => (j => Done(j) && j.J.ReworkCount > 0, null, AnalyticsUnit.Count),
            "open" => (j => j.IsOpen, null, AnalyticsUnit.Count),
            "late" => (j => j.IsLate, null, AnalyticsUnit.Count),
            "state" => (j => j.IsOpen && j.J.JobState.ToString() == drill.Key, null, AnalyticsUnit.Count),
            "type" => (j => Done(j) && j.ByType.Item1 == drill.Key, j => j.J.ActualCost, AnalyticsUnit.Currency),
            "zone" => (j => Done(j) && j.ByZone.Item1 == drill.Key, j => j.J.ActualCost, AnalyticsUnit.Currency),
            "crew" => (j => Done(j) && j.ByCrew.Item1 == drill.Key, j => j.J.ActualCost, AnalyticsUnit.Currency),
            "cause" => (j => Done(j) && j.J.Kind == JobOrderKind.Corrective && j.ByCause.Item1 == drill.Key, j => j.J.ActualCost, AnalyticsUnit.Currency),
            _ => throw NoSuchFigure(),
        };
        var records = AnalyticsRecords.Of((await JobsAsync(part, token)).Where(chosen.Of).Select(j => new AnalyticsRecord("job", j.J.Id, j.J.ConsumerId, j.J.JobNumber, j.DoneOn ?? j.ReportedOn, j.J.ProblemType.Name, Words(j.J.JobState), chosen.Amount?.Invoke(j),
            j.Timing == Timeliness.Late ? "Late" : j.J.Consumer?.Name ?? j.J.Address)), chosen.Unit);
        // Hours are an average on the page, so their sum says nothing.
        return drill.Figure == "hours" ? records with { TotalAmount = null } : records;
    }
}
