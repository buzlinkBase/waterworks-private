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
    DateOnly FromDate, DateOnly? ToDate, decimal InitialReading, decimal? FinalReading, decimal? LastCharge = null, string? UnreadableReason = null);

/// <param name="Search">Part of the description or the reference.</param>
public sealed record LedgerQuery(DateOnly? From = null, DateOnly? To = null, LedgerEntryKind? Kind = null, string? Search = null, int Page = 1, int PageSize = 25);

public sealed record LedgerLine(
    Guid Id, DateOnly EntryDate, string Kind, string Description, string? Reference, decimal Debit, decimal Credit);

/// <summary>Another account of the same owner. <see cref="Balance"/> is null when the caller may not see balances.</summary>
public sealed record ConnectionItem(
    Guid Id, string AccountNo, string Name, string? Address, string ClassificationName, string State, string? MeterNo, decimal? Balance);

/// <summary>The account to link as another connection of the same owner.</summary>
public sealed record LinkConnectionRequest(Guid ConsumerId);

/// <summary>One consumer: the 360 view. The balance, and whether an opening balance was entered, are null when the caller may not see money.</summary>
public sealed record ConsumerDetail(
    Guid Id, string AccountNo, string Name, string? Address, string? ContactNo, string? Email, string? CareOf,
    Guid ClassificationId, string ClassificationName,
    Guid BarangayId, string BarangayName, Guid ZoneId, string ZoneName, Guid RouteId, string RouteName,
    int Sequence, string State, decimal? Latitude, decimal? Longitude, string? Notes,
    IReadOnlyList<MeterHistoryItem> Meters, decimal? Balance, bool? HasOpeningBalance, bool PenaltyExempt = false, decimal? FlatRateAmount = null, bool VatExempt = false,
    IReadOnlyList<ConnectionItem>? Connections = null, bool NoInterruptionEmails = false);

public sealed record ConsumerRequest(
    string? AccountNo, string? Name, string? Address, string? ContactNo, string? Email, string? CareOf,
    Guid ClassificationId, Guid RouteId, int? Sequence, decimal? Latitude, decimal? Longitude, string? Notes, bool PenaltyExempt = false, decimal? FlatRateAmount = null,
    /// <summary>Only read when creating: the meter, last reading and balance an existing customer brings.</summary>
    OpeningEntryRequest? Opening = null, bool VatExempt = false,
    /// <summary>Only read when creating: an account of the same owner, to link the new one to.</summary>
    Guid? ConnectionOfId = null,
    /// <summary>Puts the consumer right after this one of the same route, in place of a <see cref="Sequence"/>.</summary>
    Guid? AfterConsumerId = null,
    /// <summary>No emails about water interruptions. Null: as it is.</summary>
    bool? NoInterruptionEmails = null);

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
public sealed record CorrectInstallationRequest(DateOnly FromDate, decimal InitialReading);
/// <param name="FinalReading">Where the meter stood. Needed for a consumer billed by reading, unless <paramref name="UnreadableReason"/> says why there is none.</param>
public sealed record UnassignMeterRequest(DateOnly ToDate, decimal? FinalReading, bool Defective = false, string? UnreadableReason = null);

/// <summary>What taking the meter off would charge, before it is done.</summary>
public sealed record TakeOffPreview(bool NeedsReading, decimal BilledUpTo, decimal LastReading, decimal Usage, IReadOnlyList<Disconnections.FinalChargeLine> Lines, decimal Amount);

/// <summary>Sets a meter faulty, or back to good (in stock) once it is repaired or was wrongly called faulty.</summary>
public sealed record MeterConditionRequest(bool Defective, string? Reason);

public sealed record MeterConditionItem(Guid Id, DateTime At, string From, string To, string Reason, string By);
