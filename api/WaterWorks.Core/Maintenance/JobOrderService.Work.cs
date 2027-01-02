using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Maintenance;

/// <summary>Who does the job, and what the crew records while doing it.</summary>
public sealed partial class JobOrderService
{
    public async Task<JobOrderDetail> AssignAsync(Guid id, AssignRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (job.JobState == JobOrderStatus.ForApproval) throw new RuleException("This job is waiting for approval. It can be given to someone once it is approved.");
        if (!JobTargets.Planning.Contains(job.JobState) && !JobTargets.Working.Contains(job.JobState)) throw new RuleException("This job is finished, so it can't be given to someone else.");
        var working = JobTargets.Working.Contains(job.JobState);
        if (working && r.CrewId is null && r.TechnicianEmployeeId is null && r.TechnicianUserId is null) throw new RuleException("Work already started. Choose who continues it.");
        var (was, had) = (job.JobState, job.CrewId is not null || job.TechnicianName is not null);
        var before = await AssigneesAsync(job, token);
        await GiveAsync(job, r.CrewId, r.TechnicianEmployeeId, r.TechnicianUserId, token);
        job.ScheduledOn = r.ScheduledOn;
        if (!working) job.JobState = Waiting(job);

        var crew = r.CrewId is { } c ? await db.Crews.AsNoTracking().Where(x => x.Id == c).Select(x => x.Name).FirstAsync(token) : null;
        var who = string.Join(", ", new[] { crew, job.TechnicianName }.Where(x => x is not null));
        var day = r.ScheduledOn is { } on ? on.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture) : null;
        var note = string.Join(" · ", new[] { who.Length == 0 ? null : who, day, Text.Optional(r.Note, "The note", 500) }.Where(x => x is not null));
        Log(job, who.Length == 0 ? "Taken back" : had ? "Given to someone else, or moved" : "Assigned", was, note.Length == 0 ? null : note);
        await TellAssignedAsync(job, before, token);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    /// <summary>Who signs in to do this job: its technician and its crew.</summary>
    private async Task<HashSet<Guid>> AssigneesAsync(JobOrder job, CancellationToken token)
    {
        var people = job.CrewId is { } crew ? await db.CrewMembers.AsNoTracking().Where(m => m.CrewId == crew && m.UserId != null && !m.HasLeft).Select(m => m.UserId!.Value).ToListAsync(token) : [];
        if (job.TechnicianUserId is { } technician) people.Add(technician);
        return people.ToHashSet();
    }

