using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Discounts;

public sealed record DiscountTypeDto(
    Guid Id, string Code, string Name, string Method, decimal Value, decimal? MaxConsumption, IReadOnlyList<string> RequiredDocuments, int ValidityMonths, bool IsActive);

public sealed record DiscountTypeRequest(
    string? Code, string? Name, DiscountMethod Method, decimal Value, decimal? MaxConsumption, IReadOnlyList<string>? RequiredDocuments, int ValidityMonths, bool IsActive);

/// <summary>Status is Pending, Approved, Rejected, Revoked, or Expired (approved, but past its renewal date).</summary>
public sealed record EnrollmentDto(
    Guid Id, Guid ConsumerId, string AccountNo, string ConsumerName, Guid DiscountTypeId, string TypeName, string Status,
    IReadOnlyList<string> RequiredDocuments, IReadOnlyList<string> DocumentsReceived, IReadOnlyList<string> MissingDocuments,
    DateOnly? ValidFrom, DateOnly? ValidTo, int? DaysLeft, bool EndsSoon, string? Notes, string RequestedBy, DateTime? DecidedAt, string? DecidedBy, string? DecisionReason,
    WaterWorks.Core.Approvals.ApprovalInfo? Approval = null);

public sealed record EnrollRequest(Guid ConsumerId, Guid DiscountTypeId, IReadOnlyList<string>? DocumentsReceived, string? Notes);
public sealed record DocumentsRequest(IReadOnlyList<string>? Documents);
public sealed record ApproveRequest(DateOnly? ValidFrom, DateOnly? ValidTo, string? Note = null);
public sealed record DecisionRequest(string? Reason);
public sealed record RenewRequest(DateOnly? ValidTo);

public sealed record EnrollmentQuery(Guid? ConsumerId = null, string? Search = null, string? Status = null, bool? EndingSoon = null, int Page = 1, int PageSize = 25);
