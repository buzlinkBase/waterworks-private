using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum DisputeStatus { Open = 0, Resolved = 1, Withdrawn = 2 }

/// <summary>
/// A consumer contests a posted bill. While it is open the location's rules may hold the penalty and
/// the disconnection of that bill. A correction itself is still made with a credit or debit memo.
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
    public string RaisedBy { get; set; } = string.Empty;
    public DateTime? ClosedAt { get; set; }
    public string? ClosedBy { get; set; }
    public string? Outcome { get; set; }
}
