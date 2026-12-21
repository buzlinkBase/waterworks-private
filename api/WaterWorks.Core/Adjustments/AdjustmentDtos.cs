using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Adjustments;

public sealed record AdjustmentDto(
    Guid Id, Guid ConsumerId, string AccountNo, string ConsumerName, Guid? BillId, string? BillNumber, string Kind, string Category, decimal Amount, string Reason,
    string Status, string? MemoNumber, string RequestedBy, DateTime RequestedAt, string? DecidedBy, DateTime? DecidedAt, string? DecisionReason, DateOnly? EntryDate,
    /// <summary>True when the caller asked for it: they can cancel it but not approve it.</summary>
    bool IsMine, bool RequiresSecondApproval, string? FirstApprovedBy,
    WaterWorks.Core.Approvals.ApprovalInfo? Approval = null);

public sealed record AdjustmentRequest(Guid ConsumerId, Guid? BillId, MemoKind Kind, AdjustmentCategory Category, decimal Amount, string? Reason);
public sealed record AdjustmentDecision(string? Reason);

public sealed record AdjustmentQuery(Guid? ConsumerId = null, string? Search = null, AdjustmentStatus? Status = null, MemoKind? Kind = null, int Page = 1, int PageSize = 25);

/// <summary>A posted bill a memo can be linked to; <see cref="Creditable"/> is what is left to credit against it.</summary>
public sealed record BillOption(Guid Id, string BillNumber, string PeriodName, decimal CurrentCharges, decimal TotalDue, decimal Creditable);
