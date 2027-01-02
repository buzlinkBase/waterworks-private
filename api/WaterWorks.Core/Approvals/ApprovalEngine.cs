using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Notifications;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Approvals;

public interface IApprovalEngine
{
    /// <summary>Puts a new request on its first step. The caller saves.</summary>
    Task StartAsync(ApprovalSubject subject, CancellationToken token);

    /// <summary>Records the caller's approval; throws when they may not give it. The caller saves.</summary>
    Task<ApprovalResult> ApproveAsync(ApprovalSubject subject, string? note, CancellationToken token);

    /// <summary>Records the caller's rejection, which ends the request. The caller saves.</summary>
    Task DeclineAsync(ApprovalSubject subject, string reason, CancellationToken token);

    /// <summary>The request was withdrawn. The caller saves.</summary>
    Task CancelAsync(ApprovalType type, Guid requestId, CancellationToken token);

    /// <summary>Hands the waiting step to one other person. Saves.</summary>
    Task ReassignAsync(ApprovalSubject subject, Guid userId, string? note, CancellationToken token);

    /// <summary>Sends the reminders and escalations that are due in this location. Saves.</summary>
    Task SweepAsync(CancellationToken token);

    /// <summary>Where each request stands for the caller. Writes nothing.</summary>
    Task<IReadOnlyDictionary<Guid, ApprovalInfo>> DescribeAsync(IReadOnlyCollection<ApprovalSubject> subjects, CancellationToken token);
}

/// <summary>
/// The approval rules, as HRIS applies them: a request walks the steps of the workflow matching its type and
/// amount (one step for anyone with the permission when none matches). A workflow narrows who may decide and
/// never grants the permission. With the location's override on, an Owner or Admin may decide any step,
/// their own requests included.
/// </summary>
public sealed class ApprovalEngine(IUnitOfWorkService uow, ICurrentUser user, IMemberDirectory directory, IApprovalOutbox outbox, TimeProvider clock) : IApprovalEngine
{
    private readonly WaterWorksContext db = uow.Context;

    public const string PendingStatus = "Pending Your Approval";

    private sealed record Person(Guid UserId, IReadOnlyCollection<string> Roles, Func<string, bool> Can);

    private sealed record Standing(bool Eligible, bool Override, Guid? OnBehalfOf)
    {
        public bool CanDecide => Eligible || Override;
        public bool IsOverride => Override && !Eligible;
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => LocalClock.Today(clock);

    // ── Actions ────────────────────────────────────────────────────────────────────────────────────

    public async Task StartAsync(ApprovalSubject subject, CancellationToken token)
    {
        var (instance, steps) = await NewAsync(subject, token);
        Track(instance);
        await NotifyApproversAsync(instance, steps, null, token);
    }

    public async Task<ApprovalResult> ApproveAsync(ApprovalSubject subject, string? note, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to approve.");
        var (instance, steps) = await LoadOrStartAsync(subject, token);
        var info = ApprovalTypes.Of(instance.Type);
        var step = StepOf(instance, steps);
        var standing = await StandingAsync(instance, step, token);
        if (!standing.CanDecide) throw new RuleException(await RefusalAsync(instance, step, userId, info, token));

        var key = standing.OnBehalfOf ?? userId;
        var here = instance.Actions.Where(a => a.Step == instance.CurrentStep && a.Kind == ApprovalActionKind.Approved).ToList();
        if (!standing.IsOverride && here.Any(a => (a.OnBehalfOfUserId ?? a.ActorUserId) == key))
            throw new RuleException("You already approved this step. Another approver has to act on it.");

        var clean = Text.Optional(note, "The note", 500);
        if (step.NoteRequired && clean is null) throw new RuleException("A note is required for this step.");

        var approvers = here.Select(a => a.OnBehalfOfUserId ?? a.ActorUserId).Append(key).Distinct().Count();
        Record(instance, ApprovalActionKind.Approved, userId, standing, clean);
        if (!standing.IsOverride && approvers < step.MinApprovals) return new(false, false);

        if (instance.CurrentStep >= steps.Count)
        {
            instance.State = ApprovalState.Approved;
            await NotifyRequesterAsync(instance, "Approved", clean, token);
            return new(true, true);
        }

        instance.CurrentStep++;
        instance.StepEnteredAt = Now;
        instance.ReminderCount = 0;
        instance.LastReminderAt = null;
        instance.EscalatedToUserId = null;
        instance.ReassignedUserId = null;
        await NotifyApproversAsync(instance, steps, clean, token);
        return new(false, true);
    }

