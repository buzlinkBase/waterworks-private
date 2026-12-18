namespace WaterWorks.Core.Periods;

public sealed record PeriodListItem(Guid Id, int Year, int Month, string Name, bool IsLocked, int ScheduledZones, int ActiveZones);

public sealed record ScheduleDto(
    Guid Id, Guid ZoneId, string? ReaderName,
    DateOnly ReadingFrom, DateOnly ReadingTo, DateOnly BillDate, DateOnly DueDate, DateOnly PenaltyDate, DateOnly DisconnectionDate);

/// <summary>A zone and its schedule for the period, or null when it has none yet.</summary>
public sealed record ZoneScheduleRow(Guid ZoneId, string ZoneName, string BarangayName, ScheduleDto? Schedule);

public sealed record PeriodDetail(
    Guid Id, int Year, int Month, string Name, bool IsLocked, IReadOnlyList<ZoneScheduleRow> Zones,
    DateTime? LockedAt = null, string? LockedBy = null, DateTime? UnlockedAt = null, string? UnlockedBy = null, string? UnlockReason = null,
    int DraftBills = 0);

public sealed record ScheduleRequest(
    Guid ZoneId, string? ReaderName,
    DateOnly ReadingFrom, DateOnly ReadingTo, DateOnly BillDate, DateOnly DueDate, DateOnly PenaltyDate, DateOnly DisconnectionDate);

/// <summary>What copying the previous schedules forward did: zones scheduled, and zones that had none to copy.</summary>
public sealed record CopyForwardResult(int Created, IReadOnlyList<string> NeedDates);

/// <summary>Why a locked month is being reopened. Kept with the period.</summary>
public sealed record UnlockRequest(string? Reason);
