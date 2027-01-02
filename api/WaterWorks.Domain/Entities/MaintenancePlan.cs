using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum IntervalUnit
{
    Days = 0,
    Weeks = 1,
    Months = 2,
}

/// <summary>Care that comes back: flushing a line every month, servicing a pump every quarter. Each time it is due it makes a job order.</summary>
[Audited]
public class MaintenancePlan : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid ProblemTypeId { get; set; }
    public virtual ProblemType ProblemType { get; set; } = null!;
    public Guid? AssetId { get; set; }
    public virtual Asset? Asset { get; set; }
    public Guid? ZoneId { get; set; }
    public virtual Zone? Zone { get; set; }
    public Guid? CrewId { get; set; }
    public virtual Crew? Crew { get; set; }

    public int Every { get; set; } = 1;
    public IntervalUnit Unit { get; set; } = IntervalUnit.Months;

    /// <summary>The next date counts from the day the last job was done, instead of the day it was due.</summary>
    public bool FromCompletion { get; set; }

    /// <summary>The day the next job must be done.</summary>
    public DateOnly NextDueOn { get; set; }

    /// <summary>How many days before that the job is made, so it can be scheduled.</summary>
    public int LeadDays { get; set; }

    /// <summary>What the crew ticks off, one a line.</summary>
    public string? Checklist { get; set; }
    public decimal EstimatedCost { get; set; }
    public bool IsActive { get; set; } = true;
}

public enum InterruptionKind
{
    Planned = 0,
    Emergency = 1,
}

public enum InterruptionStatus
{
    Scheduled = 0,
    Ongoing = 1,
    Restored = 2,
    Cancelled = 3,
}

/// <summary>Water off for some zones, for how long and why.</summary>
[Audited]
public class WaterInterruption : BaseEntity
{
    public string InterruptionNumber { get; set; } = string.Empty;
    public InterruptionKind Kind { get; set; }
    public InterruptionStatus InterruptionState { get; set; }
    public string Reason { get; set; } = string.Empty;

    /// <summary>Streets or places, when it is less than the whole zone.</summary>
    public string? Areas { get; set; }
    public string? Advice { get; set; }
    public Guid? JobOrderId { get; set; }
    public virtual JobOrder? JobOrder { get; set; }

    public DateTime StartsAt { get; set; }
    public DateTime ExpectedEndAt { get; set; }
    public DateTime? RestoredAt { get; set; }

    /// <summary>The active consumers of its zones when it was saved, or the number given.</summary>
    public int ConsumersAffected { get; set; }
    public string RecordedBy { get; set; } = string.Empty;
    public string? Notes { get; set; }

    /// <summary>Whether the consumers of its zones are emailed about it.</summary>
    public bool EmailConsumers { get; set; }

    /// <summary>The location's name when it was saved: the emails are sent with nobody signed in to read it from.</summary>
    public string? LocationName { get; set; }

    /// <summary>Goes up with everything consumers should hear: announced, moved, back, cancelled.</summary>
    [AuditIgnore]
    public int EmailRound { get; set; }

    /// <summary>The round everyone has been told of.</summary>
    [AuditIgnore]
    public int EmailedRound { get; set; }
    public virtual ICollection<WaterInterruptionZone> Zones { get; set; } = [];
}

public class WaterInterruptionZone : BaseEntity
{
    public Guid InterruptionId { get; set; }
    public virtual WaterInterruption Interruption { get; set; } = null!;
    public Guid ZoneId { get; set; }
    public virtual Zone Zone { get; set; } = null!;
}

/// <summary>An address told about an interruption, and up to which of its changes (<see cref="WaterInterruption.EmailRound"/>).</summary>
public class InterruptionEmail : BaseEntity
{
    public Guid InterruptionId { get; set; }
    public virtual WaterInterruption Interruption { get; set; } = null!;

    /// <summary>In small letters, so accounts sharing an address get one email.</summary>
    public string Email { get; set; } = string.Empty;
    public int Round { get; set; }

    /// <summary>When the first one was handed over. Null: not yet, so there is nothing to follow up.</summary>
    public DateTime? ToldAt { get; set; }

    /// <summary>Not before this: a server is sending it now, or the last try failed.</summary>
    public DateTime? TryAfter { get; set; }

    /// <summary>Goes up with every save, so two servers never send the same one.</summary>
    public int Version { get; set; }
}
