using BuzlinkRepository;
using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// A billing month. Locked once its bills are posted: after that, changes are adjustments. Removing an
/// unused one is a real delete, so the same month can be added again.
/// </summary>
[Audited]
public class BillingPeriod : BaseEntity, IDisableSoftDelete
{
    public int Year { get; set; }
    public int Month { get; set; }
    public bool IsLocked { get; set; }
    public DateTime? LockedAt { get; set; }
    public string? LockedBy { get; set; }

    /// <summary>The last time it was reopened, by whom, and why: a locked month is only reopened for a reason.</summary>
    public DateTime? UnlockedAt { get; set; }
    public string? UnlockedBy { get; set; }
    public string? UnlockReason { get; set; }

    /// <summary>How many consumers had no bill when it was locked, why it was locked all the same, and whether their water goes on the next bill.</summary>
    public int UnbilledCount { get; set; }
    public string? UnbilledReason { get; set; }
    public bool CarryUnbilled { get; set; }

    /// <summary>Locked without its water going on a later bill: a reading of this month that has no bill is settled.</summary>
    public bool LeftUnbilled => IsLocked && !CarryUnbilled;

    public virtual ICollection<ReadingSchedule> Schedules { get; set; } = [];

    public string Name => new DateOnly(Year, Month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// When one zone is read, billed, due and cut for one period, and who reads it. The calendar is per zone
/// because zones are read on different days. It goes for good with its period.
/// </summary>
[Audited]
public class ReadingSchedule : BaseEntity, IDisableSoftDelete
{
    public Guid BillingPeriodId { get; set; }
    public virtual BillingPeriod BillingPeriod { get; set; } = null!;
    public Guid ZoneId { get; set; }
    public virtual Zone Zone { get; set; } = null!;

    public string? ReaderName { get; set; }

    public DateOnly ReadingFrom { get; set; }
    public DateOnly ReadingTo { get; set; }
    public DateOnly BillDate { get; set; }
    public DateOnly DueDate { get; set; }

    /// <summary>The day penalties are applied to what is still unpaid.</summary>
    public DateOnly PenaltyDate { get; set; }

    public DateOnly DisconnectionDate { get; set; }
}
