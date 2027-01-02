using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.ConsumerCharges;
using WaterWorks.Core.Maintenance;
using WaterWorks.Domain.Entities;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Reports;

/// <summary>
/// Repairs and scheduled care. Reports about how much came in go by the day a problem was reported; reports about the work done go by
/// the day it was finished, and open the register with the status "Finished", so both always count the same jobs.
/// </summary>
public sealed partial class ReportService
{
    private const string Finished = "Finished", NoZone = "No zone", NoCrew = "Not assigned", NoTechnician = "Nobody named", NoCause = "No cause recorded", AnyLeak = "Any leak";
    private const string StartedInTime = "Started on time", StartedLate = "Started late", NotStarted = "Not started yet", FinishedInTime = "Finished on time", FinishedLate = "Finished late", NotFinished = "Not finished yet";
    private static readonly (string Name, int Least)[] Ages = [("0 to 2 days", 0), ("3 to 7 days", 3), ("8 to 30 days", 8), ("Over 30 days", 31)];

    private static readonly ReportInfo[] MaintenanceReports =
    [
        new("job-register", "Maintenance", "Job order register", "Every job order reported in the dates: what, where, who, how long it took, what it cost and whether it was on time.", false, true),
        new("open-jobs", "Maintenance", "Open jobs", "Every job not closed yet today, the longest waiting first, with who has it and what it waits for.", false, false),
        new("job-backlog", "Maintenance", "Backlog by age", "Open jobs today by crew and by how long ago they were reported.", false, false),
        new("request-register", "Maintenance", "Service request register", "Every problem reported in the dates: how it came in, how soon the office saw it, its job order and how it ended.", false, true),
        new("deadlines", "Maintenance", "Deadlines met", "Jobs reported in the dates that were started and finished on time or late, by problem and priority. Jobs without a target are left out of the percentages.", false, true),
        new("late-jobs", "Maintenance", "Late jobs", "Jobs reported in the dates that missed a deadline, and every open job that is late now: how late, who has it and what held it up.", false, true),
        new("turnaround", "Maintenance", "Turnaround time", "How long each stage took, for jobs finished in the dates: the average, the middle and the longest.", false, true),
        new("jobs-by-type", "Maintenance", "Jobs by problem", "Jobs reported in the dates by kind of problem, with average time and cost.", false, true),
        new("jobs-by-zone", "Maintenance", "Jobs by zone", "Jobs reported in the dates by zone, with average time and cost.", false, true),
        new("causes", "Maintenance", "Causes found", "Why things broke, by problem and zone, for jobs finished in the dates.", false, true),
        new("job-costs", "Maintenance", "Job costs", "Materials, labor and other costs of each job finished in the dates, against its estimate.", false, true),
        new("materials-used", "Maintenance", "Materials used", "How much of each material was planned and used, and what it cost, for jobs finished in the dates.", false, true),
        new("crew-performance", "Maintenance", "Crew and technician performance", "Jobs each crew and technician finished in the dates: hours, on time, sent back and cost.", false, true),
        new("repeat-repairs", "Maintenance", "Repeat repairs", "Repairs reported in the dates soon after the same problem was fixed at the same consumer, asset or spot. The settings say how soon and how near.", false, true),
        new("rework", "Maintenance", "Work sent back", "Each time finished work failed its check in the dates, and why.", false, true),
        new("asset-history", "Maintenance", "Asset repair history", "For each asset with jobs finished in the dates: failures, hours out of order, cost and days between failures.", false, true),
        new("preventive", "Maintenance", "Preventive maintenance", "Scheduled care due in the dates: done on time, done late, late now, cancelled or still to come.", false, true),
        new("leaks", "Maintenance", "Leaks and water lost", "Leaks reported in the dates by month and zone, with the water the crews estimate was lost.", false, true),
        new("interruptions", "Maintenance", "Water interruptions", "Planned and emergency interruptions that started in the dates: hours, consumers and consumer-hours without water.", false, true),
        new("repair-charges", "Maintenance", "Charged to consumers", "Repairs charged to consumers in the dates, and what is still unpaid. Installments are paid with the bills, so for those it shows how much the bills have carried.", false, true),
        new("unapproved-emergencies", "Maintenance", "Emergencies started without approval", "Emergency jobs reported in the dates whose estimate needed approval and which went ahead without it.", false, true),
    ];

    private static ReportLink ToJob(Guid id) => new("job", id);
    private static ReportLink ToRequest(Guid id) => new("request", id);
    private static ReportLink ToAsset(Guid id) => new("asset", id);

    private async Task<ReportResult?> MaintenanceAsync(string key, ReportQuery q, CancellationToken token) => key switch
    {
        "job-register" => await JobRegisterAsync(q, token),
        "open-jobs" => await OpenJobsAsync(q, token),
        "job-backlog" => await BacklogAsync(token),
        "request-register" => await RequestRegisterAsync(q, token),
        "deadlines" => await DeadlinesAsync(q, token),
        "late-jobs" => await LateJobsAsync(q, token),
        "turnaround" => await TurnaroundAsync(q, token),
        "jobs-by-type" => await JobsByAsync(q, "jobs-by-type", ["Problem"], j => [j.Problem], r => new ReportQuery(ProblemType: (string)r[0]!), token),
        "jobs-by-zone" => await JobsByAsync(q, "jobs-by-zone", ["Barangay", "Zone"], j => [j.Barangay, j.Zone], r => new ReportQuery(Barangay: (string)r[0]!, Zone: (string)r[1]!), token),
        "causes" => await CausesAsync(q, token),
        "job-costs" => await JobCostsAsync(q, token),
        "materials-used" => await MaterialsAsync(q, token),
        "crew-performance" => await CrewPerformanceAsync(q, token),
        "repeat-repairs" => await RepeatsAsync(q, token),
        "rework" => await ReworkAsync(q, token),
        "asset-history" => await AssetHistoryAsync(q, token),
        "preventive" => await PreventiveAsync(q, token),
        "leaks" => await LeaksAsync(q, token),
        "interruptions" => await InterruptionsAsync(q, token),
        "repair-charges" => await RepairChargesAsync(q, token),
        "unapproved-emergencies" => await UnapprovedAsync(q, token),
        _ => null,
    };

    // ── The jobs behind them ───────────────────────────────────────────────────────────────────────

