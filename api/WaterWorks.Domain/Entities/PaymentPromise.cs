using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// A consumer's word that they will pay by a day. Until that day has passed they are not listed for disconnection for
/// unpaid bills. Whether it was kept is worked out from the payments recorded, so it is never set by hand.
/// </summary>
[Audited]
public class PaymentPromise : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;

    /// <summary>The last day to pay. The consumer can be listed again from the day after.</summary>
    public DateOnly PromisedOn { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }

    /// <summary>The local day it was made. Only payments from then on count toward it.</summary>
    public DateOnly RecordedOn { get; set; }
    public string RecordedBy { get; set; } = string.Empty;

    public DateTime? CancelledAt { get; set; }
    public string? CancelledBy { get; set; }
}
