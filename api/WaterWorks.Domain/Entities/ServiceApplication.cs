using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>What a new connection can be charged for (a connection fee, a meter, an inspection) or a deposit held for it. The fee schedule prices it.</summary>
[Audited]
public class FeeType : BaseEntity
{
    public string Code { get; set; } = string.Empty;

    /// <summary>What appears on the application and the consumer's bill.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>A deposit is held for the consumer and given back or applied later; it is not income.</summary>
    public bool IsDeposit { get; set; }

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>A line of the fee schedule: what a fee costs, for every applicant or for one classification.</summary>
[Audited]
public class ConnectionFee : BaseEntity
{
    public Guid FeeTypeId { get; set; }
    public virtual FeeType FeeType { get; set; } = null!;
    public decimal Amount { get; set; }

    /// <summary>Only for applicants of this classification. Null: every classification.</summary>
    public Guid? ClassificationId { get; set; }
    public virtual Classification? Classification { get; set; }

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public enum ApplicationStatus
{
    Applied = 0,
    Inspected = 1,
    Approved = 2,
    Installed = 3,
    Completed = 4,
    Rejected = 5,
    Cancelled = 6,
}

/// <summary>
/// A request for a new water connection: apply, inspect, approve (which creates the account and charges the
/// fees), pay at the counter, install the meter, activate. Billing starts with the next period after activation.
/// </summary>
[Audited]
public class ServiceApplication : BaseEntity
{
    public string ApplicationNumber { get; set; } = string.Empty;
    public ApplicationStatus ApplicationState { get; set; } = ApplicationStatus.Applied;

    public string ApplicantName { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? ContactNo { get; set; }
    public string? Email { get; set; }

    /// <summary>An account the applicant already has. The account made at approval is linked to it as another connection of the same owner.</summary>
    public Guid? ExistingConsumerId { get; set; }
    public virtual Consumer? ExistingConsumer { get; set; }

    public Guid ClassificationId { get; set; }
    public virtual Classification Classification { get; set; } = null!;
    public Guid RouteId { get; set; }
    public virtual Route Route { get; set; } = null!;
    /// <summary>The neighbor the reader walks to just before this connection. The new account is placed after it at approval; empty puts it last.</summary>
    public Guid? AfterConsumerId { get; set; }
    public virtual Consumer? AfterConsumer { get; set; }
    public string? RequestedMeterSize { get; set; }

    /// <summary>The account made at approval is <see cref="Consumer.VatExempt"/>.</summary>
    public bool VatExempt { get; set; }

    public string? Notes { get; set; }

    public Guid RequestedByUserId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;

    // Inspection
    public DateOnly? InspectedOn { get; set; }
    public string? InspectedBy { get; set; }
    public bool? InspectionPassed { get; set; }
    public string? InspectionNotes { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }

    // Decision (approval, or the reason it was turned down)
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }

    /// <summary>The account created at approval; it is an applicant until activation.</summary>
    public Guid? ConsumerId { get; set; }
    public virtual Consumer? Consumer { get; set; }

    // Installation
    public Guid? MeterId { get; set; }
    public DateOnly? InstalledOn { get; set; }
    public decimal? InitialReading { get; set; }
    public string? InstalledBy { get; set; }

    public DateTime? CompletedAt { get; set; }

    public virtual ICollection<ServiceApplicationFee> Fees { get; set; } = [];
}

/// <summary>One fee of an application, copied from the fee schedule when the application is made so later price changes do not alter it.</summary>
public class ServiceApplicationFee : BaseEntity
{
    public Guid ApplicationId { get; set; }
    public virtual ServiceApplication Application { get; set; } = null!;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public bool IsDeposit { get; set; }

    /// <summary>The ledger charge made at approval.</summary>
    public Guid? LedgerEntryId { get; set; }

    /// <summary>The credit memo asked for to waive this fee (an <see cref="Adjustment"/>); the fee is waived once it is approved.</summary>
    public Guid? WaiverAdjustmentId { get; set; }
}
