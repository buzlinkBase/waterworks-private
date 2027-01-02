using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Billing;

/// <summary>
/// Splits a bill's stored total, which is negative when an advance is left over, into what there is to pay and what
/// stays in advance. Split per bill before adding up: one consumer's advance never lowers what the others owe.
/// </summary>
public static class BillTotal
{
    public static decimal ToPay(decimal total) => Math.Max(0, total);
    public static decimal AdvanceLeft(decimal total) => Math.Max(0, -total);
}

public sealed record GenerateRequest(Guid BillingPeriodId, BillRunScope Scope, Guid? ScopeId);

/// <summary><see cref="Status"/> is what the bills are: Draft while any is a draft, then Posted, then Released.</summary>
public sealed record RunSummary(
    Guid Id, Guid PeriodId, string PeriodName, BillRunScope Scope, Guid? ScopeId, string ScopeName,
    DateTime GeneratedAt, string Status, int Drafts, int Posted, int Released, int Exceptions,
    decimal TotalCharges, decimal TotalDue, decimal AdvanceLeft = 0);

public sealed record BillQuery(string? Search = null, bool WarningsOnly = false, BillStatus? State = null, int Page = 1, int PageSize = 25);

public sealed record BillListItem(
    Guid Id, string? BillNumber, Guid ConsumerId, string AccountNo, string ConsumerName, string ZoneName, string RouteName,
    decimal PreviousReading, decimal CurrentReading, decimal Consumption,
    decimal CurrentCharges, decimal PreviousBalance, decimal TotalDue, string State, IReadOnlyList<string> Warnings, decimal AdvanceLeft = 0);

public sealed record BillLineDto(BillLineKind Kind, string Description, decimal Quantity, decimal Rate, decimal Amount);

/// <summary>The consumer's bill before this one: what the statement's "previous bill details" show.</summary>
public sealed record PreviousBillInfo(DateOnly BillDate, DateOnly DueDate, DateOnly PeriodFrom, DateOnly PeriodTo, decimal PreviousReading, decimal CurrentReading, decimal Consumption);

public sealed record BillDetail(
    Guid Id, string? BillNumber, string State, string PeriodName, Guid ConsumerId, string AccountNo, string ConsumerName, string? Address,
    string Classification, string BarangayName, string ZoneName, string RouteName, string? MeterNo,
    decimal PreviousReading, decimal CurrentReading, decimal Consumption, DateOnly? ReadOn,
    string RateSetName, DateOnly BillDate, DateOnly DueDate, DateOnly PenaltyDate, DateOnly DisconnectionDate,
    decimal CurrentCharges, decimal PreviousBalance, decimal TotalDue, IReadOnlyList<string> Warnings, IReadOnlyList<BillLineDto> Lines,
    DateOnly PeriodFrom, DateOnly PeriodTo, PreviousBillInfo? Previous, IReadOnlyList<CoveredMonth>? CoveredMonths = null,
    BillRemarks? Remarks = null, string? CareOf = null)
{
    /// <summary>Owed from before this bill. Zero when the consumer held money in advance instead.</summary>
    public decimal UnpaidBefore => Math.Max(0, PreviousBalance);

    /// <summary>Held in advance before this bill: advance payments and credit memos not used by an earlier charge.</summary>
    public decimal AdvanceBefore => Math.Max(0, -PreviousBalance);

    /// <summary>The part of the advance this bill used.</summary>
    public decimal AdvanceApplied => AdvanceBefore - AdvanceLeft;

    /// <summary>What stays in advance for the next bills.</summary>
    public decimal AdvanceLeft => BillTotal.AdvanceLeft(TotalDue);

    /// <summary>What the consumer has to pay: never below zero, however much is held in advance.</summary>
    public decimal AmountToPay => BillTotal.ToPay(TotalDue);
}

/// <summary>An earlier month the bill also charges, because it was never billed. <see cref="Read"/>: it had its own reading.</summary>
public sealed record CoveredMonth(string Name, decimal Usage, bool Read);

/// <param name="BilledWith">The later month whose posted bill caught up on this one.</param>
public sealed record ExceptionDto(Guid ConsumerId, string AccountNo, string ConsumerName, string RouteName, string Kind, string Message, string? BilledWith = null);

public sealed record PostResult(int Posted, decimal TotalCharges, decimal TotalDue);
public sealed record ReleaseResult(int Released);

/// <param name="Reason">Why, for the ledger. Needed once any bill was posted.</param>
public sealed record RemoveRunRequest(string? Reason);

/// <param name="Kept">Bills something was already done on, so they stay, and the run with them.</param>
public sealed record RemoveRunResult(int Removed, bool RunRemoved, IReadOnlyList<KeptBill> Kept);
public sealed record KeptBill(string AccountNo, string ConsumerName, string BillNumber, string Reason);

/// <summary>How far each zone is through the month: schedule, readings, review, bills.</summary>
public sealed record BoardZoneRow(
    Guid ZoneId, string ZoneName, string BarangayName, bool HasSchedule, DateOnly? ReadingFrom, DateOnly? ReadingTo, DateOnly? BillDate,
    int Consumers, int WithMeter, int Read, int Approved, int Flagged, int Unread, int Rejected,
    int Drafts, int Posted, int Released, int Exceptions);

/// <summary>Bills issued in a month: what the Option 2 charge is counted on.</summary>
public sealed record UsageRow(int Year, int Month, string Name, int BillsIssued);
