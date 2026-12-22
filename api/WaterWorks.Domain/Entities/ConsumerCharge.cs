using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// A charge set for one consumer and added to each of their bills: an installment on a connection or a repair, a
/// promissory note. It is billed <see cref="Bills"/> times (or until stopped when that is null). How many times it
/// has been billed is counted from the lines of posted bills, never stored, so making the bills again changes nothing.
/// </summary>
[Audited]
public class ConsumerCharge : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;

    /// <summary>What the line says on the bill, e.g. "Installment: connection fee".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Added to each bill.</summary>
    public decimal Amount { get; set; }

    /// <summary>How many bills carry it. Null: every bill until it is stopped.</summary>
    public int? Bills { get; set; }

    /// <summary>It is added to bills dated on or after this day.</summary>
    public DateOnly StartDate { get; set; }

    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
}
