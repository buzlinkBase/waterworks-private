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
/// The location's late-payment rule (one per location). A bill is overdue once the bill date of the next bill is
/// past its penalty date plus the grace days; the penalty is then a line on that next bill.
/// </summary>
[Audited]
public class PenaltyRule : BaseEntity
{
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
