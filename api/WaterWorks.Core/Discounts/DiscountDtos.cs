using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Discounts;

public sealed record DiscountTypeDto(
    Guid Id, string Code, string Name, string Method, decimal Value, decimal? MaxConsumption, IReadOnlyList<string> RequiredDocuments, int ValidityMonths, bool IsActive,
    string AppliesTo = "WaterCharge", int SortOrder = 0, bool CanStack = true, decimal? MaxAmountPerBill = null, string? LabelTemplate = null, DateOnly? EffectiveFrom = null, DateOnly? EffectiveTo = null,
    string? LegalBasis = null, bool RequiresIdNumber = false, string ConsumptionRule = "OnlyIfBillAtMost", IReadOnlyList<Guid>? WaivedSurchargeIds = null, bool ExemptsVat = false);

public sealed record DiscountTypeRequest(
    string? Code, string? Name, DiscountMethod Method, decimal Value, decimal? MaxConsumption, IReadOnlyList<string>? RequiredDocuments, int ValidityMonths, bool IsActive,
    DiscountBase AppliesTo = DiscountBase.WaterCharge, int SortOrder = 0, bool CanStack = true, decimal? MaxAmountPerBill = null, string? LabelTemplate = null, DateOnly? EffectiveFrom = null, DateOnly? EffectiveTo = null,
    string? LegalBasis = null, bool RequiresIdNumber = false, DiscountConsumptionRule ConsumptionRule = DiscountConsumptionRule.OnlyIfBillAtMost, IReadOnlyList<Guid>? WaivedSurchargeIds = null, bool ExemptsVat = false);

/// <summary><see cref="VatExempt"/> is what was chosen for this consumer (null: as the discount says), <see cref="NoVat"/> what comes of it. Status is Pending, Approved, Rejected, Revoked, or Expired (approved, but past its renewal date).</summary>
public sealed record EnrollmentDto(
    Guid Id, Guid ConsumerId, string AccountNo, string ConsumerName, Guid DiscountTypeId, string TypeName, string Status,
    IReadOnlyList<string> RequiredDocuments, IReadOnlyList<string> DocumentsReceived, IReadOnlyList<string> MissingDocuments,
    DateOnly? ValidFrom, DateOnly? ValidTo, int? DaysLeft, bool EndsSoon, string? Notes, string RequestedBy, DateTime? DecidedAt, string? DecidedBy, string? DecisionReason,
    WaterWorks.Core.Approvals.ApprovalInfo? Approval = null, string? IdNumber = null, string? BeneficiaryName = null, bool? VatExempt = null, bool NoVat = false);

public sealed record EnrollRequest(Guid ConsumerId, Guid DiscountTypeId, IReadOnlyList<string>? DocumentsReceived, string? Notes, string? IdNumber = null, string? BeneficiaryName = null, bool? VatExempt = null);
/// <summary>The ID number, beneficiary and VAT choice of an enrollment that hasn't been decided yet.</summary>
public sealed record DetailsRequest(string? IdNumber, string? BeneficiaryName, bool? VatExempt = null);
public sealed record DocumentsRequest(IReadOnlyList<string>? Documents);
public sealed record ApproveRequest(DateOnly? ValidFrom, DateOnly? ValidTo, string? Note = null);
public sealed record DecisionRequest(string? Reason);
public sealed record RenewRequest(DateOnly? ValidTo);

public sealed record EnrollmentQuery(Guid? ConsumerId = null, string? Search = null, string? Status = null, bool? EndingSoon = null, int Page = 1, int PageSize = 25);
