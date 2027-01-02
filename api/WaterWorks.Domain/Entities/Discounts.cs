using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum DiscountMethod
{
    /// <summary>A percentage of the water charge.</summary>
    Percent = 0,

    /// <summary>A fixed amount off the water charge (never more than the charge).</summary>
    Fixed = 1,
}

public enum DiscountBase
{
    /// <summary>The water charge only.</summary>
    WaterCharge = 0,

    /// <summary>The water charge and the surcharges on the bill.</summary>
    WaterAndSurcharges = 1,
}

/// <summary>What the "most consumption" of a discount means.</summary>
public enum DiscountConsumptionRule
{
    /// <summary>The discount is given only on a bill of at most that many m³.</summary>
    OnlyIfBillAtMost = 0,

    /// <summary>The discount is taken only on the water charge of the first that many m³; the rest of the water is charged in full.</summary>
    FirstCubicMetersOnly = 1,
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

    /// <summary>How <see cref="MaxConsumption"/> limits the discount.</summary>
    public DiscountConsumptionRule ConsumptionRule { get; set; } = DiscountConsumptionRule.OnlyIfBillAtMost;

    /// <summary>The surcharges a consumer holding this discount is not charged (a garbage fee, for example). Never VAT: that is <see cref="ExemptsVat"/>.</summary>
    public virtual ICollection<DiscountWaiver> Waivers { get; set; } = [];

    /// <summary>A bill that is given this discount is not charged VAT. An enrollment may say otherwise for one consumer.</summary>
    public bool ExemptsVat { get; set; }

    /// <summary>One document per line. All must be on file before an enrollment can be approved.</summary>
    public string? RequiredDocuments { get; set; }

    /// <summary>How long an approval lasts by default, in months (the renewal date).</summary>
    public int ValidityMonths { get; set; } = 12;

    /// <summary>What the percentage or amount is taken from.</summary>
    public DiscountBase AppliesTo { get; set; } = DiscountBase.WaterCharge;

    /// <summary>The order discounts are taken in on one bill, lowest first.</summary>
    public int SortOrder { get; set; }

    /// <summary>False: never combined with another. The consumer gets it alone, or their other discounts, whichever makes the lower bill.</summary>
    public bool CanStack { get; set; } = true;

    /// <summary>The most this discount may take off one bill. Null: no ceiling.</summary>
    public decimal? MaxAmountPerBill { get; set; }

    /// <summary>
    /// How the bill line reads. Tokens: {name}, {code} and {value} (5% or the amount). Null: the name, with the
    /// percentage after it for a percentage discount.
    /// </summary>
    public string? LabelTemplate { get; set; }

    /// <summary>The law or ordinance the discount comes from, for the record (for example "RA 9994"). Free text; not used in billing.</summary>
    public string? LegalBasis { get; set; }

    /// <summary>The applicant's ID number (Senior citizen ID, PWD ID) must be recorded before the enrollment can be approved.</summary>
    public bool RequiresIdNumber { get; set; }

    /// <summary>The type can be given on bills run on or after this date. Null: from the beginning.</summary>
    public DateOnly? EffectiveFrom { get; set; }

    /// <summary>The type can be given on bills run on or before this date. Null: until changed.</summary>
    public DateOnly? EffectiveTo { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>A surcharge that a discount type waives: a consumer who is given the discount is not charged it.</summary>
public class DiscountWaiver : BaseEntity
{
    public Guid DiscountTypeId { get; set; }
    public virtual DiscountType DiscountType { get; set; } = null!;
    public Guid SurchargeId { get; set; }
    public virtual Surcharge Surcharge { get; set; } = null!;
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

    /// <summary>The number on the ID shown (Senior citizen ID, PWD ID). One ID can hold one active enrollment of a type across the location.</summary>
    public string? IdNumber { get; set; }

    /// <summary>Who the discount is for when it isn't the account holder (the senior or person with a disability in the household). Null: the account holder.</summary>
    public string? BeneficiaryName { get; set; }

    /// <summary>Whether VAT is left off while this consumer is given the discount. Null: as the discount type says.</summary>
    public bool? VatExempt { get; set; }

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