    /// <summary>A job with the words the reports show and narrow by.</summary>
    private sealed record JobRow(JobOrder J, DateTime Now)
    {
        public string Problem => J.ProblemType.Name;
        public string Zone => J.Zone?.Name ?? NoZone;
        public string Barangay => J.Zone?.Barangay.Name ?? "";
        public string Crew => J.Crew?.Name ?? NoCrew;
        public string Technician => J.TechnicianName ?? NoTechnician;
        public string Cause => J.Cause ?? NoCause;
        public string Status => Words(J.JobState);
        public string Place => string.Join(", ", new[] { J.Consumer is { } c ? $"{c.Name} ({c.AccountNo})" : null, J.Asset?.Name, J.Address }.Where(x => !string.IsNullOrEmpty(x)).Distinct());
        public DateOnly ReportedOn => LocalClock.DateOf(J.ReportedAt);
        public DateOnly? DoneOn => J.DoneAt is { } d ? LocalClock.DateOf(d) : null;
        public int Days => Math.Max(0, LocalClock.DateOf(Now).DayNumber - ReportedOn.DayNumber);
        public string Age => Ages.Last(a => Days >= a.Least).Name;
        public bool IsDone => J.DoneAt is not null;

        /// <summary>Null: no target, or dropped before it could be met.</summary>
        public string? Response => JobTargets.Response(J, Now, 0) switch { Timeliness.None => null, Timeliness.Late => StartedLate, _ => J.StartedAt is null ? NotStarted : StartedInTime };
        public string? Repair => JobTargets.Repair(J, Now, 0) switch { Timeliness.None => null, Timeliness.Late => FinishedLate, _ => J.DoneAt is null ? NotFinished : FinishedInTime };
        public decimal? HoursLate(DateTime? due, DateTime? met) => due is { } d && (met ?? Now) > d ? Hours((met ?? Now) - d) : null;
    }