    public async Task DeclineAsync(ApprovalSubject subject, string reason, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to reject.");
        var (instance, steps) = await LoadOrStartAsync(subject, token);
        var info = ApprovalTypes.Of(instance.Type);
        var step = StepOf(instance, steps);
        var standing = await StandingAsync(instance, step, token);
        if (!CanDecline(instance, info, standing))
            throw new RuleException(instance.RequestedByUserId == userId
                ? "You can't reject your own request. Cancel it instead."
                : await RefusalAsync(instance, step, userId, info, token));

        Record(instance, ApprovalActionKind.Declined, userId, standing, reason);
        instance.State = ApprovalState.Declined;
        await NotifyRequesterAsync(instance, "Declined", reason, token);
    }

    public async Task CancelAsync(ApprovalType type, Guid requestId, CancellationToken token)
    {
        var instance = await FindAsync(type, requestId, token);
        if (instance is not null) instance.State = ApprovalState.Cancelled;
    }

    public async Task ReassignAsync(ApprovalSubject subject, Guid userId, string? note, CancellationToken token)
    {
        var actor = user.UserId ?? throw new RuleException("Sign in to reassign.");
        if (!user.IsOwnerOrAdmin) throw new RuleException("Only an Owner or Admin can reassign a step.");
        if (userId == actor && !await OverrideEnabledAsync(token))
            throw new RuleException("This location doesn't let Owners and Admins decide any step, so you can't reassign one to yourself. Choose another approver.");

        var (instance, steps) = await LoadOrStartAsync(subject, token);
        var info = ApprovalTypes.Of(instance.Type);
        var target = (await directory.GetAsync(token)).FirstOrDefault(m => m.UserId == userId) ?? throw new RuleException("Choose a member of this location.");
        if (!target.Can(info.ApprovePermission)) throw new RuleException($"{target.Name} is not allowed to approve this kind of request.");
        if (instance.RequestedByUserId == userId && userId != actor) throw new RuleException($"{target.Name} asked for this, so it can't be given to them.");

        instance.ReassignedUserId = userId;
        db.ApprovalActions.Add(new ApprovalAction
        {
            Id = Guid.CreateVersion7(), InstanceId = instance.Id, Step = instance.CurrentStep, Kind = ApprovalActionKind.Reassigned,
            ActorUserId = actor, ActorName = user.Name ?? "Unknown", Note = Text.Optional(note, "The note", 500),
        });
        if (userId != actor) Queue(instance, target, PendingStatus, steps.Count, note);
        await uow.CommitChangesAsync("", token);
    }

    public async Task SweepAsync(CancellationToken token)
    {
        var waiting = await db.ApprovalInstances.Include(i => i.Actions)
            .Where(i => i.State == ApprovalState.InProgress && i.WorkflowId != null).ToListAsync(token);
        foreach (var instance in waiting)
        {
            var steps = await StepsAsync(instance.WorkflowId, token);
            var step = StepOf(instance, steps);
            if (!ApprovalSlaPolicy.HasSla(step)) continue;

            var decision = ApprovalSlaPolicy.Evaluate(instance, step, Now);
            var waited = $"Waiting {Math.Max(1, (int)(Now - instance.StepEnteredAt).TotalHours)} hours.";
            if (decision.Escalate)
            {
                instance.EscalatedToUserId = step.EscalateToUserId;
                var to = (await directory.GetAsync(token)).FirstOrDefault(m => m.UserId == step.EscalateToUserId);
                if (to is not null) Queue(instance, to, PendingStatus, steps.Count, $"Escalated to you. {waited}");
            }
            if (decision.Remind)
            {
                instance.ReminderCount++;
                instance.LastReminderAt = Now;
                await NotifyApproversAsync(instance, steps, $"Reminder. {waited}", token);
            }
        }
        await uow.CommitChangesAsync("", token);
    }

