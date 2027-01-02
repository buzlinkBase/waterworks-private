using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.ConsumerCharges;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

public interface IJobOrderService
{
    Task<PagedResult<JobOrderDto>> SearchAsync(JobOrderQuery query, CancellationToken token);
    Task<MaintenanceCounts> CountAsync(CancellationToken token);
    Task<JobOrderDetail> GetAsync(Guid id, CancellationToken token);

    Task<JobOrderDetail> CreateAsync(JobOrderRequest request, CancellationToken token);

    /// <summary>Changes what the job is, where and how urgent, until work starts. Its reports, crew and lines have their own actions.</summary>
    Task<JobOrderDetail> UpdateAsync(Guid id, JobOrderRequest request, CancellationToken token);

    /// <summary>The plan before work starts, what was used after.</summary>
    Task<JobOrderDetail> SaveLinesAsync(Guid id, JobLinesRequest request, CancellationToken token);
    Task<JobOrderDetail> ApproveAsync(Guid id, CancellationToken token, string? note = null);
    Task<JobOrderDetail> RejectAsync(Guid id, DecisionRequest request, CancellationToken token);
    Task<JobOrderDetail> CancelAsync(Guid id, DecisionRequest request, CancellationToken token);

    Task<JobOrderDetail> AssignAsync(Guid id, AssignRequest request, CancellationToken token);
    Task<JobOrderDetail> StartAsync(Guid id, StepRequest request, CancellationToken token);
    Task<JobOrderDetail> HoldAsync(Guid id, HoldRequest request, CancellationToken token);
    Task<JobOrderDetail> ResumeAsync(Guid id, StepRequest request, CancellationToken token);
    Task<JobOrderDetail> NoteAsync(Guid id, StepRequest request, CancellationToken token);
    Task<JobOrderDetail> SetTaskAsync(Guid id, Guid taskId, bool done, CancellationToken token);
    Task<JobOrderDetail> FinishAsync(Guid id, FinishRequest request, CancellationToken token);

    /// <summary>The check of the finished work. Passing closes the job, failing sends it back to the crew.</summary>
    Task<JobOrderDetail> VerifyAsync(Guid id, VerifyRequest request, CancellationToken token);
    Task<JobOrderDetail> ChargeAsync(Guid id, ChargeRequest request, CancellationToken token);
    Task<JobOrderDetail> CancelChargeAsync(Guid id, DecisionRequest request, CancellationToken token);
}

