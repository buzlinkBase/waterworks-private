namespace WaterWorks.Core.Periods;

/// <param name="CanRemove">Open, and nothing was recorded in it yet: no reading, bill, bill run or water production.</param>
public sealed record PeriodListItem(Guid Id, int Year, int Month, string Name, bool IsLocked, int ScheduledZones, int ActiveZones, bool CanRemove);

public sealed record ScheduleDto(
    Guid Id, Guid ZoneId, string? ReaderName,
    DateOnly ReadingFrom, DateOnly ReadingTo, DateOnly BillDate, DateOnly DueDate, DateOnly PenaltyDate, DateOnly DisconnectionDate);

/// <summary>A zone and its schedule for the period, or null when it has none yet.</summary>
public sealed record ZoneScheduleRow(Guid ZoneId, string ZoneName, string BarangayName, ScheduleDto? Schedule);

public sealed record PeriodDetail(
    Guid Id, int Year, int Month, string Name, bool IsLocked, IReadOnlyList<ZoneScheduleRow> Zones,
    DateTime? LockedAt = null, string? LockedBy = null, DateTime? UnlockedAt = null, string? UnlockedBy = null, string? UnlockReason = null,
    int DraftBills = 0, int UnbilledCount = 0, string? UnbilledReason = null, bool CarryUnbilled = false);

public sealed record ScheduleRequest(
    Guid ZoneId, string? ReaderName,
    DateOnly ReadingFrom, DateOnly ReadingTo, DateOnly BillDate, DateOnly DueDate, DateOnly PenaltyDate, DateOnly DisconnectionDate);

/// <summary>What copying the previous schedules forward did: zones scheduled, and zones that had none to copy.</summary>
public sealed record CopyForwardResult(int Created, IReadOnlyList<string> NeedDates);

/// <summary>Needed when some consumers have no bill for the month: why it is locked all the same, and whether their water goes on the next bill.</summary>
public sealed record LockRequest(string? Reason = null, bool CarryUnbilled = true);

/// <param name="Kind">Why there is no bill: one of the bill run's reasons, or NotMade when nothing stands in the way.</param>
/// <param name="Usage">What their reading of this month shows. Null when there is none.</param>
public sealed record UnbilledConsumer(Guid ConsumerId, string AccountNo, string ConsumerName, string RouteName, string Kind, string Message, decimal? Usage);

/// <param name="CanCarry">The location puts unbilled months on the next bill (Settings, Unbilled months).</param>
public sealed record UnbilledResult(IReadOnlyList<UnbilledConsumer> Consumers, bool CanCarry);

/// <summary>Why a locked month is being reopened. Kept with the period.</summary>
public sealed record UnlockRequest(string? Reason);
