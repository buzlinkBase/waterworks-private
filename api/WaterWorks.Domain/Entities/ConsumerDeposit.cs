using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// A deposit the location already held when it moved into Water Works. It was paid before, so it is on no ledger here:
/// it only says what is held. Deposits of connections made here come from their application instead.
/// </summary>
[Audited]
public class ConsumerDeposit : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;

    /// <summary>What it is for, e.g. "Meter deposit".</summary>
    public string Description { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    /// <summary>When it was paid, if known.</summary>
    public DateOnly? ReceivedOn { get; set; }

    /// <summary>The receipt of the old records.</summary>
    public string? ReceiptNo { get; set; }

    public string? Notes { get; set; }
}
