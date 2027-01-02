using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum MaintenancePriority
{
    Low = 0,
    Normal = 1,
    High = 2,

    /// <summary>Water is lost or unsafe now. Work may start before the cost is approved, when the location allows it.</summary>
    Emergency = 3,
}

/// <summary>What can go wrong, with how soon the location means to act on it and what the crew checks.</summary>
[Audited]
public class ProblemType : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public MaintenancePriority DefaultPriority { get; set; } = MaintenancePriority.Normal;

    /// <summary>Water escapes: its jobs ask for the water lost and are counted in the leak report.</summary>
    public bool IsLeak { get; set; }

    /// <summary>What the crew ticks off, one a line. Copied to each job, so changing it leaves the jobs already made alone.</summary>
    public string? Checklist { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public virtual ICollection<ProblemTypeTarget> Targets { get; set; } = [];
}

/// <summary>How many hours the crew has to start, and to finish, counted from the first report.</summary>
public class ProblemTypeTarget : BaseEntity
{
    public Guid ProblemTypeId { get; set; }
    public virtual ProblemType ProblemType { get; set; } = null!;
    public MaintenancePriority Priority { get; set; }
    public int ResponseHours { get; set; }
    public int RepairHours { get; set; }
}

/// <summary>What materials are counted in: one of the company's shared units (Admin, Shared records).</summary>
[Audited]
public class MaterialUnit : BaseEntity, ISharedRecord
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    [AuditIgnore]
    public DateTime? SharedChangedAt { get; set; }
}

/// <summary>A group of materials: one of the company's shared item categories.</summary>
[Audited]
public class MaterialCategory : BaseEntity, ISharedRecord
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    [AuditIgnore]
    public DateTime? SharedChangedAt { get; set; }
}

/// <summary>
/// A pipe, fitting or part: one of the company's shared items, with what it costs on a job here. A price list only: how many
/// are on hand is not kept.
/// </summary>
[Audited]
public class Material : BaseEntity, ISharedRecord
{
    [AuditIgnore]
    public DateTime? SharedChangedAt { get; set; }

    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid? CategoryId { get; set; }
    public virtual MaterialCategory? Category { get; set; }

    /// <summary>Chosen once, as for every shared item: stock kept in another app is counted in it.</summary>
    public Guid UnitId { get; set; }
    public virtual MaterialUnit Unit { get; set; } = null!;

    /// <summary>Kept here only. 0 until someone sets it, as for an item that came from Admin.</summary>
    public decimal UnitCost { get; set; }
    public bool IsActive { get; set; } = true;
}

[Audited]
public class Crew : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public virtual ICollection<CrewMember> Members { get; set; } = [];
}

/// <summary>Someone in a crew: an employee of the company, or someone who signs in without being one.</summary>
public class CrewMember : BaseEntity
{
    public Guid CrewId { get; set; }
    public virtual Crew Crew { get; set; } = null!;

    /// <summary>The employee in Admin they are. Their name follows the one there.</summary>
    public Guid? EmployeeId { get; set; }

    /// <summary>Who they sign in as, so their crew's jobs show on My jobs. Empty for a worker who doesn't sign in.</summary>
    public Guid? UserId { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>The employee left the company: still listed, no longer offered for work.</summary>
    public bool HasLeft { get; set; }

    /// <summary>When the employee last changed in Admin, so an older message is skipped.</summary>
    [AuditIgnore]
    public DateTime? EmployeeChangedAt { get; set; }
    public bool IsLeader { get; set; }

    /// <summary>What an hour of their work costs, suggested on a job's labor lines.</summary>
    public decimal HourlyRate { get; set; }
}

public enum AssetKind
{
    Source = 0,
    Pump = 1,
    Tank = 2,
    Valve = 3,
    Hydrant = 4,
    Main = 5,
    Treatment = 6,
    Other = 7,
}

public enum AssetCondition
{
    Good = 0,
    Fair = 1,
    Poor = 2,
    OutOfService = 3,
}

/// <summary>
/// A part of the network that is looked after: a pump, a valve, a stretch of main. Its basic details are shared with Admin, so
/// Accounting can link a fixed asset to it.
/// </summary>
[Audited]
public class Asset : BaseEntity, ISharedRecord
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public AssetKind Kind { get; set; }
    public AssetCondition Condition { get; set; }
    public Guid? ZoneId { get; set; }
    public virtual Zone? Zone { get; set; }
    public string? Address { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }

    /// <summary>Size, material and the like, e.g. "4 in PVC".</summary>
    public string? Specification { get; set; }
    public string? Manufacturer { get; set; }
    public string? SerialNo { get; set; }
    public DateOnly? InstalledOn { get; set; }
    public int? LifeYears { get; set; }
    public decimal? Cost { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? SharedChangedAt { get; set; }
}
