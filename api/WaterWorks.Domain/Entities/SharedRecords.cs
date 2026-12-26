namespace WaterWorks.Domain.Entities;

/// <summary>A record whose basic fields are shared with the Admin app and the other products (Onepunch.MasterData.Contracts).</summary>
public interface ISharedRecord
{
    Guid Id { get; }

    /// <summary>When a shared field last changed, here or elsewhere, so an older message is skipped.</summary>
    DateTime? SharedChangedAt { get; set; }
}

/// <summary>
/// A change to a shared record, waiting to be sent. Saved together with the change itself, so neither happens without the
/// other, and removed once sent.
/// </summary>
public class SharedChange : BaseEntity
{
    public Guid RecordId { get; set; }
    /// <summary>The message (MasterRecordChanged), as JSON.</summary>
    public string Message { get; set; } = string.Empty;
}
