using WaterWorks.Core.Approvals;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Maintenance;

/// <param name="Id">The line being changed. Null: a new one.</param>
/// <param name="UnitCost">Null on a material: its price in the list.</param>
/// <param name="Planned">Counts while the job is planned. Once work started the plan stays as it was.</param>
/// <param name="Used">Counts once work started.</param>
public sealed record JobLineRequest(Guid? Id, JobLineKind Kind, Guid? MaterialId, Guid? WorkerUserId, string? Description, string? Unit, decimal? UnitCost, decimal Planned, decimal Used = 0m);

/// <param name="Priority">Null: the problem type's own.</param>
/// <param name="Checklist">Null: the problem type's own.</param>
/// <param name="RequestIds">The reports this job answers.</param>
public sealed record JobOrderRequest(
    Guid ProblemTypeId, JobOrderKind Kind, MaintenancePriority? Priority, string? Description, Guid? ConsumerId = null, Guid? AssetId = null, Guid? ZoneId = null, string? Address = null,
    decimal? Latitude = null, decimal? Longitude = null, string? ContactName = null, string? ContactNo = null, DateTimeOffset? ReportedAt = null, Guid? ParentJobId = null,
    IReadOnlyList<string>? Checklist = null, IReadOnlyList<JobLineRequest>? Lines = null, Guid? CrewId = null, Guid? TechnicianUserId = null, DateOnly? ScheduledOn = null, IReadOnlyList<Guid>? RequestIds = null, bool IsChargeable = false, Guid? TechnicianEmployeeId = null);

public sealed record JobLinesRequest(IReadOnlyList<JobLineRequest>? Lines);
public sealed record AssignRequest(Guid? CrewId, Guid? TechnicianUserId, DateOnly? ScheduledOn, string? Note = null, Guid? TechnicianEmployeeId = null);

/// <param name="At">When it happened. Null: now. The office may record later what the crew wrote on paper.</param>
public sealed record StepRequest(DateTimeOffset? At = null, string? Note = null);
public sealed record HoldRequest(HoldReason Reason, string? Note, DateTimeOffset? At = null);

/// <param name="NewMeterId">A meter fitted in place of the consumer's.</param>
/// <param name="Lines">What was used, as when it is recorded on its own. Null leaves it as it is.</param>
/// <param name="OldReading">What the old meter showed. Needed, or <paramref name="UnreadableReason"/>, when it is replaced.</param>
public sealed record FinishRequest(string? Cause, string? ActionTaken, decimal? WaterLost = null, DateTimeOffset? At = null, bool? IsChargeable = null, AssetCondition? AssetCondition = null,
    Guid? NewMeterId = null, decimal NewMeterReading = 0m, decimal? OldReading = null, string? UnreadableReason = null, bool OldMeterDefective = true, IReadOnlyList<JobLineRequest>? Lines = null);

public sealed record VerifyRequest(bool Passed, string? Note);

/// <param name="Bills">Null: all at once. Otherwise how many bills share it.</param>
public sealed record ChargeRequest(decimal Amount, string? Description, int? Bills = null);

public sealed record JobTaskDto(Guid Id, string Description, DateTime? DoneAt, string? DoneBy);
public sealed record JobLineDto(Guid Id, JobLineKind Kind, Guid? MaterialId, Guid? WorkerUserId, string Description, string Unit, decimal UnitCost, decimal Planned, decimal Used, decimal PlannedCost, decimal UsedCost);
/// <summary>Someone on the job. Without hours when none were recorded for them.</summary>
public sealed record JobPersonDto(string Name, string Role, decimal? Hours, decimal? Rate, decimal? Cost);
public sealed record JobEventDto(Guid Id, DateTime At, string By, string Action, string? FromState, string ToState, string? Note);

