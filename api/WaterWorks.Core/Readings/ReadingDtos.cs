using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Readings;

/// <summary>Who is acting, for "approved by". Supplied by the API from the sign-in; absent for background work.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>A name for receipts and reports: the user's email from the token.</summary>
    string? Name { get; }

    /// <summary>The roles on the token, for workflows that name one.</summary>
    IReadOnlyCollection<string> Roles => [];

    bool IsOwnerOrAdmin => false;

    bool Can(string permission) => true;
}

/// <summary>One consumer of a route, with what is needed to read the meter and what was already read.</summary>
public sealed record SheetRow(
    Guid ConsumerId, string AccountNo, string Name, string? Address, int Sequence,
    string? MeterNo, string? MeterSize, Guid? AssignmentId, bool HasMeter,
    decimal? PreviousReading, decimal? AverageConsumption,
    Guid? ReadingId, decimal? CurrentReading, decimal? Consumption, string State, IReadOnlyList<string> Flags,
    string? Remarks, string? UnreadReason, string? RejectionReason);

public sealed record SheetPeriod(Guid Id, string Name, bool IsLocked);
public sealed record ReadingSheet(SheetPeriod Period, Guid RouteId, string RouteName, IReadOnlyList<SheetRow> Rows);

public sealed record CaptureEntry(Guid ConsumerId, decimal? CurrentReading, DateOnly? ReadOn, string? Remarks, string? UnreadReason, Guid? ClientUuid);
public sealed record CaptureRequest(Guid BillingPeriodId, IReadOnlyList<CaptureEntry> Entries);

/// <summary>What became of one entry: the saved reading, or why it was refused (the others are still saved).</summary>
public sealed record CaptureOutcome(
    Guid ConsumerId, string AccountNo, Guid? ReadingId, string State, decimal? PreviousReading, decimal? CurrentReading,
    decimal? Consumption, IReadOnlyList<string> Flags, string? Error);

public sealed record ReadingQuery(
    Guid? PeriodId = null, Guid? ZoneId = null, Guid? RouteId = null, ReadingStatus? State = null,
    bool FlaggedOnly = false, string? Search = null, int Page = 1, int PageSize = 25);

public sealed record ReadingListItem(
    Guid Id, Guid ConsumerId, string AccountNo, string Name, string ZoneName, string RouteName, string PeriodName,
    decimal PreviousReading, decimal? CurrentReading, decimal? Consumption, string State, IReadOnlyList<string> Flags,
    DateOnly? ReadOn, string? Remarks, string? UnreadReason, string? RejectionReason);

public sealed record ReviewRequest(IReadOnlyList<Guid> ReadingIds, string? Reason);
public sealed record ReviewOutcome(Guid ReadingId, bool Done, string? Error);