/// <summary>
/// A job order from the day it is made to the day it is checked, closed and, when the consumer caused it, charged. Every step
/// leaves a line in its timeline. Planning is in this file, the crew's steps in Work, the end of it in Closing.
/// </summary>
public sealed partial class JobOrderService(
    IUnitOfWorkService uow, INumberSeriesService numbers, IReceivablesService receivables, ICurrentUser user, TimeProvider clock, IApprovalEngine approvals, IMemberDirectory directory, IEmployeeDirectory employees) : IJobOrderService
{
    private readonly WaterWorksContext db = uow.Context;
    private const int MaxPageSize = 200, MaxLines = 100;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private string Me => user.Name ?? "Unknown";

    // ── Making and planning ────────────────────────────────────────────────────────────────────────

    public async Task<JobOrderDetail> CreateAsync(JobOrderRequest r, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to make a job order.");
        var requests = await RequestsAsync(r.RequestIds ?? [], token);
        var type = await TypeAsync(r.ProblemTypeId, null, token);
        var reported = requests.Count > 0 ? requests.Min(x => x.ReportedAt) : Past(r.ReportedAt, "The problem");
        if (r.ParentJobId is { } parent && !await db.JobOrders.AnyAsync(j => j.Id == parent, token)) throw new NotFoundException("The job this one follows up");

        var job = new JobOrder
        {
            Id = Guid.CreateVersion7(), JobNumber = await numbers.NextAsync(NumberSeriesCodes.JobOrder, token), ReportedAt = reported, ParentJobId = r.ParentJobId,
            RequestedByUserId = userId, RequestedBy = Me, RequestedAt = Now, IsChargeable = r.IsChargeable,
        };
        await DescribeAsync(job, type, r, token);
        db.JobOrders.Add(job);
        AddTasks(job, r.Checklist is null ? type.Checklist : MaintenanceRules.Checklist(r.Checklist));
        await PlanLinesAsync(job, r.Lines ?? [], token);
        await GiveAsync(job, r.CrewId, r.TechnicianEmployeeId, r.TechnicianUserId, token);
        job.ScheduledOn = r.ScheduledOn;
        job.JobState = Waiting(job);
        Log(job, "Made", null, requests.Count > 0 ? $"For {string.Join(", ", requests.Select(x => x.RequestNumber))}" : null);
        foreach (var x in requests) Link(x, job);
        await SettleApprovalAsync(job, token);
        await TellAssignedAsync(job, new HashSet<Guid>(), token);
        await SaveAsync(token);
        return await GetAsync(job.Id, token);
    }

    public async Task<JobOrderDetail> UpdateAsync(Guid id, JobOrderRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        EnsurePlanning(job);
        await DescribeAsync(job, await TypeAsync(r.ProblemTypeId, job.ProblemTypeId, token), r, token);
        job.IsChargeable = r.IsChargeable;
        if (r.Checklist is not null)
        {
            db.JobOrderTasks.RemoveRange(job.Tasks.ToList()); job.Tasks.Clear();
            AddTasks(job, MaintenanceRules.Checklist(r.Checklist));
        }
        Log(job, "Changed", job.JobState);
        await SettleApprovalAsync(job, token);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    private static void EnsurePlanning(JobOrder job)
    {
        if (!JobTargets.Planning.Contains(job.JobState)) throw new RuleException("Work on this job already started or it is finished, so this can't change any more.");
    }

    private async Task<ProblemType> TypeAsync(Guid id, Guid? current, CancellationToken token)
    {
        var type = await db.ProblemTypes.Include(t => t.Targets).FirstOrDefaultAsync(t => t.Id == id, token) ?? throw new RuleException("Choose the problem type.");
        return type.IsActive || id == current ? type : throw new RuleException("This problem type is inactive.");
    }

    private async Task DescribeAsync(JobOrder job, ProblemType type, JobOrderRequest r, CancellationToken token)
    {
        if (!Enum.IsDefined(r.Kind)) throw new RuleException("Choose what kind of job it is.");
        var priority = r.Priority ?? type.DefaultPriority;
        if (!Enum.IsDefined(priority)) throw new RuleException("Choose the priority.");
        var place = await Place.ResolveAsync(db, r.ConsumerId, r.AssetId, r.ZoneId, r.Address, r.Latitude, r.Longitude, token);
        if (r.IsChargeable && place.ConsumerId is null) throw new RuleException("Choose the consumer who pays for it.");
        (job.Description, job.Kind, job.Priority, job.ProblemTypeId, job.ProblemType) = (Text.Required(r.Description, "What is wrong", 1000), r.Kind, priority, type.Id, type);
        (job.ConsumerId, job.AssetId, job.ZoneId, job.Address, job.Latitude, job.Longitude) = (place.ConsumerId, place.AssetId, place.ZoneId, place.Address, place.Latitude, place.Longitude);
        job.ContactName = Text.Optional(r.ContactName, "The contact", 200) ?? place.ContactName;
        job.ContactNo = Text.Optional(r.ContactNo, "The contact number", 100) ?? place.ContactNo;
        if (job.PlanId is not null) return; // its target is the day the schedule gives
        var target = type.Targets.FirstOrDefault(t => t.Priority == priority);
        job.ResponseDueAt = target is null ? null : job.ReportedAt.AddHours(target.ResponseHours);
        job.RepairDueAt = target is null ? null : job.ReportedAt.AddHours(target.RepairHours);
    }

    private void AddTasks(JobOrder job, string? checklist)
    {
        var order = 0;
        foreach (var line in MaintenanceRules.Lines(checklist))
            db.JobOrderTasks.Add(new JobOrderTask { Id = Guid.CreateVersion7(), JobOrderId = job.Id, JobOrder = job, Description = line, SortOrder = ++order });
    }

    // ── Cost lines ─────────────────────────────────────────────────────────────────────────────────

    public async Task<JobOrderDetail> SaveLinesAsync(Guid id, JobLinesRequest request, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        var lines = request.Lines ?? [];
        if (JobTargets.Planning.Contains(job.JobState))
        {
            if (!user.Can("waterworks:Job Order:Create")) throw new RuleException("You can't change the plan of a job order.");
            await PlanLinesAsync(job, lines, token);
            // Whoever set the cost is who asks for it, so they can't be the one to approve it.
            (job.RequestedByUserId, job.RequestedBy) = (user.UserId ?? job.RequestedByUserId, Me);
            Log(job, "Estimate changed", job.JobState, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{job.EstimatedCost:N2}"));
            await SettleApprovalAsync(job, token);
        }
        else if (JobTargets.Working.Contains(job.JobState) || job.JobState == JobOrderStatus.Done)
        {
            if (!user.Can(MaintenanceListService.Execute)) throw new RuleException("You can't record what a job used.");
            await RecordLinesAsync(job, lines, token);
        }
        else throw new RuleException("This job is finished, so its costs can't change.");
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    private async Task PlanLinesAsync(JobOrder job, IReadOnlyList<JobLineRequest> lines, CancellationToken token)
    {
        if (lines.Count > MaxLines) throw new RuleException($"A job can have at most {MaxLines} cost lines.");
        var kept = job.Lines.ToDictionary(l => l.Id);
        var fresh = new List<JobOrderLine>();
        foreach (var r in lines)
        {
            if (r.Planned <= 0) throw new RuleException("Each planned line needs a quantity above 0.");
            var line = await LineAsync(job, r, r.Id is { } known ? kept.GetValueOrDefault(known) : null, token);
            (line.Planned, line.Used, line.SortOrder) = (r.Planned, 0m, fresh.Count + 1);
            fresh.Add(line);
        }
        db.JobOrderLines.RemoveRange(job.Lines.ToList()); job.Lines.Clear();
        db.JobOrderLines.AddRange(fresh);
        job.EstimatedCost = Cost(fresh, l => l.Planned);
        job.ActualCost = 0m;
    }

    /// <summary>What was used. The planned lines keep their plan and price, so estimate and actual stay comparable; another price is another line.</summary>
    private async Task RecordLinesAsync(JobOrder job, IReadOnlyList<JobLineRequest> lines, CancellationToken token)
    {
        if (lines.Count > MaxLines) throw new RuleException($"A job can have at most {MaxLines} cost lines.");
        var kept = new List<JobOrderLine>();
        var order = job.Lines.Count == 0 ? 0 : job.Lines.Max(l => l.SortOrder);
        foreach (var r in lines)
        {
            if (r.Used < 0 || decimal.Round(r.Used, 3) != r.Used) throw new RuleException("A used quantity must be 0 or more, with at most three decimals.");
            if (r.Id is { } lineId && job.Lines.FirstOrDefault(l => l.Id == lineId) is { } have) { have.Used = r.Used; kept.Add(have); continue; }
            if (r.Used == 0) continue;
            var line = await LineAsync(job, r, null, token);
            (line.Planned, line.Used, line.SortOrder) = (0m, r.Used, ++order);
            db.JobOrderLines.Add(line);
            kept.Add(line);
        }
        foreach (var gone in job.Lines.Where(l => !kept.Contains(l)).ToList())
        {
            gone.Used = 0m; // a planned line stays, to show it was not needed
            if (gone.Planned == 0) { db.JobOrderLines.Remove(gone); job.Lines.Remove(gone); }
            else kept.Add(gone);
        }
        job.ActualCost = Cost(kept, l => l.Used);
    }

    /// <summary>A checked line, not added yet. One that had been there keeps the price it was given then, unless another is given.</summary>
    private async Task<JobOrderLine> LineAsync(JobOrder job, JobLineRequest r, JobOrderLine? before, CancellationToken token)
    {
        if (!Enum.IsDefined(r.Kind)) throw new RuleException("Choose whether a line is material, labor or another cost.");
        if (decimal.Round(r.Planned, 3) != r.Planned || r.Planned > 1_000_000m || r.Used > 1_000_000m) throw new RuleException("A quantity can be at most 1,000,000, with at most three decimals.");
        var material = r is { Kind: JobLineKind.Material, MaterialId: { } m } ? await db.Materials.AsNoTracking().Include(x => x.Unit).FirstOrDefaultAsync(x => x.Id == m, token) ?? throw new RuleException("Choose the material from the list.") : null;
        var description = material is not null && Text.Clean(r.Description) is null ? material.Name : Text.Required(r.Description, r.Kind == JobLineKind.Labor ? "Who worked" : "What the line is for", 200);
        var cost = r.UnitCost ?? before?.UnitCost ?? material?.UnitCost ?? throw new RuleException($"{description}: enter the cost.");
        if (cost < 0 || decimal.Round(cost, 2) != cost || cost > 100_000_000m) throw new RuleException($"{description}: the cost must be 0 or more, with at most two decimals.");
        return new JobOrderLine
        {
            Id = Guid.CreateVersion7(), JobOrderId = job.Id, Kind = r.Kind, MaterialId = material?.Id, WorkerUserId = r.Kind == JobLineKind.Labor ? r.WorkerUserId : null, Description = description, UnitCost = cost,
            Unit = r.Kind == JobLineKind.Labor ? "hour" : Text.Optional(r.Unit, "The unit", 20) ?? material?.Unit.Code ?? "",
        };
    }

    /// <summary>Each line is rounded, so the total is what the lines on screen and on paper add up to.</summary>
    private static decimal Cost(IEnumerable<JobOrderLine> lines, Func<JobOrderLine, decimal> quantity) => lines.Sum(l => LineCost(l.UnitCost, quantity(l)));
    internal static decimal LineCost(decimal unitCost, decimal quantity) => Math.Round(unitCost * quantity, 2, MidpointRounding.AwayFromZero);

    // ── Approval ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Where a job that may go ahead stands: with someone, or waiting for someone.</summary>
    private static JobOrderStatus Waiting(JobOrder job) => job.CrewId is not null || job.TechnicianName is not null ? JobOrderStatus.Assigned : JobOrderStatus.Ready;

    /// <summary>After any change of the plan: sends it for approval, lets it go ahead, or asks again because the cost went up.</summary>
    private async Task SettleApprovalAsync(JobOrder job, CancellationToken token)
    {
        var rules = await MaintenanceRules.ReadAsync(db, token);
        // Scheduled care was decided when the schedule was made.
        var needs = job.PlanId is null && rules.ApprovalFrom is { } from && job.EstimatedCost >= from && !(job.ApprovedCost >= job.EstimatedCost);
        job.ApprovalSkipped = needs && job.Priority == MaintenancePriority.Emergency && rules.EmergencyFirst;
        var was = job.JobState;
        if (was == JobOrderStatus.ForApproval) await approvals.CancelAsync(ApprovalType.JobOrder, job.Id, token);
        if (needs && !job.ApprovalSkipped)
        {
            job.JobState = JobOrderStatus.ForApproval;
            await approvals.StartAsync(ApprovalSubjects.From(job) with { RequestedAt = Now }, token);
            if (was != JobOrderStatus.ForApproval) Log(job, "Sent for approval", was);
        }
        else
        {
            job.JobState = Waiting(job);
            if (was == JobOrderStatus.ForApproval) Log(job, job.ApprovalSkipped ? "Emergency: may start before approval" : "Approval no longer needed", was);
            else if (job.ApprovalSkipped && job.Events.All(e => e.Action != "Emergency: may start before approval")) Log(job, "Emergency: may start before approval", was);
        }
    }

    public async Task<JobOrderDetail> ApproveAsync(Guid id, CancellationToken token, string? note = null)
    {
        var job = await LoadAsync(id, token);
        if (job.JobState != JobOrderStatus.ForApproval) throw new RuleException("Only a job order waiting for approval can be approved.");
        if ((await approvals.ApproveAsync(ApprovalSubjects.From(job), note, token)).Final)
        {
            (job.ApprovedCost, job.DecidedBy, job.DecidedAt) = (job.EstimatedCost, Me, Now);
            job.JobState = Waiting(job);
            Log(job, "Approved", JobOrderStatus.ForApproval, Text.Clean(note));
            await TellAssignedAsync(job, new HashSet<Guid>(), token);
        }
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<JobOrderDetail> RejectAsync(Guid id, DecisionRequest request, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (job.JobState != JobOrderStatus.ForApproval) throw new RuleException("Only a job order waiting for approval can be rejected.");
        var reason = Text.Required(request.Reason, "The reason", 500);
        await approvals.DeclineAsync(ApprovalSubjects.From(job), reason, token);
        End(job, JobOrderStatus.Rejected, "Rejected", reason);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<JobOrderDetail> CancelAsync(Guid id, DecisionRequest request, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (!JobTargets.Planning.Contains(job.JobState) && !JobTargets.Working.Contains(job.JobState)) throw new RuleException("This job is finished, so it can't be cancelled.");
        var reason = Text.Required(request.Reason, "The reason", 500);
        if (job.JobState == JobOrderStatus.ForApproval) await approvals.CancelAsync(ApprovalType.JobOrder, job.Id, token);
        End(job, JobOrderStatus.Cancelled, "Cancelled", reason);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    /// <summary>It won't be done. The people who reported the problem still have it, so their reports wait for a decision again.</summary>
    private void End(JobOrder job, JobOrderStatus state, string action, string reason)
    {
        var was = job.JobState;
        if (was == JobOrderStatus.OnHold) CloseHold(job, Now);
        (job.JobState, job.DecidedBy, job.DecidedAt, job.DecisionReason) = (state, Me, Now, reason);
        foreach (var r in job.Requests.ToList()) { r.RequestState = ServiceRequestStatus.Open; r.JobOrderId = null; }
        Log(job, action, was, reason);
    }

    // ── Its reports ────────────────────────────────────────────────────────────────────────────────

    private async Task<List<ServiceRequest>> RequestsAsync(IReadOnlyList<Guid> ids, CancellationToken token)
    {
        if (ids.Count == 0) return [];
        var rows = await db.ServiceRequests.Where(r => ids.Contains(r.Id)).OrderBy(r => r.ReportedAt).ToListAsync(token);
        if (rows.Count != ids.Distinct().Count()) throw new NotFoundException("The service request");
        if (rows.FirstOrDefault(r => r.RequestState != ServiceRequestStatus.Open) is { } taken) throw new RuleException($"{taken.RequestNumber} is not waiting any more. Reload the page.");
        return rows;
    }

    private void Link(ServiceRequest r, JobOrder job) => LinkTo(r, job, Me, Now);

    internal static void LinkTo(ServiceRequest r, JobOrder job, string by, DateTime now)
    {
        (r.RequestState, r.JobOrderId, r.JobOrder) = (ServiceRequestStatus.InProgress, job.Id, job);
        if (r.AcknowledgedAt is null) (r.AcknowledgedAt, r.AcknowledgedBy) = (now, by);
    }

    // ── Shared ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>When something happened, as UTC: now unless another time is given, and never in the future.</summary>
    private DateTime Past(DateTimeOffset? at, string what, DateTime? notBefore = null, string? before = null)
    {
        var time = at?.UtcDateTime ?? Now;
        // A browser's clock may be a little ahead.
        if (time > Now.AddMinutes(5)) throw new RuleException($"{what} can't be in the future.");
        if (time > Now) time = Now;
        if (notBefore is { } limit && time < limit)
        {
            if (limit - time < TimeSpan.FromMinutes(1)) return limit; // typed to the minute
            throw new RuleException($"{what} can't be before {before}.");
        }
        return time;
    }

    private void Log(JobOrder job, string action, JobOrderStatus? from, string? note = null, DateTime? at = null) => Log(db, job, action, from, note, at ?? Now, user.UserId, Me);

    internal static void Log(WaterWorksContext db, JobOrder job, string action, JobOrderStatus? from, string? note, DateTime at, Guid? userId, string by) => db.JobOrderEvents.Add(new JobOrderEvent
    {
        Id = Guid.CreateVersion7(), JobOrderId = job.Id, JobOrder = job, Action = action, FromState = from, ToState = job.JobState, Note = note is { Length: > 1000 } ? note[..1000] : note, At = at, ByUserId = userId, By = by,
    });

    private async Task SaveAsync(CancellationToken token)
    {
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("Someone else just changed this. Refresh and try again."); }
    }

    private async Task<JobOrder> LoadAsync(Guid id, CancellationToken token) =>
        await db.JobOrders.Include(j => j.ProblemType).Include(j => j.Tasks).Include(j => j.Lines).Include(j => j.Events).Include(j => j.Requests).Include(j => j.Charges).Include(j => j.Asset).Include(j => j.Plan).AsSplitQuery()
            .FirstOrDefaultAsync(j => j.Id == id, token) ?? throw new NotFoundException("The job order");

    // ── Reading back ───────────────────────────────────────────────────────────────────────────────

    private IQueryable<JobOrder> Heads() => db.JobOrders.AsNoTracking().Include(j => j.ProblemType).Include(j => j.Consumer).Include(j => j.Asset).Include(j => j.Zone).Include(j => j.Crew).Include(j => j.Plan);

    public async Task<PagedResult<JobOrderDto>> SearchAsync(JobOrderQuery query, CancellationToken token)
    {
        var (page, size) = (Math.Max(1, query.Page), Math.Clamp(query.PageSize, 1, MaxPageSize));
        var q = Heads();
        if (Text.Clean(query.Search) is { } s)
            q = q.Where(j => j.JobNumber.Contains(s) || j.Description.Contains(s) || (j.Address != null && j.Address.Contains(s)) || (j.Consumer != null && (j.Consumer.Name.Contains(s) || j.Consumer.AccountNo.Contains(s)))
                || (j.Asset != null && (j.Asset.Code.Contains(s) || j.Asset.Name.Contains(s))) || j.Requests.Any(r => r.RequestNumber.Contains(s)));
        if (query.Status == "Open") q = q.Where(j => JobTargets.Open.Contains(j.JobState));
        else if (query.Status is { Length: > 0 } name)
        {
            if (!Enum.TryParse<JobOrderStatus>(name, out var state)) throw new RuleException("Unknown status.");
            q = q.Where(j => j.JobState == state);
        }
        if (query.Priority is { } priority) q = q.Where(j => j.Priority == priority);
        if (query.Kind is { } kind) q = q.Where(j => j.Kind == kind);
        if (query.ProblemTypeId is { } type) q = q.Where(j => j.ProblemTypeId == type);
        if (query.CrewId is { } crew) q = q.Where(j => j.CrewId == crew);
        if (query.ZoneId is { } zone) q = q.Where(j => j.ZoneId == zone);
        if (query.ConsumerId is { } consumer) q = q.Where(j => j.ConsumerId == consumer);
        if (query.AssetId is { } asset) q = q.Where(j => j.AssetId == asset);
        if (query.ScheduledOn is { } day) q = q.Where(j => j.ScheduledOn == day);
        if (query.Late) q = q.Late(Now);
        if (query.Unassigned) q = q.Where(j => JobTargets.Open.Contains(j.JobState) && j.CrewId == null && j.TechnicianName == null);
        if (query.Mine)
        {
            var me = user.UserId ?? Guid.Empty;
            q = q.Where(j => j.TechnicianUserId == me || (j.CrewId != null && db.CrewMembers.Any(m => m.CrewId == j.CrewId && m.UserId == me)));
        }
        var total = await q.CountAsync(token);
        // The priority is kept as a word, so its order is spelled out.
        var open = query.Status == "Open" || query.Mine || query.Late || query.Unassigned;
        q = open
            ? q.OrderBy(j => j.Priority == MaintenancePriority.Emergency ? 0 : j.Priority == MaintenancePriority.High ? 1 : j.Priority == MaintenancePriority.Normal ? 2 : 3).ThenBy(j => j.RepairDueAt == null).ThenBy(j => j.RepairDueAt).ThenBy(j => j.ReportedAt)
            : q.OrderByDescending(j => j.ReportedAt).ThenByDescending(j => j.JobNumber);
        var rows = await q.Skip((page - 1) * size).Take(size).ToListAsync(token);
        return new PagedResult<JobOrderDto>(await ToDtosAsync(rows, token), total, page, size);
    }

    public async Task<MaintenanceCounts> CountAsync(CancellationToken token)
    {
        var now = Now;
        var open = await db.JobOrders.AsNoTracking().Where(j => JobTargets.Open.Contains(j.JobState)).Select(j => new { j.JobState, j.Priority, Nobody = j.CrewId == null && j.TechnicianName == null }).ToListAsync(token);
        int Of(JobOrderStatus s) => open.Count(j => j.JobState == s);
        return new MaintenanceCounts(await db.ServiceRequests.CountAsync(r => r.RequestState == ServiceRequestStatus.Open, token), open.Count, await db.JobOrders.AsNoTracking().Late(now).CountAsync(token),
            open.Count(j => j.Priority == MaintenancePriority.Emergency), open.Count(j => j.Nobody && j.JobState != JobOrderStatus.Done), Of(JobOrderStatus.OnHold), Of(JobOrderStatus.Done), Of(JobOrderStatus.ForApproval),
            await db.WaterInterruptions.CountAsync(i => i.InterruptionState == InterruptionStatus.Scheduled || i.InterruptionState == InterruptionStatus.Ongoing, token));
    }

    private async Task<List<JobOrderDto>> ToDtosAsync(List<JobOrder> rows, CancellationToken token)
    {
        var ids = rows.Select(j => j.Id).ToList();
        var requests = await db.ServiceRequests.AsNoTracking().Where(r => r.JobOrderId != null && ids.Contains(r.JobOrderId!.Value)).GroupBy(r => r.JobOrderId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N, token);
        var (now, soon) = (Now, (await MaintenanceRules.ReadAsync(db, token)).SoonHours);
        return rows.Select(j => new JobOrderDto(
            j.Id, j.JobNumber, j.Kind, j.JobState, j.Priority, j.ProblemTypeId, j.ProblemType.Name, j.ProblemType.IsLeak, j.Description,
            j.ConsumerId, j.Consumer?.AccountNo, j.Consumer?.Name, j.AssetId, j.Asset?.Code, j.Asset?.Name, j.ZoneId, j.Zone?.Name, j.Address, j.Latitude, j.Longitude, j.ContactName, j.ContactNo,
            Times.Utc(j.ReportedAt), Times.Utc(j.ResponseDueAt), Times.Utc(JobTargets.RepairDue(j, now)), JobTargets.Response(j, now, soon), JobTargets.Repair(j, now, soon),
            j.CrewId, j.Crew?.Name, j.TechnicianEmployeeId, j.TechnicianUserId, j.TechnicianName, j.ScheduledOn, Times.Utc(j.AssignedAt), Times.Utc(j.StartedAt), j.HoldReason, j.HoldNote, Times.Utc(j.HoldStartedAt), HoldHours(j, now),
            Times.Utc(j.DoneAt), Times.Utc(j.VerifiedAt), j.ReworkCount, j.EstimatedCost, j.ActualCost, j.ApprovalSkipped, j.IsChargeable, j.PlanId, j.Plan?.Name, j.PlanDueOn, requests.GetValueOrDefault(j.Id), j.RequestedBy, Times.Utc(j.RequestedAt))).ToList();
    }

    private static decimal HoldHours(JobOrder j, DateTime now) => Math.Round(j.HoldMinutes / 60m + (j is { JobState: JobOrderStatus.OnHold, HoldStartedAt: { } since } && now > since ? (decimal)(now - since).TotalHours : 0m), 2);

    public async Task<JobOrderDetail> GetAsync(Guid id, CancellationToken token)
    {
        var j = await Heads().Include(x => x.Tasks).Include(x => x.Lines).Include(x => x.Events).Include(x => x.Requests).Include(x => x.Charges).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The job order");
        var head = (await ToDtosAsync([j], token)).Single();
        var approval = j.JobState == JobOrderStatus.ForApproval ? (await approvals.DescribeAsync([ApprovalSubjects.From(j)], token)).GetValueOrDefault(j.Id) : null;
        var parent = j.ParentJobId is { } p ? await db.JobOrders.AsNoTracking().Where(x => x.Id == p).Select(x => new RelatedJob(x.Id, x.JobNumber, x.JobState.ToString())).FirstOrDefaultAsync(token) : null;
        var next = await db.JobOrders.AsNoTracking().Where(x => x.ParentJobId == id).OrderBy(x => x.JobNumber).Select(x => new RelatedJob(x.Id, x.JobNumber, x.JobState.ToString())).ToListAsync(token);
        var meter = j.ConsumerId is { } c ? await db.MeterAssignments.AsNoTracking().Where(a => a.ConsumerId == c && a.ToDate == null).Select(a => a.Meter.MeterNo).FirstOrDefaultAsync(token) : null;
        var rules = await MaintenanceRules.ReadAsync(db, token);
        return new JobOrderDetail(head, JobTargets.WorkHours(j), JobTargets.RepairHours(j), j.StartedBy, j.DoneBy, j.Cause, j.ActionTaken, j.WaterLost, j.OldMeterNo, j.OldMeterReading, j.NewMeterNo, j.MeterLastCharge,
            j.VerifiedBy, j.VerificationNote, j.ApprovedCost, j.DecidedBy, Times.Utc(j.DecidedAt), j.DecisionReason, j.JobState == JobOrderStatus.Done && !(rules.SeparateVerifier && j.DoneByUserId == user.UserId), meter, parent, next,
            j.Tasks.OrderBy(t => t.SortOrder).Select(t => new JobTaskDto(t.Id, t.Description, Times.Utc(t.DoneAt), t.DoneBy)).ToList(),
            j.Lines.OrderBy(l => l.Kind).ThenBy(l => l.SortOrder).Select(l => new JobLineDto(l.Id, l.Kind, l.MaterialId, l.WorkerUserId, l.Description, l.Unit, l.UnitCost, l.Planned, l.Used, LineCost(l.UnitCost, l.Planned), LineCost(l.UnitCost, l.Used))).ToList(),
            j.Events.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Select(e => new JobEventDto(e.Id, Times.Utc(e.At), e.By, e.Action, e.FromState?.ToString(), e.ToState.ToString(), e.Note)).ToList(),
            await ChargesAsync(j, token),
            j.Requests.OrderBy(r => r.ReportedAt).Select(r => new JobRequestDto(r.Id, r.RequestNumber, r.RequestState.ToString(), r.ReporterName, r.ReporterContact, Times.Utc(r.ReportedAt), r.Description)).ToList(), approval,
            await PeopleAsync(j, token), j.WaterUnitCost ?? rules.WaterCost, JobTargets.WaterCost(j, rules.WaterCost));
    }

    private async Task<IReadOnlyList<JobPersonDto>> PeopleAsync(JobOrder j, CancellationToken token)
    {
        var crew = j.CrewId is { } c ? await db.CrewMembers.AsNoTracking().Where(m => m.CrewId == c).OrderByDescending(m => m.IsLeader).ThenBy(m => m.Name).ToListAsync(token) : [];
        string Role(string name) => name == j.TechnicianName ? "Technician" : crew.FirstOrDefault(m => m.Name == name) is not { } m ? "Other" : m.IsLeader ? "Crew leader" : "Crew";
        var people = j.Lines.Where(l => l is { Kind: JobLineKind.Labor, Used: > 0 }).OrderBy(l => l.SortOrder).Select(l => new JobPersonDto(l.Description, Role(l.Description), l.Used, l.UnitCost, LineCost(l.UnitCost, l.Used))).ToList();
        if (people.Count == 0) people.AddRange(crew.Where(m => !m.HasLeft && m.Name is not null).Select(m => new JobPersonDto(m.Name!, Role(m.Name!), null, null, null)));
        if (j.TechnicianName is { } technician && people.All(p => p.Name != technician)) people.Insert(0, new JobPersonDto(technician, Role(technician), null, null, null));
        return people;
    }
}
