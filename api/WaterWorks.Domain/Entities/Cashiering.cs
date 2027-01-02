using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum CashSessionStatus
{
    Open = 0,
    Closed = 1,
}

/// <summary>
/// A cashier's working period at the counter. Money is received only inside an open session; closing it
/// compares the cash that should be there with what was counted. A closed session is final.
/// </summary>
[Audited]
public class CashSession : BaseEntity
{
    public Guid CashierUserId { get; set; }
    public string CashierName { get; set; } = string.Empty;
    public DateOnly BusinessDate { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    /// <summary>Cash in the drawer when the session opened.</summary>
    public decimal OpeningFloat { get; set; }

    public CashSessionStatus SessionState { get; set; } = CashSessionStatus.Open;

    /// <summary>Set at closing: the float plus cash received, less cash handed back by reversals.</summary>
    public decimal? ExpectedCash { get; set; }
    public decimal? CountedCash { get; set; }
    public decimal? Variance { get; set; }
    public string? Notes { get; set; }
}

public enum PaymentStatus
{
    Posted = 0,
    Reversed = 1,
}

/// <summary>
/// One payment, received at the counter with its official receipt number, or loaded from a payment app's file. The ledger has the matching
/// credit. A payment is never edited or deleted: a mistake is reversed, which writes the opposite entry.
/// A reversal made by mistake is undone the same way, and the payment is Posted again.
/// </summary>
[Audited]
public class Payment : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;

    /// <summary>The session it was received in. None for a payment app's payment: it never was in a drawer.</summary>
    public Guid? CashSessionId { get; set; }
    public virtual CashSession? CashSession { get; set; }

    /// <summary>The upload a payment app's payment came with.</summary>
    public Guid? ImportBatchId { get; set; }
    public Guid ChannelId { get; set; }
    public virtual PaymentChannel Channel { get; set; } = null!;

    /// <summary>The date the payment counts from (today unless the location allows backdating).</summary>
    public DateOnly TransactionDate { get; set; }

    public decimal Amount { get; set; }

    /// <summary>The part of the amount that paid nothing yet owed: kept as credit for the next bills.</summary>
    public decimal AdvanceAmount { get; set; }

    public string ReceiptNumber { get; set; } = string.Empty;

    /// <summary>A check number or the channel's reference.</summary>
    public string? Reference { get; set; }

    public string? PayorName { get; set; }

    /// <summary>Chosen by the screen for each attempt: a retry of the same attempt can never post twice.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    public PaymentStatus PaymentState { get; set; } = PaymentStatus.Posted;
    public string ReceivedBy { get; set; } = string.Empty;

    /// <summary>The cashier who received it, or whoever uploaded it.</summary>
    public Guid? ReceivedByUserId { get; set; }
    public Guid LedgerEntryId { get; set; }

    public DateTime? ReversedAt { get; set; }
    public Guid? ReversedBy { get; set; }

    /// <summary>The session whose drawer the refund came out of.</summary>
    public Guid? ReversedInSessionId { get; set; }
    public string? ReversalReason { get; set; }

    public virtual ICollection<PaymentAllocation> Allocations { get; set; } = [];
}

/// <summary>What a payment paid: one of the consumer's unpaid items (a bill, an opening balance) and how much of it.</summary>
public class PaymentAllocation : BaseEntity
{
    public Guid PaymentId { get; set; }
    public virtual Payment Payment { get; set; } = null!;
    public Guid LedgerEntryId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}
