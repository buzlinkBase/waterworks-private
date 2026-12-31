using WaterWorks.Core.Approvals;
using WaterWorks.Core.Disconnections;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Transfers;

/// <summary>A line added by hand: materials, a permit, extra pipe.</summary>
public sealed record TransferChargeRequest(string? Description, decimal Amount);
public sealed record TransferChargeDto(Guid Id, string Description, decimal Amount, bool IsStandard, bool Paid);

public sealed record TransferRequest(
    Guid ConsumerId, TransferKind Kind, string? ToAddress, Guid? ToRouteId, decimal? ToLatitude, decimal? ToLongitude, string? Reason, string? AppliedBy = null, DateOnly? WantedOn = null,
    IReadOnlyList<string>? Documents = null, IReadOnlyList<TransferChargeRequest>? Charges = null, string? UnpaidException = null);

/// <param name="Charges">Replaces the lines added by hand. Null leaves them as they are.</param>
public sealed record TransferInspectRequest(bool Passed, string? Notes, DateOnly? InspectedOn = null, decimal? Latitude = null, decimal? Longitude = null, IReadOnlyList<TransferChargeRequest>? Charges = null);

public sealed record TransferDocumentsRequest(IReadOnlyList<string>? Documents);

/// <param name="Reading">What the meter showed at the old place. Needed when its usage is charged now.</param>
/// <param name="NewMeterId">Another meter for the new place. Null: the same one moves.</param>
public sealed record MoveRequest(
    DateOnly? On = null, decimal? Reading = null, string? UnreadableReason = null, Guid? NewMeterId = null, decimal NewMeterReading = 0m, bool OldMeterDefective = false, string? Notes = null);

/// <summary>What the move would do, before it is recorded. <see cref="Blockers"/> is empty when it can go ahead.</summary>
public sealed record MovePreview(
    IReadOnlyList<string> Blockers, string? MeterNo, bool ChargesUsage, decimal BilledUpTo, decimal LastReading, decimal Usage, IReadOnlyList<FinalChargeLine> Lines, decimal Amount);

/// <summary>What the location's rules say of a transfer before it is asked for.</summary>
public sealed record TransferCheck(decimal Owed, decimal Balance, string? Blocker);

/// <summary>Status is ForInspection, ForApproval, Approved, Completed, Rejected or Cancelled. <see cref="Owed"/> and <see cref="ChargesOpen"/> are what still has to be paid before the move.</summary>
public sealed record TransferDto(
    Guid Id, string TransferNumber, string Status, string Kind, Guid ConsumerId, string AccountNo, string ConsumerName, string ConsumerState,
    string? FromAddress, string FromRouteName, string? ToAddress, Guid ToRouteId, string ToRouteName, decimal? ToLatitude, decimal? ToLongitude,
    string Reason, string? AppliedBy, DateOnly? WantedOn, IReadOnlyList<string> Documents, IReadOnlyList<string> MissingDocuments,
    decimal OwedWhenRequested, string? UnpaidException, string RequestedBy, DateTime RequestedAt, bool IsMine,
    DateOnly? InspectedOn, string? InspectedBy, string? InspectionNotes, string? DecidedBy, DateTime? DecidedAt, string? DecisionReason,
    DateOnly? MovedOn, string? MovedBy, string? MoveNotes, decimal? MoveReading, string? UnreadableReason, string? NewMeterNo, decimal? LastUsage, decimal? LastCharge,
    IReadOnlyList<TransferChargeDto> Charges, decimal ChargesTotal, decimal ChargesOpen, decimal Owed, IReadOnlyList<string> Blockers, ApprovalInfo? Approval);

public sealed record TransferQuery(string? Search = null, string? Status = null, Guid? ConsumerId = null, int Page = 1, int PageSize = 25);
