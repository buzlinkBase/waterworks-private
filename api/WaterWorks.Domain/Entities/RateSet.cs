using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>How a consumption is turned into a charge from the tiers of a classification.</summary>
public enum RateMethod
{
    /// <summary>The volume is charged block by block: each tier prices only the cubic metres inside it.</summary>
    Progressive = 0,

    /// <summary>The whole volume is charged at the rate of the tier it falls in (the method in the current system).</summary>
    WholeUsageBracket = 1,
}

/// <summary>How far a rate set reaches. The most specific scope that has a rate for a consumer wins.</summary>
public enum RateScope
{
    Location = 0,
    Barangay = 1,
    Zone = 2,
    Route = 3,
    Consumer = 4,
}

/// <summary>
/// A tariff: the tiers of every classification, for a scope and a span of dates. A new tariff is a new
/// rate set that takes effect on a date; an old one is never rewritten once a bill used it
/// (<see cref="LockedAt"/>), so an old bill can always be explained.
/// </summary>
[Audited]
public class RateSet : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public RateMethod Method { get; set; }
    public RateScope Scope { get; set; } = RateScope.Location;

    /// <summary>The barangay, zone, route or consumer the set is for. Null for the whole location.</summary>
    public Guid? ScopeId { get; set; }

    public DateOnly EffectiveFrom { get; set; }

    /// <summary>The last day it applies, or null while it stays in force.</summary>
    public DateOnly? EffectiveTo { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Set when the first bill uses the set: from then on its tiers and dates are fixed.</summary>
    public DateTime? LockedAt { get; set; }

    public virtual ICollection<RateTier> Tiers { get; set; } = [];
}

/// <summary>
/// One step of a classification's price list. Tiers are ordered by <see cref="UpTo"/>; a tier starts where
/// the one before it ends. The first tier usually holds the minimum charge for the volume it includes
/// (a fixed amount, rate 0), and the last tier has no limit.
/// </summary>
[Audited]
public class RateTier : BaseEntity
{
    public Guid RateSetId { get; set; }
    public virtual RateSet RateSet { get; set; } = null!;
    public Guid ClassificationId { get; set; }
    public virtual Classification Classification { get; set; } = null!;

    /// <summary>The meter size this price list is for, or null for any size. An exact size beats "any".</summary>
    public string? MeterSize { get; set; }

    /// <summary>The highest consumption (cubic metres, inclusive) this tier covers; null for the last tier.</summary>
    public decimal? UpTo { get; set; }

    /// <summary>Price per cubic metre.</summary>
    public decimal Rate { get; set; }

    /// <summary>A flat amount added when the consumption reaches this tier (the minimum charge, for the first).</summary>
    public decimal FixedAmount { get; set; }
}
