using BuzlinkRepository;
using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum JobOrderKind
{
    /// <summary>Something broke.</summary>
    Corrective = 0,

    /// <summary>Planned care, usually made by a <see cref="MaintenancePlan"/>.</summary>
    Preventive = 1,

    /// <summary>A visit to find out what is wrong.</summary>
    Inspection = 2,
}

public enum JobOrderStatus
{
    ForApproval = 0,

    /// <summary>May be done; nobody has it yet.</summary>
    Ready = 1,
    Assigned = 2,
    InProgress = 3,
    OnHold = 4,

    /// <summary>The crew finished; someone still has to check the work.</summary>
    Done = 5,
    Closed = 6,
    Rejected = 7,
    Cancelled = 8,
}

public enum HoldReason
{
    Materials = 0,
    Weather = 1,
    NoAccess = 2,

    /// <summary>A permit to dig, or another office's clearance.</summary>
    Permit = 3,
    Other = 4,
}

/// <summary>A piece of field work, from the day it is made to the day it is checked and closed.</summary>
[Audited]
public class JobOrder : BaseEntity
{
    public string JobNumber { get; set; } = string.Empty;
    public JobOrderKind Kind { get; set; }
    public JobOrderStatus JobState { get; set; } = JobOrderStatus.Ready;
    public MaintenancePriority Priority { get; set; }
    public Guid ProblemTypeId { get; set; }
    public virtual ProblemType ProblemType { get; set; } = null!;
    public string Description { get; set; } = string.Empty;

    // Where: a consumer's place, an asset, or only an address and a pin.
    public Guid? ConsumerId { get; set; }
    public virtual Consumer? Consumer { get; set; }
    public Guid? AssetId { get; set; }
    public virtual Asset? Asset { get; set; }
    public Guid? ZoneId { get; set; }
    public virtual Zone? Zone { get; set; }
    public string? Address { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? ContactName { get; set; }
    public string? ContactNo { get; set; }

    /// <summary>When the problem was first reported (UTC). The targets count from here.</summary>
    public DateTime ReportedAt { get; set; }
    public DateTime? ResponseDueAt { get; set; }

    /// <summary>Moved back by the time on hold when the location doesn't count it.</summary>
    public DateTime? RepairDueAt { get; set; }

    /// <summary>The job this one follows up. A plain id, so the table doesn't point at itself.</summary>
    public Guid? ParentJobId { get; set; }

    // Made by a schedule
    public Guid? PlanId { get; set; }
    public virtual MaintenancePlan? Plan { get; set; }
    public DateOnly? PlanDueOn { get; set; }

    /// <summary>Dates of the schedule passed over because the job before this one was still open.</summary>
    public int PlanSkipped { get; set; }

    // Cost
    public decimal EstimatedCost { get; set; }
    public decimal ActualCost { get; set; }

    /// <summary>The estimate that was approved. A higher one needs approval again.</summary>
    public decimal? ApprovedCost { get; set; }

    /// <summary>An emergency whose estimate needed approval and started without it.</summary>
    public bool ApprovalSkipped { get; set; }
    public Guid RequestedByUserId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }

    /// <summary>Why it was rejected or cancelled.</summary>
    public string? DecisionReason { get; set; }

    // Who and when
    public Guid? CrewId { get; set; }
    public virtual Crew? Crew { get; set; }
    /// <summary>The technician in the employee list of Admin, when chosen from it.</summary>
    public Guid? TechnicianEmployeeId { get; set; }
    /// <summary>Who the technician signs in as. Empty for an employee who doesn't.</summary>
    public Guid? TechnicianUserId { get; set; }
    /// <summary>Empty when there is no technician.</summary>
    public string? TechnicianName { get; set; }
    public DateOnly? ScheduledOn { get; set; }
    public DateTime? AssignedAt { get; set; }

    // The work
    public DateTime? StartedAt { get; set; }
    public string? StartedBy { get; set; }
    public HoldReason? HoldReason { get; set; }
    public string? HoldNote { get; set; }
    public DateTime? HoldStartedAt { get; set; }

    /// <summary>The location's rule when it was put on hold: this hold doesn't count against the repair target.</summary>
    public bool HoldPauses { get; set; }

    /// <summary>All the time on hold so far, without the hold it is in.</summary>
    public int HoldMinutes { get; set; }
    public DateTime? DoneAt { get; set; }
    public Guid? DoneByUserId { get; set; }
    public string? DoneBy { get; set; }
    public string? Cause { get; set; }
    public string? ActionTaken { get; set; }

