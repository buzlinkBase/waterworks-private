using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum SurchargeMethod
{
    /// <summary>A fixed amount on every bill.</summary>
    Fixed = 0,

    /// <summary>A percentage of the bill's water charge (or of the water charge after discounts, by <see cref="ChargeBase"/>).</summary>
    Percent = 1,

    /// <summary>An amount for each cubic metre used (a power cost per m³, for example).</summary>
    PerCubicMeter = 2,
}

/// <summary>What a percentage surcharge is a percentage of.</summary>
public enum ChargeBase
{
    /// <summary>The water charge before any discount.</summary>
    Water = 0,

    /// <summary>The water charge after the discounts that apply to the water charge.</summary>
    NetWater = 1,
}

/// <summary>
/// An add-on charge on the bill (a garbage fee, a sewer fee, a maintenance fee), a fixed amount or a percentage of
/// the water charge, for every consumer or only one classification. Locations that have none are billed the water
/// charge alone.
/// </summary>
[Audited]
public class Surcharge : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public SurchargeMethod Method { get; set; }

    /// <summary>An amount, or a percentage (0–100) of the water charge, by <see cref="Method"/>.</summary>
    public decimal Amount { get; set; }

    /// <summary>For a percentage: the least the line may be. Null: no floor.</summary>
    public decimal? MinAmount { get; set; }

    /// <summary>For a percentage: the most the line may be. Null: no ceiling.</summary>
    public decimal? MaxAmount { get; set; }

    /// <summary>For a percentage: what it is taken from.</summary>
    public ChargeBase Base { get; set; } = ChargeBase.Water;

    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public Guid? ClassificationId { get; set; }
    public virtual Classification? Classification { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// The location's VAT: one surcharge every location starts with, charged to every consumer who isn't
    /// <see cref="Consumer.VatExempt"/>. Set by the setup, never by a request, and never limited to a classification.
    /// </summary>
    public bool IsVat { get; set; }
}