    public async Task<IReadOnlyDictionary<Guid, ApprovalInfo>> DescribeAsync(IReadOnlyCollection<ApprovalSubject> subjects, CancellationToken token)
    {
        if (subjects.Count == 0) return new Dictionary<Guid, ApprovalInfo>();
        var ids = subjects.Select(s => s.RequestId).ToList();
        var instances = await db.ApprovalInstances.AsNoTracking().Include(i => i.Actions)
            .Where(i => i.State == ApprovalState.InProgress && ids.Contains(i.RequestId)).ToListAsync(token);

        var result = new Dictionary<Guid, ApprovalInfo>();
        foreach (var subject in subjects)
        {
            var instance = instances.FirstOrDefault(i => i.Type == subject.Type && i.RequestId == subject.RequestId);
            var steps = instance is null ? null : await StepsAsync(instance.WorkflowId, token);
            if (instance is null) (instance, steps) = await NewAsync(subject, token);

            var info = ApprovalTypes.Of(instance.Type);
            var step = StepOf(instance, steps!);
            var standing = await StandingAsync(instance, step, token);
            var label = steps!.Count == 1 ? "Approval" : string.IsNullOrWhiteSpace(step.Name) ? $"Step {instance.CurrentStep} of {steps.Count}" : step.Name;
            result[subject.RequestId] = new ApprovalInfo(
                instance.CurrentStep, steps.Count, label, await WaitingForAsync(instance, step, token),
                standing.CanDecide, CanDecline(instance, info, standing), standing.IsOverride, step.NoteRequired, instance.StepEnteredAt);
        }
        return result;
    }

    // ── Instances and steps ────────────────────────────────────────────────────────────────────────

    private void Track(ApprovalInstance instance) => db.ApprovalInstances.Add(instance);

    private async Task<(ApprovalInstance, IReadOnlyList<ApprovalWorkflowStep>)> NewAsync(ApprovalSubject s, CancellationToken token)
    {
        var amount = s.Amount ?? 0;
        var workflow = (await db.ApprovalWorkflows.AsNoTracking().Where(w => w.Type == s.Type && w.IsActive && w.MinAmount <= amount).ToListAsync(token))
            .OrderByDescending(w => w.MinAmount).FirstOrDefault();
        var steps = await StepsAsync(workflow?.Id, token);
        var instance = new ApprovalInstance
        {
            Id = Guid.CreateVersion7(), Type = s.Type, RequestId = s.RequestId, WorkflowId = workflow?.Id,
            Title = s.Title, Detail = s.Detail, Amount = s.Amount, RequestedByUserId = s.RequestedByUserId, RequestedBy = s.RequestedBy,
            RequestedAt = s.RequestedAt == default ? Now : s.RequestedAt,
        };
        instance.StepEnteredAt = instance.RequestedAt;

        if (s.FirstApproval is { } first)
        {
            instance.CurrentStep = Math.Min(2, steps.Count);
            instance.Actions.Add(new ApprovalAction
            {
                Id = Guid.CreateVersion7(), InstanceId = instance.Id, Step = 1, Kind = ApprovalActionKind.Approved, ActorUserId = first.UserId, ActorName = first.Name,
            });
        }
        return (instance, steps);
    }

    private async Task<ApprovalInstance?> FindAsync(ApprovalType type, Guid requestId, CancellationToken token) =>
        db.ApprovalInstances.Local.FirstOrDefault(i => i.Type == type && i.RequestId == requestId && i.State == ApprovalState.InProgress && i.DeletedAt == null)
        ?? await db.ApprovalInstances.Include(i => i.Actions)
            .FirstOrDefaultAsync(i => i.Type == type && i.RequestId == requestId && i.State == ApprovalState.InProgress, token);

    // A request filed before this engine (or whose instance closed without the request) gets one here.
    private async Task<(ApprovalInstance, IReadOnlyList<ApprovalWorkflowStep>)> LoadOrStartAsync(ApprovalSubject subject, CancellationToken token)
    {
        var existing = await FindAsync(subject.Type, subject.RequestId, token);
        if (existing is not null) return (existing, await StepsAsync(existing.WorkflowId, token));

        var created = await NewAsync(subject, token);
        Track(created.Item1);
        return created;
    }

    private async Task<IReadOnlyList<ApprovalWorkflowStep>> StepsAsync(Guid? workflowId, CancellationToken token)
    {
        if (workflowId is { } id)
        {
            var steps = await db.ApprovalWorkflowSteps.AsNoTracking().Include(s => s.Approvers)
                .Where(s => s.WorkflowId == id).OrderBy(s => s.Order).ToListAsync(token);
            if (steps.Count > 0) return steps;
        }
        return [new ApprovalWorkflowStep { Order = 1, Approvers = [new ApprovalStepApprover { Kind = ApproverKind.Permission, PermissionAction = ApprovalTypes.Approve }] }];
    }

