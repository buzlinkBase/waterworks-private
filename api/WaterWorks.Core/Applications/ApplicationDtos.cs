namespace WaterWorks.Core.Applications;

public sealed record FeeDto(Guid Id, Guid FeeTypeId, string Code, string Name, decimal Amount, bool IsDeposit, Guid? ClassificationId, string? ClassificationName, bool IsActive);
public sealed record FeeRequest(Guid FeeTypeId, decimal Amount, Guid? ClassificationId, bool IsActive);

/// <summary>One fee of an application. <see cref="Waiver"/> is Pending while a waiver of it waits for approval, Waived once approved.</summary>
public sealed record ApplicationFeeDto(Guid Id, string Description, decimal Amount, bool IsDeposit, bool Paid, string? Waiver);

/// <summary>The latest waiver asked for on an application: a connection fee waiver credit memo, and where it stands.</summary>
public sealed record FeeWaiverDto(
    Guid AdjustmentId, string Status, decimal Amount, string Reason, string? MemoNumber, string RequestedBy, DateTime RequestedAt,
    string? DecidedBy, string? DecisionReason, bool IsMine);

/// <summary>The fees to waive and why; the waiver is a credit memo and goes through the memo approval.</summary>
public sealed record FeeWaiverRequest(IReadOnlyList<Guid> FeeIds, string? Reason);

/// <summary>Status is Applied, Inspected, Approved, Installed, Completed, Rejected or Cancelled. <see cref="FeesPaid"/> is meaningful from Approved.</summary>
public sealed record ApplicationDto(
    Guid Id, string ApplicationNumber, string Status, string ApplicantName, string? Address, string? ContactNo, string? Email,
    Guid ClassificationId, string ClassificationName, Guid RouteId, string RouteName, string? RequestedMeterSize, string? Notes,
    string RequestedBy, DateTime RequestedAt, bool IsMine,
    DateOnly? InspectedOn, string? InspectedBy, bool? InspectionPassed, string? InspectionNotes, decimal? Latitude, decimal? Longitude,
    string? DecidedBy, DateTime? DecidedAt, string? DecisionReason,
    Guid? ConsumerId, string? AccountNo, Guid? MeterId, string? MeterNo, DateOnly? InstalledOn, decimal? InitialReading,
    decimal FeesTotal, decimal DepositTotal, decimal FeesOpen, bool FeesPaid, IReadOnlyList<ApplicationFeeDto> Fees,
    FeeWaiverDto? FeeWaiver = null, WaterWorks.Core.Approvals.ApprovalInfo? Approval = null,
    Guid? ExistingConsumerId = null, string? ExistingAccountNo = null,
    Guid? AfterConsumerId = null, string? AfterConsumerName = null, bool VatExempt = false);

public sealed record ApplyRequest(string? ApplicantName, string? Address, string? ContactNo, string? Email, Guid ClassificationId, Guid RouteId, string? RequestedMeterSize, string? Notes,
    /// <summary>An account the applicant already has: the new one is linked to it at approval.</summary>
    Guid? ExistingConsumerId = null,
    /// <summary>The neighbor on the route the new account is placed after; empty puts it last.</summary>
    Guid? AfterConsumerId = null,
    /// <summary>The new account is not charged VAT.</summary>
    bool VatExempt = false);
/// <param name="Place">Where the inspector puts the connection on the route. Empty keeps what the application says.</param>
public sealed record InspectRequest(bool Passed, string? Notes, DateOnly? InspectedOn, decimal? Latitude, decimal? Longitude, RoutePlace? Place = null);
/// <param name="AfterConsumerId">The neighbor the new account is placed after; empty puts it last.</param>
public sealed record RoutePlace(Guid? AfterConsumerId);
public sealed record DecisionRequest(string? Reason);
public sealed record InstallRequest(Guid MeterId, DateOnly? InstalledOn, decimal InitialReading);

public sealed record ApplicationQuery(string? Search = null, string? Status = null, int Page = 1, int PageSize = 25);