/// <param name="Unpaid">Still owed of a charge made at once. Null for installments, which are paid with the bills.</param>
/// <param name="Billed">How many bills have carried an installment so far.</param>
public sealed record JobChargeDto(Guid Id, decimal Amount, string Description, int? Bills, int Billed, decimal? Unpaid, DateOnly ChargedOn, string ChargedBy, DateTime? CancelledAt, string? CancelledBy, string? CancelReason);
public sealed record JobRequestDto(Guid Id, string RequestNumber, string Status, string ReporterName, string? ReporterContact, DateTime ReportedAt, string Description);
public sealed record RelatedJob(Guid Id, string JobNumber, string Status);

public sealed record JobOrderDto(
    Guid Id, string JobNumber, JobOrderKind Kind, JobOrderStatus Status, MaintenancePriority Priority, Guid ProblemTypeId, string ProblemType, bool IsLeak, string Description,
    Guid? ConsumerId, string? AccountNo, string? ConsumerName, Guid? AssetId, string? AssetCode, string? AssetName, Guid? ZoneId, string? ZoneName, string? Address, decimal? Latitude, decimal? Longitude, string? ContactName, string? ContactNo,
    DateTime ReportedAt, DateTime? ResponseDueAt, DateTime? RepairDueAt, Timeliness Response, Timeliness Repair,
    Guid? CrewId, string? CrewName, Guid? TechnicianEmployeeId, Guid? TechnicianUserId, string? TechnicianName, DateOnly? ScheduledOn, DateTime? AssignedAt, DateTime? StartedAt, HoldReason? HoldReason, string? HoldNote, DateTime? HoldStartedAt, decimal HoldHours,
    DateTime? DoneAt, DateTime? VerifiedAt, int ReworkCount, decimal EstimatedCost, decimal ActualCost, bool ApprovalSkipped, bool IsChargeable, Guid? PlanId, string? PlanName, DateOnly? PlanDueOn, int Requests, string RequestedBy, DateTime RequestedAt);

/// <param name="People">Who worked, from the labor recorded. While there is none, who the job was given to.</param>
/// <param name="WaterCost">What the lost water cost to produce.</param>
public sealed record JobOrderDetail(
    JobOrderDto Job, decimal? WorkHours, decimal? RepairHours, string? StartedBy, string? DoneBy, string? Cause, string? ActionTaken, decimal? WaterLost,
    string? OldMeterNo, decimal? OldMeterReading, string? NewMeterNo, decimal? MeterLastCharge, string? VerifiedBy, string? VerificationNote, decimal? ApprovedCost, string? DecidedBy, DateTime? DecidedAt, string? DecisionReason, bool CanVerify,
    string? MeterNo, RelatedJob? Parent, IReadOnlyList<RelatedJob> FollowUps, IReadOnlyList<JobTaskDto> Tasks, IReadOnlyList<JobLineDto> Lines, IReadOnlyList<JobEventDto> Events, IReadOnlyList<JobChargeDto> Charges, IReadOnlyList<JobRequestDto> Requests, ApprovalInfo? Approval,
    IReadOnlyList<JobPersonDto> People, decimal? WaterUnitCost, decimal? WaterCost);

/// <param name="Status">A status, "Open" for every unfinished one, or empty for all.</param>
/// <param name="Late">Only the ones past a target.</param>
/// <param name="Mine">Only the ones given to the caller or to a crew they are in.</param>
public sealed record JobOrderQuery(
    string? Search = null, string? Status = null, MaintenancePriority? Priority = null, JobOrderKind? Kind = null, Guid? ProblemTypeId = null, Guid? CrewId = null, Guid? ZoneId = null, Guid? ConsumerId = null, Guid? AssetId = null,
    DateOnly? ScheduledOn = null, bool Late = false, bool Unassigned = false, bool Mine = false, int Page = 1, int PageSize = 25);

/// <summary>What waits on the field work right now.</summary>
public sealed record MaintenanceCounts(int NewRequests, int Open, int Late, int Emergencies, int Unassigned, int OnHold, int ToVerify, int ForApproval, int Interruptions);
