using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum ReadingStatus
{
    /// <summary>A reading was entered and waits for review.</summary>
    Entered = 0,
    Approved = 1,
    Rejected = 2,
    /// <summary>The meter could not be read this period (see <see cref="Reading.UnreadReason"/>).</summary>
    Unread = 3,
}

public enum ReadingSource
{
    Manual = 0,
    Mobile = 1,
}

/// <summary>Why a reading needs a second look. Several can apply at once.</summary>
[Flags]
public enum ReadingFlags
{
    None = 0,
    /// <summary>Lower than the previous reading: no consumption can be worked out until it is corrected.</summary>
    BelowPrevious = 1,
    Zero = 2,
    /// <summary>Far above what this consumer usually uses.</summary>
    HighConsumption = 4,
}

/// <summary>
/// One meter reading of one consumer for one billing period (one per consumer and period). The previous
/// reading is kept on the row, so the consumption is explained even after the meter is replaced.
/// </summary>
[Audited]
public class Reading : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public Guid BillingPeriodId { get; set; }
    public virtual BillingPeriod BillingPeriod { get; set; } = null!;
    public Guid? MeterAssignmentId { get; set; }
    public virtual MeterAssignment? MeterAssignment { get; set; }

    public decimal PreviousReading { get; set; }
    public decimal? CurrentReading { get; set; }

    /// <summary>Current minus previous; null while unread or below the previous.</summary>
    public decimal? Consumption { get; set; }

    public ReadingStatus ReadingState { get; set; } = ReadingStatus.Entered;
    public ReadingFlags Flags { get; set; }
    public ReadingSource Source { get; set; }

    /// <summary>Set by the phone for the mobile reading app, so a retried upload never stores a reading twice.</summary>
    public Guid? ClientUuid { get; set; }

    public DateOnly? ReadOn { get; set; }
    public string? ReaderName { get; set; }
    public string? Remarks { get; set; }
    public string? UnreadReason { get; set; }

    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? RejectionReason { get; set; }
}