    private static decimal Hours(TimeSpan time) => Math.Round(Math.Max(0m, (decimal)time.TotalHours), 1);
    private static DateTime? Local(DateTime? utc) => utc is { } at ? LocalClock.ToLocal(at) : null;
    private static string Span(DateOnly from, DateOnly to) => $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}";
    private static string Counted(int n, string one) => $"{n} {one}{(n == 1 ? "" : "s")}";
    private static (DateTime Start, DateTime End) Utc(DateOnly from, DateOnly to) => (LocalClock.ToUtc(from.ToDateTime(TimeOnly.MinValue)), LocalClock.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue)));
    private static decimal? Mean(IEnumerable<decimal?> values) => Average(values.Where(v => v is not null).Select(v => v!.Value));

    private static string NarrowedTo(ReportQuery q) => Only(q.Barangay, q.Zone, q.ProblemType, q.Priority, q.Crew, q.Technician, q.Asset, q.Cause, q.Material, q.Type, q.Timing, q.Age, q.Status);

    private static bool Fits(ReportQuery q, JobRow r)
    {
        static bool Is(string? wanted, string has) => string.IsNullOrEmpty(wanted) || wanted == has;
        return Is(q.Barangay, r.Barangay) && Is(q.Zone, r.Zone) && (q.ProblemType == AnyLeak ? r.J.ProblemType.IsLeak : Is(q.ProblemType, r.Problem)) && Is(q.Priority, r.J.Priority.ToString()) && Is(q.Crew, r.Crew)
            && Is(q.Technician, r.Technician) && Is(q.Asset, r.J.Asset?.Code ?? "") && Is(q.Cause, r.Cause) && Is(q.Type, r.J.Kind.ToString()) && Is(q.Age, r.Age)
            && (string.IsNullOrEmpty(q.Timing) || q.Timing == r.Response || q.Timing == r.Repair) && (q.Status == Finished || Is(q.Status, r.Status));
    }

    private async Task<List<JobRow>> JobsAsync(IQueryable<JobOrder> jobs, ReportQuery q, CancellationToken token)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return (await jobs.AsNoTracking().Include(j => j.ProblemType).Include(j => j.Zone!.Barangay).Include(j => j.Crew).Include(j => j.Asset).Include(j => j.Consumer).ToListAsync(token))
            .Select(j => new JobRow(j, now)).Where(r => Fits(q, r)).ToList();
    }

    private Task<List<JobRow>> ReportedAsync(ReportQuery q, DateOnly from, DateOnly to, CancellationToken token)
    {
        var (start, end) = Utc(from, to);
        return JobsAsync(db.JobOrders.Where(j => j.ReportedAt >= start && j.ReportedAt < end).OrderBy(j => j.ReportedAt).ThenBy(j => j.JobNumber), q, token);
    }

    private Task<List<JobRow>> FinishedAsync(ReportQuery q, DateOnly from, DateOnly to, CancellationToken token, Func<IQueryable<JobOrder>, IQueryable<JobOrder>>? with = null)
    {
        var (start, end) = Utc(from, to);
        IQueryable<JobOrder> jobs = db.JobOrders.Where(j => j.DoneAt >= start && j.DoneAt < end).OrderBy(j => j.DoneAt).ThenBy(j => j.JobNumber);
        return JobsAsync(with is null ? jobs : with(jobs), q, token);
    }

    private static IReadOnlyDictionary<int, ReportLink> JobLinks(JobRow r, int number, int? place = null, params (int, ReportLink?)[] more) =>
        Opens([(number, ToJob(r.J.Id)), .. place is { } p ? new (int, ReportLink?)[] { (p, r.J.ConsumerId is { } c ? ToConsumer(c) : r.J.AssetId is { } a ? ToAsset(a) : null) } : [], .. more]);

    // ── Registers ──────────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> JobRegisterAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var jobs = q.Status == Finished ? await FinishedAsync(q, from, to, token) : await ReportedAsync(q, from, to, token);
        if (!string.IsNullOrEmpty(q.Material))
        {
            var ids = jobs.Select(j => j.J.Id).ToList();
            var using_ = (await db.JobOrderLines.AsNoTracking().Where(l => ids.Contains(l.JobOrderId) && l.Kind == JobLineKind.Material && l.Description == q.Material).Select(l => l.JobOrderId).ToListAsync(token)).ToHashSet();
            jobs = jobs.Where(j => using_.Contains(j.J.Id)).ToList();
        }
        var rows = jobs.Select(r => (IReadOnlyList<object?>)[r.J.JobNumber, r.ReportedOn, r.J.Kind.ToString(), r.Problem, r.J.Priority.ToString(), r.Place, r.Zone, r.Crew, r.J.TechnicianName ?? "", r.Status, Local(r.J.StartedAt), Local(r.J.DoneAt),
            JobTargets.RepairHours(r.J), JobTargets.WorkHours(r.J), r.J.EstimatedCost, r.J.ActualCost, r.Response ?? "", r.Repair ?? ""]).ToList();
        return new ReportResult("job-register", "Job order register", $"{Span(from, to)} · {Counted(rows.Count, "job")}{NarrowedTo(q)}",
            ["Job no.", "Reported", "Kind", "Problem", "Priority", "Place", "Zone", "Crew", "Technician", "Status", "Started", "Finished", "Hours to finish", "Hours of work", "Estimate", "Actual cost", "Start", "Finish"], rows,
            ["Total", null, "", "", "", "", "", "", "", "", null, null, null, Sum(rows, 13), Sum(rows, 14), Sum(rows, 15), "", ""])
        { Links = jobs.Select(r => JobLinks(r, 0, 5)).ToList() };
    }

    private async Task<ReportResult> OpenJobsAsync(ReportQuery q, CancellationToken token)
    {
        var jobs = await JobsAsync(db.JobOrders.Where(j => JobTargets.Open.Contains(j.JobState)).OrderBy(j => j.ReportedAt), q, token);
        var rows = jobs.Select(r => (IReadOnlyList<object?>)[r.J.JobNumber, r.ReportedOn, r.Days, r.Problem, r.J.Priority.ToString(), r.Place, r.Zone, r.Crew, r.J.TechnicianName ?? "", r.Status,
            r.J.HoldReason is { } why ? string.Join(": ", new[] { JobOrderService.Words(why), r.J.HoldNote }.Where(x => x is not null)) : "", r.J.ScheduledOn, Local(JobTargets.RepairDue(r.J, r.Now)), r.Repair == FinishedLate || r.Response == StartedLate && r.J.StartedAt is null ? "Late" : "", r.J.EstimatedCost]).ToList();
        return new ReportResult("open-jobs", "Open jobs", $"{LocalClock.Today(clock):yyyy-MM-dd} · {Counted(rows.Count, "job")}{NarrowedTo(q)}",
            ["Job no.", "Reported", "Days open", "Problem", "Priority", "Place", "Zone", "Crew", "Technician", "Status", "On hold for", "Scheduled", "Finish by", "Late", "Estimate"], rows,
            ["Total", null, null, "", "", "", "", "", "", "", "", null, null, rows.Count(r => r[13] is "Late"), Sum(rows, 14)])
        { Links = jobs.Select(r => JobLinks(r, 0, 5)).ToList() };
    }

    private async Task<ReportResult> BacklogAsync(CancellationToken token)
    {
        var jobs = await JobsAsync(db.JobOrders.Where(j => JobTargets.Open.Contains(j.JobState)), new ReportQuery(), token);
        var groups = jobs.GroupBy(j => j.Crew).OrderBy(g => g.Key == NoCrew ? 0 : 1).ThenBy(g => g.Key).ToList();
        var rows = groups.Select(g => (IReadOnlyList<object?>)[g.Key, g.Count(), .. Ages.Select(a => (object?)g.Count(j => j.Age == a.Name)), g.Count(j => j.J.JobState == JobOrderStatus.ForApproval), g.Count(j => j.J.JobState == JobOrderStatus.OnHold),
            g.Count(j => j.J.JobState == JobOrderStatus.Done), g.Max(j => j.Days), g.Sum(j => j.J.EstimatedCost)]).ToList();
        ReportLink Open(string crew, string? age = null, JobOrderStatus? state = null) => ToReport("open-jobs", new ReportQuery(Crew: crew, Age: age, Status: state is { } s ? Words(s) : null));
        return new ReportResult("job-backlog", "Backlog by age", $"{LocalClock.Today(clock):yyyy-MM-dd} · {Counted(jobs.Count, "open job")}",
            ["Crew", "Open", .. Ages.Select(a => a.Name), "For approval", "On hold", "To check", "Oldest, days", "Estimates"], rows,
            ["Total", .. Enumerable.Range(1, 8).Select(i => Sum(rows, i)), jobs.Count == 0 ? null : jobs.Max(j => j.Days), Sum(rows, 10)])
        {
            Links = groups.Select(g => Opens([(1, Open(g.Key)), .. Ages.Select((a, i) => (2 + i, (ReportLink?)Open(g.Key, a.Name))), (6, Open(g.Key, state: JobOrderStatus.ForApproval)), (7, Open(g.Key, state: JobOrderStatus.OnHold)),
                (8, Open(g.Key, state: JobOrderStatus.Done)), (10, Open(g.Key))])).ToList(),
        };
    }

    private async Task<ReportResult> RequestRegisterAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var (start, end) = Utc(from, to);
        var found = (await db.ServiceRequests.AsNoTracking().Include(r => r.ProblemType).Include(r => r.Consumer).Include(r => r.Asset).Include(r => r.Zone!.Barangay).Include(r => r.JobOrder)
                .Where(r => r.ReportedAt >= start && r.ReportedAt < end).OrderBy(r => r.ReportedAt).ThenBy(r => r.RequestNumber).ToListAsync(token))
            .Where(r => (string.IsNullOrEmpty(q.ProblemType) || q.ProblemType == r.ProblemType.Name) && (string.IsNullOrEmpty(q.Zone) || q.Zone == (r.Zone?.Name ?? NoZone)) && (string.IsNullOrEmpty(q.Status) || q.Status == Words(r.RequestState))).ToList();
        var rows = found.Select(r => (IReadOnlyList<object?>)[r.RequestNumber, LocalClock.ToLocal(r.ReportedAt), Words(r.Source), r.ProblemType.Name, r.Priority.ToString(), r.ReporterName, r.ReporterContact ?? "",
            string.Join(", ", new[] { r.Consumer?.AccountNo, r.Asset?.Name, r.Address }.Where(x => !string.IsNullOrEmpty(x))), r.Zone?.Name ?? NoZone, r.AcknowledgedAt is { } seen ? Hours(seen - r.ReportedAt) : null, Words(r.RequestState),
            r.JobOrder?.JobNumber ?? "", r.ResolvedAt is { } done ? Hours(done - r.ReportedAt) : null, r.Resolution ?? ""]).ToList();
        return new ReportResult("request-register", "Service request register", $"{Span(from, to)} · {Counted(rows.Count, "request")} · seen after {Mean(rows.Select(r => (decimal?)r[9])) ?? 0m:0.#} hours on average{NarrowedTo(q)}",
            ["Request no.", "Reported", "How", "Problem", "Priority", "Reported by", "Contact", "Place", "Zone", "Hours until seen", "Status", "Job no.", "Hours until settled", "Outcome"], rows, null)
        { Links = found.Select(r => Opens((0, ToRequest(r.Id)), (5, r.ConsumerId is { } c ? ToConsumer(c) : null), (11, r.JobOrderId is { } j ? ToJob(j) : null))).ToList() };
    }

    // ── Time ───────────────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> DeadlinesAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var jobs = await ReportedAsync(q, from, to, token);
        static object?[] Figures(IReadOnlyCollection<JobRow> g)
        {
            int Of(string word) => g.Count(j => j.Response == word || j.Repair == word);
            var (a, b, c, d) = (Of(StartedInTime), Of(StartedLate), Of(FinishedInTime), Of(FinishedLate));
            return [g.Count, a, b, Percent(a, a + b), c, d, Percent(c, c + d), Of(NotFinished)];
        }
        var groups = jobs.GroupBy(j => (j.Problem, j.J.Priority)).OrderBy(g => g.Key.Problem).ThenByDescending(g => g.Key.Priority).ToList();
        return new ReportResult("deadlines", "Deadlines met", $"{Span(from, to)}{NarrowedTo(q)}",
            ["Problem", "Priority", "Jobs", "Started on time", "Started late", "% started on time", "Finished on time", "Finished late", "% finished on time", "Still in time"],
            groups.Select(g => (IReadOnlyList<object?>)[g.Key.Problem, g.Key.Priority.ToString(), .. Figures(g.ToList())]).ToList(), ["Total", "", .. Figures(jobs)])
        {
            Links = groups.Select(g =>
            {
                ReportLink Jobs(string? timing = null) => ToReport("job-register", q with { From = from, To = to, ProblemType = g.Key.Problem, Priority = g.Key.Priority.ToString(), Timing = timing, PeriodId = null, ConsumerId = null });
                return Opens((2, Jobs()), (3, Jobs(StartedInTime)), (4, Jobs(StartedLate)), (6, Jobs(FinishedInTime)), (7, Jobs(FinishedLate)), (9, Jobs(NotFinished)));
            }).ToList(),
        };
    }

    private async Task<ReportResult> LateJobsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var (start, end) = Utc(from, to);
        var jobs = (await JobsAsync(db.JobOrders.Where(j => (j.ReportedAt >= start && j.ReportedAt < end) || JobTargets.Open.Contains(j.JobState)).Include(j => j.Events).OrderBy(j => j.ReportedAt), q, token))
            .Where(r => r.Response == StartedLate || r.Repair == FinishedLate).ToList();
        var rows = jobs.Select(r =>
        {
            var held = string.Join("; ", r.J.Events.Where(e => e.ToState == JobOrderStatus.OnHold && e.FromState != JobOrderStatus.OnHold).OrderBy(e => e.At).Select(e => e.Note).Distinct());
            return (IReadOnlyList<object?>)[r.J.JobNumber, r.ReportedOn, r.Problem, r.J.Priority.ToString(), r.Place, r.Zone, r.Crew, r.J.TechnicianName ?? "", r.Status, r.HoursLate(r.J.ResponseDueAt, r.J.StartedAt),
                r.Repair == FinishedLate ? r.HoursLate(JobTargets.RepairDue(r.J, r.Now), r.J.DoneAt) : null, Math.Round(r.J.HoldMinutes / 60m, 1), held];
        }).ToList();
        return new ReportResult("late-jobs", "Late jobs", $"{Span(from, to)} · {Counted(rows.Count, "job")}{NarrowedTo(q)}",
            ["Job no.", "Reported", "Problem", "Priority", "Place", "Zone", "Crew", "Technician", "Status", "Hours late to start", "Hours late to finish", "Hours on hold", "Held up by"], rows, null)
        { Links = jobs.Select(r => JobLinks(r, 0, 4)).ToList() };
    }

    private async Task<ReportResult> TurnaroundAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var jobs = await FinishedAsync(q, from, to, token, j => j.Include(x => x.Requests));
        static decimal? Between(DateTime? a, DateTime? b) => a is { } x && b is { } y ? Hours(y - x) : null;
        (string Stage, Func<JobOrder, decimal?> Hours)[] stages =
        [
            ("Reported, until the office saw it", j => Between(j.ReportedAt, j.Requests.Min(r => r.AcknowledgedAt))),
            ("Reported, until a job order was made", j => j.PlanId is null ? Between(j.ReportedAt, j.RequestedAt) : null),
            ("Job order made, until someone had it", j => Between(j.RequestedAt, j.AssignedAt)),
            ("Someone had it, until work started", j => Between(j.AssignedAt, j.StartedAt)),
            ("Work itself, holds left out", JobTargets.WorkHours),
            ("On hold", j => j.HoldMinutes == 0 ? null : Math.Round(j.HoldMinutes / 60m, 1)),
            ("Finished, until it was checked", j => Between(j.DoneAt, j.VerifiedAt)),
            ("In all: reported, until finished", JobTargets.RepairHours),
        ];
        var rows = new List<IReadOnlyList<object?>>();
        var links = new List<IReadOnlyDictionary<int, ReportLink>>();
        foreach (var (stage, hours) in stages)
        {
            var times = jobs.Select(r => (r.J, Hours: hours(r.J))).Where(x => x.Hours is not null).Select(x => (x.J, Hours: x.Hours!.Value)).OrderBy(x => x.Hours).ToList();
            if (times.Count == 0) { rows.Add([stage, 0, null, null, null, ""]); links.Add(Opens()); continue; }
            var middle = (times[(times.Count - 1) / 2].Hours + times[times.Count / 2].Hours) / 2;
            rows.Add([stage, times.Count, Average(times.Select(t => t.Hours)), Math.Round(middle, 1), Math.Round(times[^1].Hours, 1), times[^1].J.JobNumber]);
            links.Add(Opens((5, ToJob(times[^1].J.Id))));
        }
        return new ReportResult("turnaround", "Turnaround time", $"{Span(from, to)} · {Counted(jobs.Count, "finished job")}{NarrowedTo(q)}", ["Stage", "Jobs", "Average hours", "Middle hours", "Longest hours", "Longest job"], rows, null) { Links = links };
    }

    // ── What and where ─────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> JobsByAsync(ReportQuery q, string key, string[] heads, Func<JobRow, string[]> of, Func<IReadOnlyList<object?>, ReportQuery> narrow, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var jobs = await ReportedAsync(q, from, to, token);
        object?[] Figures(IReadOnlyCollection<JobRow> g) => [g.Count, Percent(g.Count, jobs.Count), g.Count(j => j.IsDone), g.Count(j => j.J.Priority == MaintenancePriority.Emergency), g.Count(j => j.J.ReworkCount > 0),
            Mean(g.Select(j => JobTargets.RepairHours(j.J))), Mean(g.Where(j => j.IsDone).Select(j => (decimal?)j.J.ActualCost)), g.Sum(j => j.J.ActualCost)];
        var groups = jobs.GroupBy(j => string.Join('\n', of(j))).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => (Row: (IReadOnlyList<object?>)[.. of(g.First()), .. Figures(g.ToList())], g)).ToList();
        var n = heads.Length;
        return new ReportResult(key, MaintenanceReports.Single(r => r.Key == key).Title, $"{Span(from, to)}{NarrowedTo(q)}",
            [.. heads, "Jobs", "% of jobs", "Finished", "Emergencies", "Sent back", "Average hours to finish", "Average cost", "Cost"], groups.Select(g => g.Row).ToList(), ["Total", .. heads.Skip(1).Select(_ => ""), .. Figures(jobs)])
        {
            Links = groups.Select(g =>
            {
                ReportLink Jobs(MaintenancePriority? priority = null) => ToReport("job-register", narrow(g.Row) with { From = from, To = to, Priority = priority?.ToString() });
                return Opens((n, Jobs()), (n + 3, Jobs(MaintenancePriority.Emergency)), (n + 7, Jobs()));
            }).ToList(),
        };
    }

    private async Task<ReportResult> CausesAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var jobs = (await FinishedAsync(q, from, to, token)).Where(j => j.J.Kind == JobOrderKind.Corrective).ToList();
        var groups = jobs.GroupBy(j => (j.Cause, j.Problem, j.Barangay, j.Zone)).OrderByDescending(g => jobs.Count(j => j.Cause == g.Key.Cause)).ThenBy(g => g.Key.Cause).ThenByDescending(g => g.Count()).ThenBy(g => g.Key.Problem).ThenBy(g => g.Key.Zone).ToList();
        var rows = groups.Select(g => (IReadOnlyList<object?>)[g.Key.Cause, g.Key.Problem, g.Key.Barangay, g.Key.Zone, g.Count(), Percent(g.Count(), jobs.Count), g.Sum(j => j.J.WaterLost ?? 0m), g.Sum(j => j.J.ActualCost)]).ToList();
        return new ReportResult("causes", "Causes found", $"{Span(from, to)} · {Counted(jobs.Count, "repair")}{NarrowedTo(q)}", ["Cause", "Problem", "Barangay", "Zone", "Repairs", "% of repairs", "Water lost (m³)", "Cost"], rows,
            ["Total", "", "", "", Sum(rows, 4), null, Sum(rows, 6), Sum(rows, 7)])
        {
            Links = groups.Select(g =>
            {
                var of = ToReport("job-register", new ReportQuery(From: from, To: to, Cause: g.Key.Cause, ProblemType: g.Key.Problem, Barangay: g.Key.Barangay, Zone: g.Key.Zone, Type: nameof(JobOrderKind.Corrective), Status: Finished));
                return Opens((4, of), (7, of));
            }).ToList(),
        };
    }

    private async Task<ReportResult> LeaksAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var jobs = (await ReportedAsync(q, from, to, token)).Where(j => j.J.ProblemType.IsLeak && j.J.JobState is not (JobOrderStatus.Cancelled or JobOrderStatus.Rejected)).ToList();
        var each = (await MaintenanceRules.ReadAsync(db, token)).WaterCost;
        object?[] Figures(IReadOnlyCollection<JobRow> g) => [g.Count, g.Count(j => j.IsDone), Mean(g.Select(j => JobTargets.RepairHours(j.J))), g.Sum(j => j.J.WaterLost ?? 0m), g.Count(j => j.IsDone && j.J.WaterLost is null), g.Sum(j => JobTargets.WaterCost(j.J, each) ?? 0m), g.Sum(j => j.J.ActualCost)];
        var groups = jobs.GroupBy(j => (Month: new DateOnly(j.ReportedOn.Year, j.ReportedOn.Month, 1), j.Barangay, j.Zone)).OrderBy(g => g.Key.Month).ThenBy(g => g.Key.Barangay).ThenBy(g => g.Key.Zone).ToList();
        return new ReportResult("leaks", "Leaks and water lost", $"{Span(from, to)}{NarrowedTo(q)}", ["Month", "Barangay", "Zone", "Leaks", "Repaired", "Average hours to finish", "Water lost (m³)", "No estimate given", "Cost of water lost", "Cost of repairs"],
            groups.Select(g => (IReadOnlyList<object?>)[g.Key.Month.ToString("yyyy-MM"), g.Key.Barangay, g.Key.Zone, .. Figures(g.ToList())]).ToList(), ["Total", "", "", .. Figures(jobs)])
        {
            Links = groups.Select(g =>
            {
                var last = g.Key.Month.AddMonths(1).AddDays(-1);
                return Opens((3, ToReport("job-register", new ReportQuery(From: g.Key.Month < from ? from : g.Key.Month, To: last > to ? to : last, Barangay: g.Key.Barangay, Zone: g.Key.Zone, ProblemType: AnyLeak))));
            }).ToList(),
        };
    }

    private async Task<ReportResult> RepeatsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var rules = await MaintenanceRules.ReadAsync(db, token);
        var jobs = (await ReportedAsync(q, from, to, token)).Where(j => j.J.Kind == JobOrderKind.Corrective && j.J.JobState is not (JobOrderStatus.Cancelled or JobOrderStatus.Rejected)).ToList();
        var (start, end) = Utc(from.AddDays(-rules.RepeatDays), to);
        var earlier = (await db.JobOrders.AsNoTracking().Where(j => j.Kind == JobOrderKind.Corrective && j.DoneAt >= start && j.DoneAt < end).ToListAsync(token)).ToLookup(j => j.ProblemTypeId);
        bool Same(JobOrder a, JobOrder b) => (a.ConsumerId is not null && a.ConsumerId == b.ConsumerId) || (a.AssetId is not null && a.AssetId == b.AssetId)
            || (a is { Latitude: { } y1, Longitude: { } x1 } && b is { Latitude: { } y2, Longitude: { } x2 } && Place.Meters(y1, x1, y2, x2) <= rules.NearbyMeters);
        var found = jobs.Select(r => (Job: r, Before: earlier[r.J.ProblemTypeId].Where(e => e.Id != r.J.Id && e.DoneAt <= r.J.ReportedAt && (r.J.ReportedAt - e.DoneAt!.Value).TotalDays <= rules.RepeatDays && Same(r.J, e)).MaxBy(e => e.DoneAt))).Where(x => x.Before is not null).ToList();
        var rows = found.Select(x => (IReadOnlyList<object?>)[x.Job.J.JobNumber, x.Job.ReportedOn, x.Job.Problem, x.Job.Place, x.Job.Zone, x.Before!.JobNumber, LocalClock.DateOf(x.Before.DoneAt!.Value), (int)(x.Job.J.ReportedAt - x.Before.DoneAt!.Value).TotalDays, x.Before.Cause ?? "", x.Job.J.Cause ?? "", x.Before.DoneBy ?? "", x.Job.J.ActualCost]).ToList();
        return new ReportResult("repeat-repairs", "Repeat repairs", $"{Span(from, to)} · {Counted(rows.Count, "repeat")} of {Counted(jobs.Count, "repair")} · within {rules.RepeatDays} days{NarrowedTo(q)}",
            ["Job no.", "Reported", "Problem", "Place", "Zone", "Earlier job", "Fixed on", "Days between", "Cause then", "Cause now", "Fixed by", "Cost of the repeat"], rows, ["Total", null, "", "", "", "", null, null, "", "", "", Sum(rows, 11)])
        { Links = found.Select(x => JobLinks(x.Job, 0, 3, (5, ToJob(x.Before!.Id)))).ToList() };
    }

    // ── Cost ───────────────────────────────────────────────────────────────────────────────────────

    private static decimal CostOf(JobOrder j, JobLineKind kind) => j.Lines.Where(l => l.Kind == kind).Sum(l => JobOrderService.LineCost(l.UnitCost, l.Used));

    private async Task<ReportResult> JobCostsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var jobs = await FinishedAsync(q, from, to, token, j => j.Include(x => x.Lines));
        var rows = jobs.Select(r => (IReadOnlyList<object?>)[r.J.JobNumber, r.DoneOn, r.Problem, r.Place, r.Crew, CostOf(r.J, JobLineKind.Material), CostOf(r.J, JobLineKind.Labor), CostOf(r.J, JobLineKind.Other), r.J.ActualCost, r.J.EstimatedCost,
            r.J.ActualCost - r.J.EstimatedCost, Percent(r.J.ActualCost, r.J.EstimatedCost)]).ToList();
        return new ReportResult("job-costs", "Job costs", $"{Span(from, to)} · {Counted(rows.Count, "job")}{NarrowedTo(q)}",
            ["Job no.", "Finished", "Problem", "Place", "Crew", "Materials", "Labor", "Other", "Actual cost", "Estimate", "Over or under", "% of estimate"], rows,
            ["Total", null, "", "", "", .. Enumerable.Range(5, 6).Select(i => Sum(rows, i)), Percent(jobs.Sum(j => j.J.ActualCost), jobs.Sum(j => j.J.EstimatedCost))])
        { Links = jobs.Select(r => JobLinks(r, 0, 3)).ToList() };
    }

    private async Task<ReportResult> MaterialsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var lines = (await FinishedAsync(q, from, to, token, j => j.Include(x => x.Lines).ThenInclude(l => l.Material))).SelectMany(r => r.J.Lines).Where(l => l.Kind == JobLineKind.Material).ToList();
        var groups = lines.GroupBy(l => (l.Description, l.Unit)).Select(g => (g.Key, Cost: g.Sum(l => JobOrderService.LineCost(l.UnitCost, l.Used)), Lines: g.ToList())).OrderByDescending(g => g.Cost).ThenBy(g => g.Key.Description).ToList();
        var rows = groups.Select(g =>
        {
            var used = g.Lines.Sum(l => l.Used);
            return (IReadOnlyList<object?>)[g.Lines.Select(l => l.Material?.Code).FirstOrDefault(c => c is not null) ?? "", g.Key.Description, g.Key.Unit, g.Lines.Select(l => l.JobOrderId).Distinct().Count(), g.Lines.Sum(l => l.Planned), used, used == 0 ? null : Math.Round(g.Cost / used, 2), g.Cost];
        }).ToList();
        return new ReportResult("materials-used", "Materials used", $"{Span(from, to)} · {Counted(rows.Count, "material")}{NarrowedTo(q)}", ["Code", "Material", "Unit", "Jobs", "Planned", "Used", "Average cost each", "Cost"], rows,
            ["Total", "", "", lines.Select(l => l.JobOrderId).Distinct().Count(), null, null, null, Sum(rows, 7)])
        { Links = groups.Select(g => Opens((3, ToReport("job-register", new ReportQuery(From: from, To: to, Material: g.Key.Description, Status: Finished))))).ToList() };
    }

    private async Task<ReportResult> RepairChargesAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var charges = await db.JobOrderCharges.AsNoTracking().Include(c => c.Consumer).Include(c => c.JobOrder).Where(c => c.ChargedOn >= from && c.ChargedOn <= to).OrderBy(c => c.ChargedOn).ThenBy(c => c.JobOrder.JobNumber).ToListAsync(token);
        var consumers = charges.Where(c => c.LedgerEntryId is not null).Select(c => c.ConsumerId).Distinct().ToList();
        var open = (await db.LedgerEntries.AsNoTracking().Where(l => consumers.Contains(l.ConsumerId))
                .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token))
            .GroupBy(l => l.ConsumerId).SelectMany(g => Receivables.Compute(g.Key, g.Select(l => l.Row).ToList()).OpenItems).ToDictionary(i => i.LedgerEntryId, i => i.Open);
        var billed = await ConsumerChargeBook.BilledAsync(db, charges.Where(c => c.ConsumerChargeId is not null).Select(c => c.ConsumerChargeId!.Value).ToList(), token);
        var rows = charges.Select(c =>
        {
            var gone = c.CancelledAt is not null;
            decimal? unpaid = c.LedgerEntryId is { } entry && !gone ? open.GetValueOrDefault(entry) : null;
            decimal? carried = c.ConsumerChargeId is { } id && c.Bills is > 0 ? Math.Round(c.Amount / c.Bills.Value, 2) * billed.GetValueOrDefault(id) : null;
            return (IReadOnlyList<object?>)[c.ChargedOn, c.JobOrder.JobNumber, c.Consumer.AccountNo, c.Consumer.Name, c.Description, gone ? "Taken back" : c.Bills is { } n ? $"{n} installments" : unpaid == 0 ? "Paid" : "At once", gone ? 0m : c.Amount,
                unpaid is { } u ? c.Amount - u : null, unpaid, gone ? null : carried, c.ChargedBy, c.CancelReason ?? ""];
        }).ToList();
        return new ReportResult("repair-charges", "Charged to consumers", $"{Span(from, to)} · {Counted(rows.Count, "charge")}",
            ["Date", "Job no.", "Account no.", "Consumer", "For", "How", "Charged", "Paid", "Unpaid", "Already on bills", "Charged by", "Why taken back"], rows, ["Total", "", "", "", "", "", Sum(rows, 6), Sum(rows, 7), Sum(rows, 8), Sum(rows, 9), "", ""])
        { Links = charges.Select(c => Opens((1, ToJob(c.JobOrderId)), (2, ToConsumer(c.ConsumerId)), (3, ToConsumer(c.ConsumerId)))).ToList() };
    }

    // ── People ─────────────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> CrewPerformanceAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var jobs = await FinishedAsync(q, from, to, token, j => j.Include(x => x.Lines));
        object?[] Figures(IReadOnlyCollection<JobRow> g)
        {
            var (good, late) = (g.Count(j => j.Repair == FinishedInTime), g.Count(j => j.Repair == FinishedLate));
            return [g.Count, g.Count(j => j.J.Kind == JobOrderKind.Preventive), Math.Round(g.Sum(j => JobTargets.WorkHours(j.J) ?? 0m), 1), Mean(g.Select(j => JobTargets.WorkHours(j.J))), g.Sum(j => j.J.Lines.Where(l => l.Kind == JobLineKind.Labor).Sum(l => l.Used)),
                good, late, Percent(good, good + late), g.Count(j => j.J.ReworkCount > 0), Percent(g.Count(j => j.J.ReworkCount > 0), g.Count), g.Sum(j => j.J.ActualCost)];
        }
        var groups = jobs.GroupBy(j => (j.Crew, j.Technician)).OrderBy(g => g.Key.Crew).ThenBy(g => g.Key.Technician).ToList();
        return new ReportResult("crew-performance", "Crew and technician performance", $"{Span(from, to)}{NarrowedTo(q)}",
            ["Crew", "Technician", "Jobs finished", "Scheduled care", "Hours of work", "Average hours", "Labor hours recorded", "On time", "Late", "% on time", "Sent back", "% sent back", "Cost"],
            groups.Select(g => (IReadOnlyList<object?>)[g.Key.Crew, g.Key.Technician, .. Figures(g.ToList())]).ToList(), ["Total", "", .. Figures(jobs)])
        {
            Links = groups.Select(g =>
            {
                ReportLink Jobs(string? timing = null, JobOrderKind? kind = null) => ToReport("job-register", new ReportQuery(From: from, To: to, Crew: g.Key.Crew, Technician: g.Key.Technician, Timing: timing, Type: kind?.ToString(), Status: Finished));
                return Opens((2, Jobs()), (3, Jobs(kind: JobOrderKind.Preventive)), (4, Jobs()), (7, Jobs(FinishedInTime)), (8, Jobs(FinishedLate)), (12, Jobs()));
            }).ToList(),
        };
    }

    private async Task<ReportResult> ReworkAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var (start, end) = Utc(from, to);
        var back = db.JobOrderEvents.Where(e => e.FromState == JobOrderStatus.Done && e.ToState == JobOrderStatus.InProgress && e.At >= start && e.At < end);
        var events = await back.AsNoTracking().OrderBy(e => e.At).ToListAsync(token);
        var jobs = (await JobsAsync(db.JobOrders.Where(j => back.Any(e => e.JobOrderId == j.Id)), q, token)).ToDictionary(j => j.J.Id);
        var found = events.Where(e => jobs.ContainsKey(e.JobOrderId)).Select(e => (Event: e, Job: jobs[e.JobOrderId])).ToList();
        var rows = found.Select(x => (IReadOnlyList<object?>)[DateOnly.FromDateTime(LocalClock.ToLocal(x.Event.At)), x.Job.J.JobNumber, x.Job.Problem, x.Job.Place, x.Job.Crew, x.Job.J.TechnicianName ?? "", x.Event.Note ?? "", x.Event.By, x.Job.J.ReworkCount, x.Job.Status]).ToList();
        return new ReportResult("rework", "Work sent back", $"{Span(from, to)} · {rows.Count} time{(rows.Count == 1 ? "" : "s")}{NarrowedTo(q)}",
            ["Date", "Job no.", "Problem", "Place", "Crew", "Technician", "What was still wrong", "Checked by", "Times sent back", "Status now"], rows, null)
        { Links = found.Select(x => JobLinks(x.Job, 1, 3)).ToList() };
    }

    private async Task<ReportResult> UnapprovedAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var jobs = (await ReportedAsync(q, from, to, token)).Where(j => j.J.ApprovalSkipped).ToList();
        var rows = jobs.Select(r => (IReadOnlyList<object?>)[r.J.JobNumber, r.ReportedOn, r.Problem, r.Place, r.J.RequestedBy, r.J.StartedBy ?? "", Local(r.J.StartedAt), r.Status, r.J.EstimatedCost, r.J.ActualCost]).ToList();
        return new ReportResult("unapproved-emergencies", "Emergencies started without approval", $"{Span(from, to)} · {Counted(rows.Count, "job")}{NarrowedTo(q)}",
            ["Job no.", "Reported", "Problem", "Place", "Made by", "Started by", "Started", "Status", "Estimate", "Actual cost"], rows, ["Total", null, "", "", "", "", null, "", Sum(rows, 8), Sum(rows, 9)])
        { Links = jobs.Select(r => JobLinks(r, 0, 3)).ToList() };
    }

    // ── Assets, schedules, interruptions ───────────────────────────────────────────────────────────

    private async Task<ReportResult> AssetHistoryAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var groups = (await FinishedAsync(q, from, to, token)).Where(j => j.J.Asset is not null).GroupBy(j => j.J.AssetId).Select(g => (A: g.First().J.Asset!, Jobs: g.ToList())).OrderByDescending(g => g.Jobs.Count(j => j.J.Kind == JobOrderKind.Corrective)).ThenBy(g => g.A.Code).ToList();
        var rows = groups.Select(g =>
        {
            var failed = g.Jobs.Where(j => j.J.Kind == JobOrderKind.Corrective).OrderBy(j => j.J.ReportedAt).ToList();
            decimal? between = failed.Count < 2 ? null : Math.Round((decimal)(failed[^1].J.ReportedAt - failed[0].J.ReportedAt).TotalDays / (failed.Count - 1), 1);
            return (IReadOnlyList<object?>)[g.A.Code, g.A.Name, Words(g.A.Kind), Words(g.A.Condition), g.Jobs.Count, failed.Count, g.Jobs.Count(j => j.J.Kind == JobOrderKind.Preventive), Math.Round(failed.Sum(j => JobTargets.RepairHours(j.J) ?? 0m), 1), between,
                failed.Count == 0 ? null : failed[^1].ReportedOn, g.Jobs.Sum(j => j.J.ActualCost), g.A.Cost];
        }).ToList();
        return new ReportResult("asset-history", "Asset repair history", $"{Span(from, to)} · {Counted(rows.Count, "asset")}{NarrowedTo(q)}",
            ["Code", "Asset", "Kind", "Condition", "Jobs", "Failures", "Scheduled care", "Hours from report to repair", "Days between failures", "Last failure", "Cost of the work", "Price when bought"], rows,
            ["Total", "", "", "", Sum(rows, 4), Sum(rows, 5), Sum(rows, 6), Sum(rows, 7), null, null, Sum(rows, 10), null])
        {
            Links = groups.Select(g =>
            {
                ReportLink Jobs(JobOrderKind? kind = null) => ToReport("job-register", new ReportQuery(From: from, To: to, Asset: g.A.Code, Type: kind?.ToString(), Status: Finished));
                return Opens((0, ToAsset(g.A.Id)), (1, ToAsset(g.A.Id)), (4, Jobs()), (5, Jobs(JobOrderKind.Corrective)), (6, Jobs(JobOrderKind.Preventive)), (10, Jobs()));
            }).ToList(),
        };
    }

    private async Task<ReportResult> PreventiveAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var today = LocalClock.Today(clock);
        var plans = await db.MaintenancePlans.AsNoTracking().Include(p => p.Asset).Include(p => p.Zone).ToDictionaryAsync(p => p.Id, token);
        var jobs = await JobsAsync(db.JobOrders.Where(j => j.PlanId != null && j.PlanDueOn >= from && j.PlanDueOn <= to), q, token);
        string Of(MaintenancePlan p) => p.Asset?.Name ?? p.Zone?.Name ?? "";
        var lines = jobs.Where(j => plans.ContainsKey(j.J.PlanId!.Value)).Select(r =>
        {
            var (plan, due) = (plans[r.J.PlanId!.Value], r.J.PlanDueOn!.Value);
            var result = r.DoneOn is { } done ? done <= due ? "Done on time" : "Done late" : !JobTargets.IsOpen(r.J.JobState) ? "Not done" : due < today ? "Late" : "Not due yet";
            return (Due: due, Name: plan.Name, Row: (IReadOnlyList<object?>)[plan.Name, Of(plan), due, r.J.JobNumber, r.Status, r.DoneOn, (r.DoneOn ?? today) > due && result != "Not done" ? (r.DoneOn ?? today).DayNumber - due.DayNumber : null, result, r.J.PlanSkipped, r.J.ActualCost], Links: JobLinks(r, 3, null, (1, plan.AssetId is { } a ? ToAsset(a) : null)));
        }).Concat(plans.Values.Where(p => p.IsActive && p.NextDueOn >= from && p.NextDueOn <= to && Of(p) is { } place && (string.IsNullOrEmpty(q.Zone) || p.Zone?.Name == q.Zone)).Select(p =>
            (Due: p.NextDueOn, Name: p.Name, Row: (IReadOnlyList<object?>)[p.Name, Of(p), p.NextDueOn, "", "No job yet", null, p.NextDueOn < today ? today.DayNumber - p.NextDueOn.DayNumber : null, p.NextDueOn < today ? "Late" : "Not due yet", 0, 0m], Links: Opens((1, p.AssetId is { } a ? ToAsset(a) : null)))))
            .OrderBy(x => x.Due).ThenBy(x => x.Name).ToList();
        int Count(string result) => lines.Count(l => (string)l.Row[7]! == result);
        var (good, was) = (Count("Done on time"), Count("Done on time") + Count("Done late") + Count("Late") + Count("Not done"));
        var rows = lines.Select(l => l.Row).ToList();
        return new ReportResult("preventive", "Preventive maintenance", $"{Span(from, to)} · {good} of {was} due done on time{(Percent(good, was) is { } p ? $" ({p:0.#}%)" : "")}{NarrowedTo(q)}",
            ["Schedule", "Asset or zone", "Due", "Job no.", "Status", "Done on", "Days late", "Result", "Dates passed over", "Cost"], rows, ["Total", "", null, "", "", null, null, "", Sum(rows, 8), Sum(rows, 9)])
        { Links = lines.Select(l => l.Links).ToList() };
    }

    private async Task<ReportResult> InterruptionsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var ((start, end), now) = (Utc(from, to), clock.GetUtcNow().UtcDateTime);
        var found = (await db.WaterInterruptions.AsNoTracking().Include(i => i.JobOrder).Include(i => i.Zones).ThenInclude(z => z.Zone).Where(i => i.StartsAt >= start && i.StartsAt < end).OrderBy(i => i.StartsAt).ToListAsync(token))
            .Where(i => string.IsNullOrEmpty(q.Zone) || i.Zones.Any(z => z.Zone.Name == q.Zone)).ToList();
        var rows = found.Select(i =>
        {
            var hours = InterruptionService.HoursOf(i, now);
            return (IReadOnlyList<object?>)[i.InterruptionNumber, i.Kind.ToString(), InterruptionService.StateOf(i, now).ToString(), i.Reason, string.Join(", ", i.Zones.Select(z => z.Zone.Name).Order()), LocalClock.ToLocal(i.StartsAt), LocalClock.ToLocal(i.ExpectedEndAt), Local(i.RestoredAt), hours,
                hours is not null && (i.RestoredAt ?? now) > i.ExpectedEndAt ? Hours((i.RestoredAt ?? now) - i.ExpectedEndAt) : null, i.ConsumersAffected, hours is { } h ? Math.Round(h * i.ConsumersAffected, 1) : null, i.JobOrder?.JobNumber ?? ""];
        }).ToList();
        return new ReportResult("interruptions", "Water interruptions", $"{Span(from, to)} · {Counted(rows.Count, "interruption")}, {found.Count(i => i.Kind == InterruptionKind.Emergency)} emergency{Only(q.Zone)}",
            ["No.", "Kind", "Status", "Reason", "Zones", "Water off", "Expected back", "Back", "Hours", "Hours over", "Consumers", "Consumer-hours", "Job no."], rows, ["Total", "", "", "", "", null, null, null, Sum(rows, 8), Sum(rows, 9), null, Sum(rows, 11), ""])
        { Links = found.Select(i => Opens((12, i.JobOrderId is { } j ? ToJob(j) : null))).ToList() };
    }
}
