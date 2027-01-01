using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum TransferKind
{
    /// <summary>The meter moves within the same property. The address and route stay.</summary>
    Relocation = 0,

    /// <summary>The connection moves to another address.</summary>
    NewSite = 1,
}

public enum TransferStatus
{
    ForInspection = 0,
    ForApproval = 1,

    /// <summary>Cleared and its fees charged: waiting for payment and the crew.</summary>
    Approved = 2,

    /// <summary>Moved. The consumer is at the new place.</summary>
    Completed = 3,
    Rejected = 4,
    Cancelled = 5,
}

/// <summary>
/// The move of a consumer's connection to another place. The account stays the same: its number, ledger, bills and
/// deposit. Which steps it goes through and what blocks it are the location's own rules (<c>TransferRules</c>).
/// </summary>
[Audited]
public class ConnectionTransfer : BaseEntity
{
    public string TransferNumber { get; set; } = string.Empty;
    public TransferStatus TransferState { get; set; } = TransferStatus.ForInspection;
    public TransferKind Kind { get; set; }

    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;

    // Where it is moving from: copied when asked for and again when moved, so the old place stays on record.
    public string? FromAddress { get; set; }
    public string FromRouteName { get; set; } = string.Empty;
    public decimal? FromLatitude { get; set; }
    public decimal? FromLongitude { get; set; }

    // Where to
    public string? ToAddress { get; set; }
    public Guid ToRouteId { get; set; }
    public virtual Route ToRoute { get; set; } = null!;
    public decimal? ToLatitude { get; set; }
    public decimal? ToLongitude { get; set; }

    public string Reason { get; set; } = string.Empty;
    public string? AppliedBy { get; set; }

    /// <summary>The first day the consumer wants it moved.</summary>
    public DateOnly? WantedOn { get; set; }

    /// <summary>The documents on file, one a line.</summary>
    public string? Documents { get; set; }

    /// <summary>What the location's rule on unpaid balances counted when it was asked for.</summary>
    public decimal OwedWhenRequested { get; set; }

    /// <summary>Why it may be moved with a balance unpaid. The approver decides on it, so such a transfer always needs approval.</summary>
    public string? UnpaidException { get; set; }

    public bool NeedsApproval { get; set; }
    public Guid RequestedByUserId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;

    // Inspection
    public DateOnly? InspectedOn { get; set; }
    public string? InspectedBy { get; set; }
    public string? InspectionNotes { get; set; }

    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }

    // The move
    public DateOnly? MovedOn { get; set; }
    public string? MovedBy { get; set; }
    public string? MoveNotes { get; set; }

    /// <summary>What the meter showed at the old place.</summary>
    public decimal? MoveReading { get; set; }
    public string? UnreadableReason { get; set; }

    /// <summary>The meter fitted at the new place, when it is another one.</summary>
    public Guid? NewMeterId { get; set; }

    /// <summary>The water used at the old place since the last bill, when it was charged at the move.</summary>
    public decimal? LastUsage { get; set; }
    public decimal? LastCharge { get; set; }
    public string? LastChargeDetail { get; set; }
    public Guid? LastChargeEntryId { get; set; }

    public virtual ICollection<ConnectionTransferCharge> Charges { get; set; } = [];
}

/// <summary>What a transfer costs: the location's standard fee, and materials or permits added for this one.</summary>
public class ConnectionTransferCharge : BaseEntity
{
    public Guid TransferId { get; set; }
    public virtual ConnectionTransfer Transfer { get; set; } = null!;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }

    /// <summary>The fee from the location's rules. Only the lines added by hand can be changed.</summary>
    public bool IsStandard { get; set; }
    public int SortOrder { get; set; }

    /// <summary>The ledger charge made once the transfer is cleared.</summary>
    public Guid? LedgerEntryId { get; set; }
}
