using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum PenaltyMethod
{
    /// <summary>A percentage of what is still unpaid of the overdue bill.</summary>
    Percent = 0,

    /// <summary>A fixed amount for each overdue bill.</summary>
    Flat = 1,
}

public enum PenaltyRecurrence
{
    /// <summary>Charged once for each overdue bill.</summary>
    Once = 0,

    /// <summary>Charged again with every bill run for as long as the bill stays unpaid.</summary>
    EveryBill = 1,
}

/// <summary>
/// A late-payment penalty the location charges. There can be several, each with its own name, amount, grace days,
/// window and scope. A bill is overdue once the bill date of the next bill is past its penalty date plus the
/// grace days; the penalty is then a line on that next bill, also when the bill was paid late before it was made.
/// </summary>
[Audited]
public class PenaltyRule : BaseEntity
{
    public const string DefaultLabel = "{name} on bill {bill} ({basis})";

    /// <summary>The words printed on the bill for this penalty, and the name in the setup list.</summary>
    public string Name { get; set; } = "Penalty";

    /// <summary>Where it sits in the list and on the bill, lowest first.</summary>
    public int SortOrder { get; set; }

    /// <summary>
    /// How the bill line reads. Tokens: {name}, {bill} (the overdue bill's number) and {basis} (how it was worked
    /// out). Null: <see cref="DefaultLabel"/>.
    /// </summary>
    public string? LabelTemplate { get; set; }

    /// <summary>Applies only to a bill run on or after this date. Null: from the beginning.</summary>
    public DateOnly? EffectiveFrom { get; set; }

    /// <summary>Applies only to a bill run on or before this date. Null: until changed.</summary>
    public DateOnly? EffectiveTo { get; set; }

    /// <summary>Only consumers of this classification are charged. Null: every consumer.</summary>
    public Guid? ClassificationId { get; set; }
    public virtual Classification? Classification { get; set; }

    /// <summary>The least one penalty line may be, once it is worked out. Null: no floor.</summary>
    public decimal? MinAmount { get; set; }

    /// <summary>The most one penalty line may be. Null: no ceiling.</summary>
    public decimal? MaxAmount { get; set; }

    public bool IsEnabled { get; set; }
    public PenaltyMethod Method { get; set; }

    /// <summary>A percentage (0–100) or an amount, by <see cref="Method"/>.</summary>
    public decimal Value { get; set; }

    /// <summary>Days after the penalty date before the bill counts as overdue.</summary>
    public int GraceDays { get; set; }

    public PenaltyRecurrence Recurrence { get; set; }

    /// <summary>The most all penalties on one bill may add up to, as a percentage of that bill's charge. Null: no cap.</summary>
    public decimal? CapPercent { get; set; }
}