    private static ApprovalWorkflowStep StepOf(ApprovalInstance instance, IReadOnlyList<ApprovalWorkflowStep> steps) =>
        steps[Math.Clamp(instance.CurrentStep, 1, steps.Count) - 1];

    private void Record(ApprovalInstance instance, ApprovalActionKind kind, Guid userId, Standing standing, string? note) =>
        db.ApprovalActions.Add(new ApprovalAction
        {
            Id = Guid.CreateVersion7(), InstanceId = instance.Id, Step = instance.CurrentStep, Kind = kind, ActorUserId = userId, ActorName = user.Name ?? "Unknown",
            OnBehalfOfUserId = standing.OnBehalfOf, Note = note, IsOverride = standing.IsOverride,
        });

    // ── Who may decide ─────────────────────────────────────────────────────────────────────────────

    public async Task<bool> OverrideEnabledAsync(CancellationToken token) =>
        (await db.LocationSettings.AsNoTracking().Where(s => s.Key == SettingKeys.OwnerAdminOverride).Select(s => s.Value).FirstOrDefaultAsync(token)) == "true";


    // Those kinds let the requester turn their own request down (withdrawing it), as before workflows.
    private bool CanDecline(ApprovalInstance instance, ApprovalTypeInfo info, Standing standing) =>
        standing.CanDecide || (info.RequesterMayDecline && instance.RequestedByUserId == user.UserId && user.Can(info.ApprovePermission));

    // Never the requester, and never the same person on two steps.
    private static bool Blocked(ApprovalInstance instance, Guid userId) =>
        instance.RequestedByUserId == userId
        || instance.Actions.Any(a => a.Kind == ApprovalActionKind.Approved && a.Step < instance.CurrentStep && (a.ActorUserId == userId || a.OnBehalfOfUserId == userId));

    private static bool IsApprover(ApprovalInstance instance, ApprovalWorkflowStep step, Person person)
    {
        var info = ApprovalTypes.Of(instance.Type);
        if (!person.Can(info.ApprovePermission)) return false;
        if (instance.EscalatedToUserId == person.UserId) return true;
        if (instance.ReassignedUserId is { } to) return to == person.UserId;
        return step.Approvers.Any(a => a.Kind switch
        {
            ApproverKind.Role => a.RoleName is { } role && person.Roles.Contains(role, StringComparer.OrdinalIgnoreCase),
            ApproverKind.Person => a.UserId == person.UserId,
            _ => person.Can(info.Permission(a.PermissionAction ?? ApprovalTypes.Approve)),
        });
    }

    private async Task<IReadOnlyList<Guid>> DelegatorsAsync(Guid userId, CancellationToken token)
    {
        var today = Today;
        return await db.ApprovalDelegations.AsNoTracking().Where(d => d.ToUserId == userId && d.StartDate <= today && d.EndDate >= today)
            .Select(d => d.FromUserId).ToListAsync(token);
    }

    private static Person PersonOf(Member m) => new(m.UserId, m.Roles, m.Can);

    private async Task<Standing> StandingAsync(ApprovalInstance instance, ApprovalWorkflowStep step, CancellationToken token)
    {
        if (user.UserId is not { } userId) return new(false, false, null);
        var info = ApprovalTypes.Of(instance.Type);
        if (!user.Can(info.ApprovePermission)) return new(false, false, null);

        // A step only for a higher permission stays closed to those without it, override or not.
        var needed = step.Approvers.All(a => a.Kind == ApproverKind.Permission)
            ? step.Approvers.Select(a => info.Permission(a.PermissionAction ?? ApprovalTypes.Approve)).ToList()
            : [];
        var overrides = user.IsOwnerOrAdmin && (needed.Count == 0 || needed.Any(user.Can)) && await OverrideEnabledAsync(token);

        if (Blocked(instance, userId)) return new(false, overrides, null);
        if (IsApprover(instance, step, new Person(userId, user.Roles, user.Can))) return new(true, overrides, null);

        var delegators = await DelegatorsAsync(userId, token);
        if (delegators.Count > 0)
        {
            var members = await directory.GetAsync(token);
            foreach (var member in members.Where(m => delegators.Contains(m.UserId)))
                if (!Blocked(instance, member.UserId) && IsApprover(instance, step, PersonOf(member))) return new(true, overrides, member.UserId);
        }
        return new(false, overrides, null);
    }

