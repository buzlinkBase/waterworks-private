namespace WaterWorks.Core.Applications;

public sealed record FeeDto(Guid Id, string Code, string Name, decimal Amount, bool IsDeposit, Guid? ClassificationId, string? ClassificationName, bool IsActive);
public sealed record FeeRequest(string? Code, string? Name, decimal Amount, bool IsDeposit, Guid? ClassificationId, bool IsActive);

public sealed record ApplicationFeeDto(string Description, decimal Amount, bool IsDeposit, bool Paid);

/// <summary>Status is Applied, Inspected, Approved, Installed, Completed, Rejected or Cancelled. <see cref="FeesPaid"/> is meaningful from Approved.</summary>
public sealed record ApplicationDto(
    Guid Id, string ApplicationNumber, string Status, string ApplicantName, string? Address, string? ContactNo, string? Email,
    Guid ClassificationId, string ClassificationName, Guid RouteId, string RouteName, string? RequestedMeterSize, string? Notes,
    string RequestedBy, DateTime RequestedAt, bool IsMine,
    DateOnly? InspectedOn, string? InspectedBy, bool? InspectionPassed, string? InspectionNotes, decimal? Latitude, decimal? Longitude,
    string? DecidedBy, DateTime? DecidedAt, string? DecisionReason,
    Guid? ConsumerId, string? AccountNo, Guid? MeterId, string? MeterNo, DateOnly? InstalledOn, decimal? InitialReading,
    decimal FeesTotal, decimal DepositTotal, decimal FeesOpen, bool FeesPaid, IReadOnlyList<ApplicationFeeDto> Fees,
    WaterWorks.Core.Approvals.ApprovalInfo? Approval = null);

public sealed record ApplyRequest(string? ApplicantName, string? Address, string? ContactNo, string? Email, Guid ClassificationId, Guid RouteId, string? RequestedMeterSize, string? Notes);
public sealed record InspectRequest(bool Passed, string? Notes, DateOnly? InspectedOn, decimal? Latitude, decimal? Longitude);
public sealed record DecisionRequest(string? Reason);
public sealed record InstallRequest(Guid MeterId, DateOnly? InstalledOn, decimal InitialReading);

public sealed record ApplicationQuery(string? Search = null, string? Status = null, int Page = 1, int PageSize = 25);
