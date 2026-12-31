using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum DisputeStatus { Open = 0, Resolved = 1, Withdrawn = 2 }

/// <summary>
/// A consumer contests a posted bill. While it is open the location's rules may hold the penalty and
/// the disconnection of that bill. A wrong bill is corrected with a credit or debit memo asked for from the
/// dispute: it stays open while the memo waits, and closes when the memo is approved.
/// </summary>
[Audited]
public class BillDispute : BaseEntity
{
    public Guid BillId { get; set; }
    public virtual Bill Bill { get; set; } = null!;
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public string Reason { get; set; } = string.Empty;
    public DisputeStatus DisputeState { get; set; } = DisputeStatus.Open;
    /// <summary>The last memo asked for to settle it. Rejected or cancelled, the dispute is simply still open.</summary>
    public Guid? AdjustmentId { get; set; }
    public virtual Adjustment? Adjustment { get; set; }
    public string RaisedBy { get; set; } = string.Empty;
    public DateTime? ClosedAt { get; set; }
    public string? ClosedBy { get; set; }
    public string? Outcome { get; set; }
}