    /// <summary>An estimate of the water that escaped, in m³.</summary>
    public decimal? WaterLost { get; set; }

    /// <summary>What producing 1 m³ cost when the work was finished. Copied, so a later change leaves the job alone. Empty when it wasn't set yet.</summary>
    public decimal? WaterUnitCost { get; set; }

    // A meter replaced as part of the work
    public string? OldMeterNo { get; set; }
    public decimal? OldMeterReading { get; set; }
    public string? NewMeterNo { get; set; }
    public decimal? MeterLastCharge { get; set; }

    // The check
    public DateTime? VerifiedAt { get; set; }
    public string? VerifiedBy { get; set; }
    public string? VerificationNote { get; set; }

    /// <summary>How often the check sent it back.</summary>
    public int ReworkCount { get; set; }

    /// <summary>The consumer caused it and pays for it.</summary>
    public bool IsChargeable { get; set; }

    public virtual ICollection<JobOrderTask> Tasks { get; set; } = [];
    public virtual ICollection<JobOrderLine> Lines { get; set; } = [];
    public virtual ICollection<JobOrderEvent> Events { get; set; } = [];
    public virtual ICollection<JobOrderCharge> Charges { get; set; } = [];
    public virtual ICollection<ServiceRequest> Requests { get; set; } = [];
}

/// <summary>One thing the crew ticks off.</summary>
public class JobOrderTask : BaseEntity
{
    public Guid JobOrderId { get; set; }
    public virtual JobOrder JobOrder { get; set; } = null!;
    public string Description { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public DateTime? DoneAt { get; set; }
    public string? DoneBy { get; set; }
}

public enum JobLineKind
{
    Material = 0,

    /// <summary>Counted in hours.</summary>
    Labor = 1,

    /// <summary>Equipment rental, permits, road repair.</summary>
    Other = 2,
}

/// <summary>What a job takes: the planned quantity makes the estimate, the used one the actual cost.</summary>
public class JobOrderLine : BaseEntity
{
    public Guid JobOrderId { get; set; }
    public virtual JobOrder JobOrder { get; set; } = null!;
    public JobLineKind Kind { get; set; }
    public Guid? MaterialId { get; set; }
    public virtual Material? Material { get; set; }

    /// <summary>Who worked, on a labor line, when they sign in.</summary>
    public Guid? WorkerUserId { get; set; }

    /// <summary>The name of the material or worker as it was then, or what the cost is for.</summary>
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;

    /// <summary>Copied, so a later price change leaves the job alone.</summary>
    public decimal UnitCost { get; set; }
    public decimal Planned { get; set; }
    public decimal Used { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>What happened to a job, who did it and when. Append-only.</summary>
public class JobOrderEvent : BaseEntity, IDisableSoftDelete
{
    public Guid JobOrderId { get; set; }
    public virtual JobOrder JobOrder { get; set; } = null!;
    public DateTime At { get; set; }
    public Guid? ByUserId { get; set; }
    public string By { get; set; } = string.Empty;

    /// <summary>In words: "Started", "Put on hold".</summary>
    public string Action { get; set; } = string.Empty;
    public JobOrderStatus? FromState { get; set; }
    public JobOrderStatus ToState { get; set; }
    public string? Note { get; set; }
}

/// <summary>The repair charged to the consumer: at once on the ledger, or a part on each of their next bills.</summary>
[Audited]
public class JobOrderCharge : BaseEntity
{
    public Guid JobOrderId { get; set; }
    public virtual JobOrder JobOrder { get; set; } = null!;
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public string Description { get; set; } = string.Empty;

    /// <summary>All of it. In installments: what the bills add up to.</summary>
    public decimal Amount { get; set; }

    /// <summary>How many bills share it. Null: charged at once.</summary>
    public int? Bills { get; set; }

    /// <summary>The ledger entry, when charged at once.</summary>
    public Guid? LedgerEntryId { get; set; }

    /// <summary>The charge on the consumer's bills, when in installments.</summary>
    public Guid? ConsumerChargeId { get; set; }
    public DateOnly ChargedOn { get; set; }
    public string ChargedBy { get; set; } = string.Empty;
    public DateTime? CancelledAt { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancelReason { get; set; }
}