    private async Task<string> RefusalAsync(ApprovalInstance instance, ApprovalWorkflowStep step, Guid userId, ApprovalTypeInfo info, CancellationToken token)
    {
        if (instance.RequestedByUserId == userId) return info.SelfApproval;
        if (Blocked(instance, userId)) return $"A different person must give the {(instance.CurrentStep == 2 ? "second" : "next")} approval.";
        if (step.Approvers.All(a => a.PermissionAction == ApprovalTypes.ApproveLarge) && !user.Can(info.Permission(ApprovalTypes.ApproveLarge)))
            return "This approval of a large memo needs the permission to approve large amounts.";
        var waiting = await WaitingForAsync(instance, step, token);
        return waiting.Count == 0 ? "You are not an approver for this step." : $"You are not an approver for this step. It is waiting for {string.Join(", ", waiting)}.";
    }

    private async Task<IReadOnlyList<string>> WaitingForAsync(ApprovalInstance instance, ApprovalWorkflowStep step, CancellationToken token)
    {
        var info = ApprovalTypes.Of(instance.Type);
        var members = instance.ReassignedUserId is not null || instance.EscalatedToUserId is not null || step.Approvers.Any(a => a.Kind == ApproverKind.Person)
            ? await directory.GetAsync(token)
            : [];
        string NameOf(Guid? id) => members.FirstOrDefault(m => m.UserId == id)?.Name ?? "a member";

        var names = instance.ReassignedUserId is { } to
            ? [NameOf(to)]
            : step.Approvers.Select(a => a.Kind switch
            {
                ApproverKind.Role => a.RoleName ?? "",
                ApproverKind.Person => NameOf(a.UserId),
                _ => a.PermissionAction == ApprovalTypes.ApproveLarge ? "anyone who can approve large amounts" : $"anyone who can approve a {info.Label.ToLowerInvariant()}",
            }).ToList();
        if (instance.EscalatedToUserId is { } escalated) names.Add(NameOf(escalated));
        return names;
    }

    // ── Notices ────────────────────────────────────────────────────────────────────────────────────

    private async Task NotifyApproversAsync(ApprovalInstance instance, IReadOnlyList<ApprovalWorkflowStep> steps, string? note, CancellationToken token)
    {
        var members = await directory.GetAsync(token);
        if (members.Count == 0) return;
        var step = StepOf(instance, steps);
        var approvers = members.Where(m => !Blocked(instance, m.UserId) && IsApprover(instance, step, PersonOf(m))).Select(m => m.UserId).ToList();

        var today = Today;
        var delegates = await db.ApprovalDelegations.AsNoTracking().Where(d => approvers.Contains(d.FromUserId) && d.StartDate <= today && d.EndDate >= today)
            .Select(d => d.ToUserId).ToListAsync(token);
        foreach (var member in members.Where(m => (approvers.Contains(m.UserId) || delegates.Contains(m.UserId)) && !Blocked(instance, m.UserId) && m.UserId != user.UserId))
            Queue(instance, member, PendingStatus, steps.Count, note);
    }

    private async Task NotifyRequesterAsync(ApprovalInstance instance, string status, string? note, CancellationToken token)
    {
        if (instance.RequestedByUserId is not { } requester || requester == user.UserId) return;
        var member = (await directory.GetAsync(token)).FirstOrDefault(m => m.UserId == requester);
        if (member is not null) Queue(instance, member, status, null, note);
    }

    private void Queue(ApprovalInstance instance, Member to, string status, int? steps, string? note)
    {
        var info = ApprovalTypes.Of(instance.Type);
        var waiting = status == PendingStatus;
        Notify.Add(db, Now, to.UserId, NotificationKind.Approval, waiting ? $"{info.Label}: needs your approval" : $"{info.Label}: {(status == "Declined" ? "rejected" : status.ToLowerInvariant())}",
            string.Join(" · ", new[] { waiting ? $"Asked by {instance.RequestedBy}" : null, Text.Clean(note) }.Where(x => x is not null)), waiting ? "/approvals/inbox" : info.Path);

        if (string.IsNullOrWhiteSpace(to.Email)) return;
        outbox.Add(new ApprovalNotice(to.UserId, to.Email, to.Name, instance.Type, instance.RequestId, instance.Id, instance.RequestedBy, status,
            steps is > 1 ? instance.CurrentStep : null, steps is > 1 ? steps : null, note));
    }
}
