using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum ConsumerStatus
{
    Active = 0,
    Disconnected = 1,
    Closed = 2,

    /// <summary>Approved for a connection that is not active yet: fees to pay, meter to install.</summary>
    Applicant = 3,
}

/// <summary>
/// A water consumer (household) of one location. The balance is never stored here: it is the sum of
/// the consumer's ledger. Barangay and zone follow from the route and are kept for fast filtering.
/// </summary>
[Audited]
public class Consumer : BaseEntity, ISharedRecord
{
    [AuditIgnore]
    public DateTime? SharedChangedAt { get; set; }
    public string AccountNo { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? ContactNo { get; set; }
    public string? Email { get; set; }

    /// <summary>Someone who receives the bill on the consumer's behalf.</summary>
    public string? CareOf { get; set; }

    public Guid ClassificationId { get; set; }
    public virtual Classification Classification { get; set; } = null!;

    public Guid RouteId { get; set; }
    public virtual Route Route { get; set; } = null!;
    public Guid ZoneId { get; set; }
    public Guid BarangayId { get; set; }

    /// <summary>Reading order along the route.</summary>
    public int Sequence { get; set; }

    public ConsumerStatus ConsumerState { get; set; } = ConsumerStatus.Active;

    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? Notes { get; set; }

    /// <summary>Never charged late-payment penalties (a flag the location sets).</summary>
    public bool PenaltyExempt { get; set; }

    /// <summary>Never charged the location's VAT (<see cref="Surcharge.IsVat"/>). Everyone else is.</summary>
    public bool VatExempt { get; set; }

    /// <summary>No emails about water interruptions. On until the office turns it off for a consumer who wants them.</summary>
    public bool NoInterruptionEmails { get; set; } = true;

    /// <summary>A consumer without a meter pays this fixed amount every month instead of a metered water charge. Null: metered.</summary>
    public decimal? FlatRateAmount { get; set; }

    /// <summary>
    /// The same on every account of one owner: a consumer is one connection, so an owner with two has two consumers.
    /// Null: not linked to another account. It only groups them; each keeps its own bills, ledger and meter.
    /// </summary>
    public Guid? OwnerGroupId { get; set; }

    public virtual ICollection<MeterAssignment> MeterAssignments { get; set; } = [];
}
