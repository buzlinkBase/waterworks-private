using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Approvals;

public sealed record ApproverDto(ApproverKind Kind, string? RoleName, Guid? UserId, string? PermissionAction);

public sealed record WorkflowStepDto(
    string? Name, int MinApprovals, bool NoteRequired, int? RemindAfterHours, int? RemindRepeatHours, int? EscalateAfterHours, Guid? EscalateToUserId,
    IReadOnlyList<ApproverDto> Approvers);

public sealed record WorkflowDto(Guid Id, ApprovalType Type, string Name, decimal MinAmount, bool IsActive, IReadOnlyList<WorkflowStepDto> Steps, int Waiting);

public sealed record WorkflowRequest(ApprovalType Type, string? Name, decimal MinAmount, bool IsActive, IReadOnlyList<WorkflowStepDto>? Steps);

public sealed record SetActiveRequest(bool IsActive);

/// <summary>A member and the kinds of request they may approve.</summary>
public sealed record ApproverOption(Guid UserId, string Name, IReadOnlyList<ApprovalType> Types);

public sealed record ApprovalOptions(IReadOnlyList<ApproverOption> Members, IReadOnlyList<string> Roles);

public interface IApprovalWorkflowService
{
    Task<IReadOnlyList<WorkflowDto>> GetAsync(CancellationToken token);
    Task<WorkflowDto> SaveAsync(Guid? id, WorkflowRequest request, CancellationToken token);
    Task<WorkflowDto> SetActiveAsync(Guid id, bool active, CancellationToken token);
    Task DeleteAsync(Guid id, CancellationToken token);
    Task<ApprovalOptions> GetOptionsAsync(CancellationToken token);
}

