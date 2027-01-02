using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum EarlyPaymentTiming
{
    /// <summary>Paid in full some days before the bill's due date.</summary>
    BeforeDueDate = 0,

    /// <summary>Paid some months before the bill's due date, from money the consumer paid in advance.</summary>
    MonthsAhead = 1,
}

public enum EarlyPaymentMethod
{
    /// <summary>A percentage of the paid bill's water charge after discounts.</summary>
    Percent = 0,

    /// <summary>A fixed amount for each bill paid early.</summary>
    Flat = 1,
}

/// <summary>
/// An incentive for paying a bill early. The payment that settles the bill in time credits it on the ledger, so the
/// next bill is lower. A bill settled by money paid in advance gets it as a line of the next bill instead. A bill earns one incentive only: where several rules fit, the one that gives the most.
/// </summary>
[Audited]
public class EarlyPaymentRule : BaseEntity
{
    /// <summary>The words printed on the bill, and the name in the setup list.</summary>
    public string Name { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public EarlyPaymentTiming Timing { get; set; }

    /// <summary>How early: days or months before the due date, by <see cref="Timing"/>.</summary>
    public int Lead { get; set; }

    public EarlyPaymentMethod Method { get; set; }

    /// <summary>A percentage (0–100) or an amount, by <see cref="Method"/>.</summary>
    public decimal Value { get; set; }

    /// <summary>The most one paid bill may earn. Null: no ceiling.</summary>
    public decimal? MaxAmount { get; set; }

    /// <summary>Only consumers of this classification get it. Null: every consumer.</summary>
    public Guid? ClassificationId { get; set; }
    public virtual Classification? Classification { get; set; }

    /// <summary>Only bills dated on or after this day can earn it. Always set, so a new rule never rewards old bills by surprise.</summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>Only bills dated on or before this day can earn it. Null: until changed.</summary>
    public DateOnly? EffectiveTo { get; set; }
}
