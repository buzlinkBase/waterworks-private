using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Registry;

public sealed record ConsumerQuery(
    string? Search = null,
    Guid? BarangayId = null,
    Guid? ZoneId = null,
    Guid? RouteId = null,
    Guid? ClassificationId = null,
    ConsumerStatus? State = null,
    int Page = 1,
    int PageSize = 25);

/// <summary>A row of the consumer list. <see cref="Balance"/> is null when the caller may not see balances.</summary>
public sealed record ConsumerListItem(
    Guid Id, string AccountNo, string Name, string? Address, string ClassificationName,
    string BarangayName, string ZoneName, string RouteName, int Sequence, string State,
    string? MeterNo, decimal? Balance);

public sealed record MeterHistoryItem(
    Guid AssignmentId, Guid MeterId, string MeterNo, string? BrandName, string? Size,
    DateOnly FromDate, DateOnly? ToDate, decimal InitialReading, decimal? FinalReading);

public sealed record LedgerLine(
    Guid Id, DateOnly EntryDate, string Kind, string Description, string? Reference, decimal Debit, decimal Credit);

/// <summary>One consumer: the 360 view. Balance and ledger are null when the caller may not see them.</summary>
public sealed record ConsumerDetail(
    Guid Id, string AccountNo, string Name, string? Address, string? ContactNo, string? Email, string? CareOf,
    Guid ClassificationId, string ClassificationName,
    Guid BarangayId, string BarangayName, Guid ZoneId, string ZoneName, Guid RouteId, string RouteName,
    int Sequence, string State, decimal? Latitude, decimal? Longitude, string? Notes,
    IReadOnlyList<MeterHistoryItem> Meters, decimal? Balance, IReadOnlyList<LedgerLine>? Ledger, bool PenaltyExempt = false, decimal? FlatRateAmount = null, bool VatExempt = false);

public sealed record ConsumerRequest(
    string? AccountNo, string? Name, string? Address, string? ContactNo, string? Email, string? CareOf,
    Guid ClassificationId, Guid RouteId, int? Sequence, decimal? Latitude, decimal? Longitude, string? Notes, bool PenaltyExempt = false, decimal? FlatRateAmount = null,
    /// <summary>Only read when creating: the meter, last reading and balance an existing customer brings.</summary>
    OpeningEntryRequest? Opening = null, bool VatExempt = false);

public sealed record OpeningEntryRequest(
    string? MeterNo, Guid? BrandId, string? MeterSize, decimal? LastReading, DateOnly? LastReadingDate, decimal? Balance, DateOnly? BalanceDate);

/// <summary>Positive: the consumer owes it. Negative: the consumer is in credit.</summary>
public sealed record OpeningBalanceRequest(DateOnly Date, decimal Amount, string? Description);

/// <param name="Free">Only meters that can go on a consumer now: not on one, and not faulty.</param>
public sealed record MeterQuery(string? Search = null, MeterStatus? State = null, int Page = 1, int PageSize = 25, bool Free = false);

public sealed record MeterListItem(
    Guid Id, string MeterNo, Guid? BrandId, string? BrandName, string? Size, string State, string? Remarks,
    Guid? ConsumerId, string? ConsumerName, string? ConsumerAccountNo);

public sealed record MeterRequest(string? MeterNo, Guid? BrandId, string? Size, string? Remarks);
public sealed record AssignMeterRequest(Guid MeterId, DateOnly FromDate, decimal InitialReading);
public sealed record UnassignMeterRequest(DateOnly ToDate, decimal? FinalReading, bool Defective = false);

/// <summary>Sets a meter faulty, or back to good (in stock) once it is repaired or was wrongly called faulty.</summary>
public sealed record MeterConditionRequest(bool Defective, string? Reason);

public sealed record MeterConditionItem(Guid Id, DateTime At, string From, string To, string Reason, string By);
