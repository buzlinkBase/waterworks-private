using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum DisconnectionStatus
{
    /// <summary>On the list, waiting for someone to approve cutting the service.</summary>
    Pending = 0,

    /// <summary>Approved: the work order is out for the field crew.</summary>
    Approved = 1,

    /// <summary>The service was cut. The consumer is Disconnected.</summary>
    Disconnected = 2,

    /// <summary>Reconnection asked for and its fee charged; waiting for payment and the crew.</summary>
    Reconnecting = 3,

    /// <summary>The service is back on. Closed.</summary>
    Reconnected = 4,

    Rejected = 5,
    Cancelled = 6,
}

public enum DisconnectionReason
{
    UnpaidBills = 0,

    /// <summary>The consumer asked for it (moving out, a house left empty).</summary>
    ConsumerRequest = 1,

    /// <summary>An illegal connection, a tampered meter and the like.</summary>
    Violation = 2,

    /// <summary>Cut before the location used Water Works. The order starts at the reconnection.</summary>
    AlreadyDisconnected = 3,
}

/// <summary>Why a visit did not end in a cut.</summary>
public enum VisitResult
{
    NobodyHome = 0,
    NoAccess = 1,
    Paid = 2,
    Other = 3,
}

/// <summary>
/// The work order that cuts a consumer's service and, later, restores it. One order covers both:
/// listing, approval, the cut, the request to reconnect (with its fee) and the reconnection.
/// </summary>
[Audited]
public class DisconnectionOrder : BaseEntity
{
    public string OrderNumber { get; set; } = string.Empty;
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public DisconnectionStatus OrderState { get; set; } = DisconnectionStatus.Pending;

    public DisconnectionReason ReasonKind { get; set; } = DisconnectionReason.UnpaidBills;

    /// <summary>The reason in words, as it was shown to whoever approved it.</summary>
    public string Reason { get; set; } = "Unpaid bills";

    /// <summary>What was overdue when the consumer was put on the list.</summary>
    public decimal AmountDue { get; set; }
    public int OverdueBills { get; set; }
    public string? Notes { get; set; }

    /// <summary>A consumer's request: who applied (the consumer, or someone for them), and the day they want the service cut. It isn't cut before that.</summary>
    public string? AppliedBy { get; set; }
    public DateOnly? WantedOn { get; set; }

    public Guid RequestedByUserId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;

    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }

    public DateOnly? DisconnectedOn { get; set; }
    public string? DisconnectedBy { get; set; }
    public decimal? FinalReading { get; set; }

    /// <summary>The meter the final reading was taken from. None on orders carried out before the last usage was charged.</summary>
    public Guid? MeterAssignmentId { get; set; }

    /// <summary>Why the meter could not be read at the cut. The usage then goes on the first bill after the reconnection.</summary>
    public string? UnreadableReason { get; set; }

    /// <summary>The water used since the last bill, what it cost, how that was worked out, and its ledger entry.</summary>
    public decimal FinalUsage { get; set; }
    public decimal FinalCharge { get; set; }
    public string? FinalChargeDetail { get; set; }
    public Guid? FinalChargeEntryId { get; set; }

    public decimal ReconnectionFee { get; set; }
    public Guid? ReconnectionFeeEntryId { get; set; }
    public string? ReconnectionRequestedBy { get; set; }
    public DateTime? ReconnectionRequestedAt { get; set; }
    public DateOnly? ReconnectedOn { get; set; }
    public string? ReconnectedBy { get; set; }

    public virtual ICollection<DisconnectionVisit> Visits { get; set; } = [];
}

/// <summary>A visit of the crew that did not end in a cut. The order stays open.</summary>
public class DisconnectionVisit : BaseEntity
{
    public Guid OrderId { get; set; }
    public virtual DisconnectionOrder Order { get; set; } = null!;
    public DateOnly VisitedOn { get; set; }
    public VisitResult Result { get; set; }
    public string? Note { get; set; }
    public string RecordedBy { get; set; } = string.Empty;
}