    /// <summary>Tells whoever just got the job, once it may go ahead.</summary>
    private async Task TellAssignedAsync(JobOrder job, IReadOnlySet<Guid> before, CancellationToken token)
    {
        if (job.JobState is JobOrderStatus.ForApproval or JobOrderStatus.Ready) return;
        var body = string.Join(" · ", new[] { job.Description, job.Address, job.ScheduledOn?.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture) }.Where(x => !string.IsNullOrWhiteSpace(x)));
        foreach (var id in (await AssigneesAsync(job, token)).Where(p => !before.Contains(p) && p != user.UserId))
            Notifications.Notify.Add(db, Now, id, NotificationKind.Job, $"Job {job.JobNumber} was given to you", body, "/my-jobs");
    }

    /// <summary>Gives the job to a crew, a technician, both or nobody. A technician it already has stays as they are, so a job can be moved while Admin can't be read.</summary>
    private async Task GiveAsync(JobOrder job, Guid? crewId, Guid? employeeId, Guid? userId, CancellationToken token)
    {
        if (crewId is { } c && c != job.CrewId && !await db.Crews.AnyAsync(x => x.Id == c && x.IsActive, token)) throw new RuleException("Choose an active crew.");
        if (employeeId is { } e)
        {
            if (e != job.TechnicianEmployeeId)
            {
                var who = await employees.FindAsync(e, token) ?? throw new RuleException("This employee is no longer in Admin. Choose someone else.");
                if (who.IsSeparated) throw new RuleException($"{who.Name} has left the company. Choose someone else.");
                (job.TechnicianEmployeeId, job.TechnicianUserId, job.TechnicianName) = (who.Id, who.UserId, who.Name);
            }
        }
        else if (userId is null) (job.TechnicianEmployeeId, job.TechnicianUserId, job.TechnicianName) = (null, null, null);
        else if (userId != job.TechnicianUserId || job.TechnicianEmployeeId is not null)
        {
            var who = (await directory.GetAsync(token)).FirstOrDefault(m => m.UserId == userId && m.Can(MaintenanceListService.Execute)) ?? throw new RuleException("Choose a technician from the list.");
            (job.TechnicianEmployeeId, job.TechnicianUserId, job.TechnicianName) = (null, userId, who.Name);
        }
        job.CrewId = crewId;
        job.AssignedAt = crewId is null && job.TechnicianName is null ? null : job.AssignedAt ?? Now;
    }

    public async Task<JobOrderDetail> StartAsync(Guid id, StepRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (job.JobState is not (JobOrderStatus.Ready or JobOrderStatus.Assigned)) throw new RuleException(job.JobState == JobOrderStatus.ForApproval ? "This job is still waiting for approval." : "This job already started or is finished.");
        var at = Past(r.At, "The start", job.ReportedAt, "the problem was reported");
        var was = job.JobState;
        // Whoever starts a job nobody has is the one doing it.
        if (was == JobOrderStatus.Ready && user.UserId is { } me) (job.TechnicianUserId, job.TechnicianName, job.AssignedAt) = (me, Me, at);
        (job.JobState, job.StartedAt, job.StartedBy) = (JobOrderStatus.InProgress, at, Me);
        Log(job, "Started", was, Text.Clean(r.Note), at);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    /// <summary>The last thing the crew did: the next one can't be before it.</summary>
    private static DateTime LastStep(JobOrder job) => job.Events.Where(e => e.FromState != e.ToState && e.ToState is JobOrderStatus.InProgress or JobOrderStatus.OnHold).Select(e => e.At).Append(job.StartedAt ?? job.ReportedAt).Max();

    public async Task<JobOrderDetail> HoldAsync(Guid id, HoldRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (job.JobState != JobOrderStatus.InProgress) throw new RuleException("Only a job in progress can be put on hold.");
        if (!Enum.IsDefined(r.Reason)) throw new RuleException("Choose why it is on hold.");
        var note = r.Reason == HoldReason.Other ? Text.Required(r.Note, "What it waits for", 500) : Text.Optional(r.Note, "The note", 500);
        var at = Past(r.At, "The hold", LastStep(job), "the last step");
        (job.JobState, job.HoldReason, job.HoldNote, job.HoldStartedAt) = (JobOrderStatus.OnHold, r.Reason, note, at);
        job.HoldPauses = (await MaintenanceRules.ReadAsync(db, token)).HoldPauses;
        Log(job, "Put on hold", JobOrderStatus.InProgress, string.Join(": ", new[] { Words(r.Reason), note }.Where(x => x is not null)), at);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    internal static string Words(HoldReason reason) => reason switch
    {
        HoldReason.Materials => "Waiting for materials", HoldReason.Weather => "Bad weather", HoldReason.NoAccess => "No access", HoldReason.Permit => "Waiting for a permit", _ => "Other",
    };

    public async Task<JobOrderDetail> ResumeAsync(Guid id, StepRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (job.JobState != JobOrderStatus.OnHold) throw new RuleException("This job is not on hold.");
        var at = Past(r.At, "The return to work", job.HoldStartedAt, "it was put on hold");
        CloseHold(job, at);
        job.JobState = JobOrderStatus.InProgress;
        Log(job, "Resumed", JobOrderStatus.OnHold, Text.Clean(r.Note), at);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    private static void CloseHold(JobOrder job, DateTime at)
    {
        if (job.HoldStartedAt is { } since && at > since)
        {
            job.HoldMinutes += (int)Math.Round((at - since).TotalMinutes);
            if (job.HoldPauses && job.RepairDueAt is { } due) job.RepairDueAt = due + (at - since);
        }
        (job.HoldStartedAt, job.HoldReason, job.HoldNote, job.HoldPauses) = (null, null, null, false);
    }

    public async Task<JobOrderDetail> NoteAsync(Guid id, StepRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        Log(job, "Note", job.JobState, Text.Required(r.Note, "The note", 1000));
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<JobOrderDetail> SetTaskAsync(Guid id, Guid taskId, bool done, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (!JobTargets.Working.Contains(job.JobState)) throw new RuleException("The checklist is ticked while the job is being done. Start it first.");
        var task = job.Tasks.FirstOrDefault(t => t.Id == taskId) ?? throw new NotFoundException("The checklist line");
        if (done != task.DoneAt is not null) (task.DoneAt, task.DoneBy) = (done ? Now : null, done ? Me : null);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<JobOrderDetail> FinishAsync(Guid id, FinishRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (job.JobState != JobOrderStatus.InProgress) throw new RuleException(job.JobState == JobOrderStatus.OnHold ? "This job is on hold. Resume it first." : "Only a job in progress can be finished.");
        var rules = await MaintenanceRules.ReadAsync(db, token);
        if (rules.ChecklistRequired && job.Tasks.Count(t => t.DoneAt is null) is > 0 and var left) throw new RuleException($"{left} line{(left == 1 ? "" : "s")} of the checklist {(left == 1 ? "is" : "are")} not ticked yet.");
        var at = Past(r.At, "The finish", LastStep(job), "the last step");
        if (r.WaterLost is < 0 || (r.WaterLost is { } lost && decimal.Round(lost, 3) != lost)) throw new RuleException("The water lost must be 0 or more, with at most three decimals.");
        if (r.IsChargeable is { } pays)
        {
            if (pays && job.ConsumerId is null) throw new RuleException("This job is not at a consumer, so nobody can be charged for it.");
            job.IsChargeable = pays;
        }
        // Scheduled care finds nothing wrong, most of the time.
        job.Cause = job.Kind == JobOrderKind.Corrective ? Text.Required(r.Cause, "The cause", 100) : Text.Optional(r.Cause, "The cause", 100);
        (job.ActionTaken, job.WaterLost, job.WaterUnitCost) = (Text.Required(r.ActionTaken, "What was done", 1000), r.WaterLost, rules.WaterCost);
        if (r.Lines is { } used) await RecordLinesAsync(job, used, token);
        if (r.AssetCondition is { } condition && job.Asset is { } asset)
        {
            if (!Enum.IsDefined(condition)) throw new RuleException("Choose the condition of the asset.");
            asset.Condition = condition;
        }
        if (r.NewMeterId is { } meter) await ReplaceMeterAsync(job, r, meter, LocalClock.DateOf(at), token);

        (job.JobState, job.DoneAt, job.DoneBy, job.DoneByUserId) = (JobOrderStatus.Done, at, Me, user.UserId);
        Log(job, "Finished", JobOrderStatus.InProgress, job.NewMeterNo is not null && r.NewMeterId is not null ? $"{job.ActionTaken} Meter {job.OldMeterNo ?? "(none)"} replaced by {job.NewMeterNo}." : job.ActionTaken, at);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    /// <summary>The same as taking a meter off and fitting another on the consumer's page: what was used since the last bill is charged now, and the next bill starts at the new meter.</summary>
    private async Task ReplaceMeterAsync(JobOrder job, FinishRequest r, Guid meterId, DateOnly on, CancellationToken token)
    {
        var consumerId = job.ConsumerId ?? throw new RuleException("This job is not at a consumer, so it has no meter to replace.");
        var consumer = await db.Consumers.FirstAsync(c => c.Id == consumerId, token);
        if (consumer.ConsumerState == ConsumerStatus.Closed) throw new RuleException("This account is closed, so no meter can be fitted.");
        if (await db.BillingPeriods.AnyAsync(p => p.IsLocked && p.Year == on.Year && p.Month == on.Month, token))
            throw new RuleException($"{on.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} is locked, so a meter can't be replaced in it.");
        var fresh = await db.Meters.FirstOrDefaultAsync(m => m.Id == meterId, token) ?? throw new RuleException("Choose the new meter from the list.");
        if (fresh.MeterState == MeterStatus.Defective) throw new RuleException("The new meter is marked defective.");
        if (await db.MeterAssignments.AnyAsync(a => a.MeterId == meterId && a.ToDate == null, token)) throw new RuleException($"Meter {fresh.MeterNo} is already on a consumer.");
        if (r.NewMeterReading < 0 || decimal.Round(r.NewMeterReading, 3) != r.NewMeterReading) throw new RuleException("The new meter's reading must be 0 or more, with at most three decimals.");

        var worn = await db.MeterAssignments.Include(a => a.Meter).Include(a => a.Consumer).FirstOrDefaultAsync(a => a.ConsumerId == consumerId && a.ToDate == null, token);
        if (worn is not null)
        {
            if (on < worn.FromDate) throw new RuleException("The work can't be before the old meter was installed.");
            if (r.OldReading < worn.InitialReading) throw new RuleException("The old meter's reading can't be below the one it was installed at.");
            worn.FinalReading = r.OldReading;
            job.MeterLastCharge = await MeterService.SettleUsageAsync(db, user, clock, worn, on, r.OldReading, r.UnreadableReason, token);
            worn.ToDate = on;
            MeterService.TakeOff(db, user, clock, worn, r.OldMeterDefective);
            (job.OldMeterNo, job.OldMeterReading) = (worn.Meter.MeterNo, worn.FinalReading);
        }
        db.MeterAssignments.Add(new MeterAssignment { Id = Guid.CreateVersion7(), ConsumerId = consumerId, MeterId = fresh.Id, FromDate = on, InitialReading = r.NewMeterReading });
        fresh.MeterState = MeterStatus.Installed;
        job.NewMeterNo = fresh.MeterNo;
    }
}
