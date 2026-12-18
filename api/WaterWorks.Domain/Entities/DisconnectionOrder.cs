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

/// <summary>
/// The work order that cuts a consumer's service for unpaid bills and, later, restores it. One order covers both:
/// listing, approval, the cut, the request to reconnect (with its fee) and the reconnection.
/// </summary>
[Audited]
public class DisconnectionOrder : BaseEntity
{
    public string OrderNumber { get; set; } = string.Empty;
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public DisconnectionStatus OrderState { get; set; } = DisconnectionStatus.Pending;

    public string Reason { get; set; } = "Unpaid bills";

    /// <summary>What was overdue when the consumer was put on the list.</summary>
    public decimal AmountDue { get; set; }
    public int OverdueBills { get; set; }
    public string? Notes { get; set; }

    public Guid RequestedByUserId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;

    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }

    public DateOnly? DisconnectedOn { get; set; }
    public string? DisconnectedBy { get; set; }
    public decimal? FinalReading { get; set; }

    public decimal ReconnectionFee { get; set; }
    public Guid? ReconnectionFeeEntryId { get; set; }
    public string? ReconnectionRequestedBy { get; set; }
    public DateOnly? ReconnectedOn { get; set; }
    public string? ReconnectedBy { get; set; }
}
