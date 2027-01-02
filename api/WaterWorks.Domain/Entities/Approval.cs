using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>The kinds of request that go through approval.</summary>
public enum ApprovalType
{
    Memo = 0,
    Discount = 1,
    Connection = 2,
    Disconnection = 3,
    Transfer = 4,
    JobOrder = 5,
}

public enum ApproverKind
{
    Role = 0,
    Person = 1,

    /// <summary>Anyone holding a permission action of the request type (Approve, or ApproveLarge for memos).</summary>
    Permission = 2,
}

public enum ApprovalState
{
    InProgress = 0,
    Approved = 1,
    Declined = 2,
    Cancelled = 3,
}

public enum ApprovalActionKind
{
    Approved = 0,
    Declined = 1,
    Reassigned = 2,
}

/// <summary>Who decides a kind of request, step by step, from <see cref="MinAmount"/> up.</summary>
[Audited]
public class ApprovalWorkflow : BaseEntity
{
    public ApprovalType Type { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal MinAmount { get; set; }
    public bool IsActive { get; set; } = true;
    public virtual List<ApprovalWorkflowStep> Steps { get; set; } = [];
}

[Audited]
public class ApprovalWorkflowStep : BaseEntity
{
    public Guid WorkflowId { get; set; }
    public int Order { get; set; }
    public string Name { get; set; } = string.Empty;
    public int MinApprovals { get; set; } = 1;
    public bool NoteRequired { get; set; }
    public int? RemindAfterHours { get; set; }
    public int? RemindRepeatHours { get; set; }
    public int? EscalateAfterHours { get; set; }
    public Guid? EscalateToUserId { get; set; }
    public virtual List<ApprovalStepApprover> Approvers { get; set; } = [];
}

[Audited]
public class ApprovalStepApprover : BaseEntity
{
    public Guid StepId { get; set; }
    public ApproverKind Kind { get; set; }
    public string? RoleName { get; set; }
    public Guid? UserId { get; set; }

    /// <summary>For <see cref="ApproverKind.Permission"/>: the action, such as Approve or ApproveLarge.</summary>
    public string? PermissionAction { get; set; }
}

/// <summary>One request on its way through approval. Without a workflow it is a single step.</summary>
public class ApprovalInstance : BaseEntity
{
    public ApprovalType Type { get; set; }
    public Guid RequestId { get; set; }
    public Guid? WorkflowId { get; set; }
    public ApprovalState State { get; set; } = ApprovalState.InProgress;
    public int CurrentStep { get; set; } = 1;

    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public decimal? Amount { get; set; }
    public Guid? RequestedByUserId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }

    public DateTime StepEnteredAt { get; set; }
    public int ReminderCount { get; set; }
    public DateTime? LastReminderAt { get; set; }
    public Guid? EscalatedToUserId { get; set; }
    public Guid? ReassignedUserId { get; set; }

    public virtual List<ApprovalAction> Actions { get; set; } = [];
}

public class ApprovalAction : BaseEntity
{
    public Guid InstanceId { get; set; }
    public int Step { get; set; }
    public ApprovalActionKind Kind { get; set; }
    public Guid ActorUserId { get; set; }
    public string ActorName { get; set; } = string.Empty;
    public Guid? OnBehalfOfUserId { get; set; }
    public string? Note { get; set; }

    /// <summary>Decided by an Owner or Admin who was not an approver of the step.</summary>
    public bool IsOverride { get; set; }
}

/// <summary>One approver's decisions handed to someone else for a range of days.</summary>
[Audited]
public class ApprovalDelegation : BaseEntity
{
    public Guid FromUserId { get; set; }
    public string FromName { get; set; } = string.Empty;
    public Guid ToUserId { get; set; }
    public string ToName { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
}
