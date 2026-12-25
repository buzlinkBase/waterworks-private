using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum MemoKind
{
    /// <summary>The consumer owes less (a correction, a waived penalty, goodwill).</summary>
    Credit = 0,

    /// <summary>The consumer owes more (a charge that was missed).</summary>
    Debit = 1,
}

public enum AdjustmentCategory
{
    BillingError = 0,
    PenaltyWaiver = 1,
    Dispute = 2,
    Goodwill = 3,
    Other = 4,

    /// <summary>A new connection's fees waived for a consumer with an exception; asked for from the application only.</summary>
    ConnectionFeeWaiver = 5,
}

public enum AdjustmentStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3,

    /// <summary>A large memo with its first approval given, waiting for the second.</summary>
    PartlyApproved = 4,
}

/// <summary>
/// A correction to what a consumer owes, as a numbered credit or debit memo. It never edits a bill: once
/// approved (by someone other than the requester) it writes a ledger entry linked by the memo number.
/// </summary>
[Audited]
public class Adjustment : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;

    /// <summary>The bill it corrects, when it is about one.</summary>
    public Guid? BillId { get; set; }
    public virtual Bill? Bill { get; set; }

    public MemoKind Kind { get; set; }
    public AdjustmentCategory Category { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;

    public AdjustmentStatus AdjustmentState { get; set; } = AdjustmentStatus.Pending;

    /// <summary>Taken from the memo series when approved, so a rejected request uses no number.</summary>
    public string? MemoNumber { get; set; }

    public Guid RequestedByUserId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;

    /// <summary>Set when the memo was asked for: its amount reached the location's second-approval amount.</summary>
    public bool RequiresSecondApproval { get; set; }
    public Guid? FirstApprovedByUserId { get; set; }
    public string? FirstApprovedBy { get; set; }
    public DateTime? FirstApprovedAt { get; set; }

    public Guid? DecidedByUserId { get; set; }
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }

    /// <summary>Why it was rejected.</summary>
    public string? DecisionReason { get; set; }

    public DateOnly? EntryDate { get; set; }
    public Guid? LedgerEntryId { get; set; }
}
