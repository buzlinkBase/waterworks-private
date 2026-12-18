using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// The closing of a consumer's account: the meter is taken out, any deposit held is applied to what is
/// still owed and the rest is refunded. A closed account is not billed and takes no readings.
/// </summary>
[Audited]
public class AccountClosure : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public DateOnly ClosedOn { get; set; }
    public string Reason { get; set; } = string.Empty;

    /// <summary>The balance owed on the day, before the deposit was applied.</summary>
    public decimal BalanceBefore { get; set; }
    public decimal DepositHeld { get; set; }
    public decimal DepositApplied { get; set; }

    /// <summary>The deposit left after what was owed, handed back to the consumer.</summary>
    public decimal DepositRefunded { get; set; }
    public decimal? FinalReading { get; set; }
    public string ClosedBy { get; set; } = string.Empty;
}
