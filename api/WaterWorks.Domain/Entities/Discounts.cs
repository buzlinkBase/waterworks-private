using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum DiscountMethod
{
    /// <summary>A percentage of the water charge.</summary>
    Percent = 0,

    /// <summary>A fixed amount off the water charge (never more than the charge).</summary>
    Fixed = 1,
}

/// <summary>
/// A kind of discount the location gives (senior citizen, lifeline, a negotiated one). Data, not code: the
/// rate or amount, the most consumption it applies to, and the documents a consumer must show.
/// </summary>
[Audited]
public class DiscountType : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DiscountMethod Method { get; set; }

    /// <summary>A percentage (0–100) or an amount, by <see cref="Method"/>.</summary>
    public decimal Value { get; set; }

    /// <summary>The discount applies only to a bill of at most this many m³. Null: no limit.</summary>
    public decimal? MaxConsumption { get; set; }

    /// <summary>One document per line. All must be on file before an enrollment can be approved.</summary>
    public string? RequiredDocuments { get; set; }

    /// <summary>How long an approval lasts by default, in months (the renewal date).</summary>
    public int ValidityMonths { get; set; } = 12;

    public bool IsActive { get; set; } = true;
}

public enum EnrollmentStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Revoked = 3,
}

/// <summary>
/// A consumer's enrollment in a discount. Billing applies it only while it is approved and the bill date
/// falls between <see cref="ValidFrom"/> and <see cref="ValidTo"/>.
/// </summary>
[Audited]
public class DiscountEnrollment : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public Guid DiscountTypeId { get; set; }
    public virtual DiscountType DiscountType { get; set; } = null!;

    public EnrollmentStatus EnrollmentState { get; set; } = EnrollmentStatus.Pending;

    /// <summary>The documents on file, one per line.</summary>
    public string? DocumentsReceived { get; set; }

    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }

    public string? Notes { get; set; }
    public Guid? RequestedByUserId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;

    public DateTime? DecidedAt { get; set; }
    public string? DecidedBy { get; set; }

    /// <summary>Why it was rejected or revoked.</summary>
    public string? DecisionReason { get; set; }
}