public sealed class ApprovalWorkflowService(IUnitOfWorkService uow, IMemberDirectory directory) : IApprovalWorkflowService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxSteps = 10;
    private const int MaxHours = 24 * 30;
    private static readonly string[] SystemRoleNames = ["Owner", "Admin", "Location Manager", "Billing Officer", "Meter Reader", "Cashier", "Technician"];

    public async Task<IReadOnlyList<WorkflowDto>> GetAsync(CancellationToken token)
    {
        var workflows = await Query().AsNoTracking().ToListAsync(token);
        var waiting = await db.ApprovalInstances.AsNoTracking().Where(i => i.State == ApprovalState.InProgress && i.WorkflowId != null)
            .GroupBy(i => i.WorkflowId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, token);
        return workflows.OrderBy(w => w.Type).ThenBy(w => w.MinAmount).Select(w => ToDto(w, waiting.GetValueOrDefault(w.Id))).ToList();
    }

    public async Task<WorkflowDto> SaveAsync(Guid? id, WorkflowRequest request, CancellationToken token)
    {
        var info = ApprovalTypes.Of(request.Type);
        var name = Text.Required(request.Name, "The name", 100);
        var minAmount = info.HasAmount ? request.MinAmount : 0;
        if (minAmount < 0 || decimal.Round(minAmount, 2) != minAmount) throw new RuleException("The amount must be 0 or more, with at most two decimals.");
        var steps = request.Steps ?? [];
        if (steps.Count is < 1 or > MaxSteps) throw new RuleException($"A workflow has 1 to {MaxSteps} steps.");
        for (var i = 0; i < steps.Count; i++) Check(info, steps[i], i + 1);

        ApprovalWorkflow workflow;
        if (id is null)
        {
            if (request.IsActive) await EnsureNoTwinAsync(Guid.Empty, request.Type, minAmount, token);
            workflow = new ApprovalWorkflow { Id = Guid.CreateVersion7(), Type = request.Type };
            db.ApprovalWorkflows.Add(workflow);
        }
        else
        {
            workflow = await Query().FirstOrDefaultAsync(w => w.Id == id, token) ?? throw new NotFoundException("The workflow");
            if (workflow.Type != request.Type) throw new RuleException("The kind of request can't be changed. Add another workflow.");
            await EnsureIdleAsync(workflow.Id, token);
            if (request.IsActive) await EnsureNoTwinAsync(workflow.Id, request.Type, minAmount, token);
            db.ApprovalStepApprovers.RemoveRange(workflow.Steps.SelectMany(s => s.Approvers).ToList());
            db.ApprovalWorkflowSteps.RemoveRange(workflow.Steps.ToList());
        }

        workflow.Name = name; workflow.MinAmount = minAmount; workflow.IsActive = request.IsActive;
        for (var i = 0; i < steps.Count; i++) db.ApprovalWorkflowSteps.Add(ToStep(workflow.Id, i + 1, steps[i]));
        await uow.CommitChangesAsync("", token);
        return await OneAsync(workflow.Id, token);
    }

    public async Task<WorkflowDto> SetActiveAsync(Guid id, bool active, CancellationToken token)
    {
        var workflow = await db.ApprovalWorkflows.FirstOrDefaultAsync(w => w.Id == id, token) ?? throw new NotFoundException("The workflow");
        if (active) await EnsureNoTwinAsync(id, workflow.Type, workflow.MinAmount, token);
        workflow.IsActive = active;
        await uow.CommitChangesAsync("", token);
        return await OneAsync(id, token);
    }

    public async Task DeleteAsync(Guid id, CancellationToken token)
    {
        var workflow = await Query().FirstOrDefaultAsync(w => w.Id == id, token) ?? throw new NotFoundException("The workflow");
        await EnsureIdleAsync(id, token);
        db.ApprovalStepApprovers.RemoveRange(workflow.Steps.SelectMany(s => s.Approvers).ToList());
        db.ApprovalWorkflowSteps.RemoveRange(workflow.Steps.ToList());
        db.ApprovalWorkflows.Remove(workflow);
        await uow.CommitChangesAsync("", token);
    }

    public async Task<ApprovalOptions> GetOptionsAsync(CancellationToken token)
    {
        var members = await directory.GetAsync(token);
        var options = members.Select(m => new ApproverOption(m.UserId, m.Name, ApprovalTypes.All.Where(t => m.Can(t.ApprovePermission)).Select(t => t.Type).ToList()))
            .OrderBy(m => m.Name).ToList();
        var roles = SystemRoleNames.Concat(members.SelectMany(m => m.Roles)).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();
        return new ApprovalOptions(options, roles);
    }

    private static ApprovalWorkflowStep ToStep(Guid workflowId, int order, WorkflowStepDto s)
    {
        var id = Guid.CreateVersion7();
        return new ApprovalWorkflowStep
        {
            Id = id, WorkflowId = workflowId, Order = order, Name = Text.Optional(s.Name, "The step's name", 100) ?? "", MinApprovals = s.MinApprovals,
            NoteRequired = s.NoteRequired, RemindAfterHours = s.RemindAfterHours, RemindRepeatHours = s.RemindAfterHours is null ? null : s.RemindRepeatHours,
            EscalateAfterHours = s.EscalateAfterHours, EscalateToUserId = s.EscalateAfterHours is null ? null : s.EscalateToUserId,
            Approvers = s.Approvers.Select(a => new ApprovalStepApprover
            {
                Id = Guid.CreateVersion7(), StepId = id, Kind = a.Kind,
                RoleName = a.Kind == ApproverKind.Role ? a.RoleName!.Trim() : null,
                UserId = a.Kind == ApproverKind.Person ? a.UserId : null,
                PermissionAction = a.Kind == ApproverKind.Permission ? a.PermissionAction ?? ApprovalTypes.Approve : null,
            }).ToList(),
        };
    }

    private static void Check(ApprovalTypeInfo info, WorkflowStepDto step, int number)
    {
        var label = $"Step {number}";
        if (step.Approvers is not { Count: > 0 }) throw new RuleException($"{label} needs at least one approver.");
        if (step.MinApprovals is < 1 or > 10) throw new RuleException($"{label}: approvals needed must be 1 to 10.");
        foreach (var hours in new[] { step.RemindAfterHours, step.RemindRepeatHours, step.EscalateAfterHours })
            if (hours is < 1 or > MaxHours) throw new RuleException($"{label}: hours must be from 1 to {MaxHours}.");
        if (step.EscalateAfterHours is not null && step.EscalateToUserId is null) throw new RuleException($"{label}: choose who it is escalated to.");
        foreach (var a in step.Approvers)
        {
            if (a.Kind == ApproverKind.Role && string.IsNullOrWhiteSpace(a.RoleName)) throw new RuleException($"{label}: choose the role.");
            if (a.Kind == ApproverKind.Person && a.UserId is null) throw new RuleException($"{label}: choose the person.");
            if (a.Kind == ApproverKind.Permission && a.PermissionAction is { } action && action != ApprovalTypes.Approve
                && !(action == ApprovalTypes.ApproveLarge && info.Type == ApprovalType.Memo))
                throw new RuleException($"{label}: that permission doesn't exist for this kind of request.");
        }
    }

    private async Task EnsureIdleAsync(Guid workflowId, CancellationToken token)
    {
        if (await db.ApprovalInstances.AnyAsync(i => i.WorkflowId == workflowId && i.State == ApprovalState.InProgress, token))
            throw new RuleException("Requests are waiting on this workflow. Switch it off instead, then add a new one.");
    }

    private async Task EnsureNoTwinAsync(Guid id, ApprovalType type, decimal minAmount, CancellationToken token)
    {
        if (await db.ApprovalWorkflows.AnyAsync(w => w.Id != id && w.Type == type && w.IsActive && w.MinAmount == minAmount, token))
            throw new RuleException("Another active workflow already covers this kind of request from that amount.");
    }

    private IQueryable<ApprovalWorkflow> Query() => db.ApprovalWorkflows.Include(w => w.Steps).ThenInclude(s => s.Approvers);

    private async Task<WorkflowDto> OneAsync(Guid id, CancellationToken token) => (await GetAsync(token)).Single(w => w.Id == id);

    private static WorkflowDto ToDto(ApprovalWorkflow w, int waiting) => new(
        w.Id, w.Type, w.Name, w.MinAmount, w.IsActive,
        w.Steps.OrderBy(s => s.Order).Select(s => new WorkflowStepDto(
            s.Name, s.MinApprovals, s.NoteRequired, s.RemindAfterHours, s.RemindRepeatHours, s.EscalateAfterHours, s.EscalateToUserId,
            s.Approvers.Select(a => new ApproverDto(a.Kind, a.RoleName, a.UserId, a.PermissionAction)).ToList())).ToList(),
        waiting);
}
