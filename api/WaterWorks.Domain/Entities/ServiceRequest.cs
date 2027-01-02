using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum RequestSource
{
    Phone = 0,
    WalkIn = 1,
    TextMessage = 2,
    SocialMedia = 3,
    FieldStaff = 4,

    /// <summary>A reading that looked wrong.</summary>
    Reading = 5,
}

public enum ServiceRequestStatus
{
    /// <summary>Waiting for the office to decide what to do.</summary>
    Open = 0,

    /// <summary>A job order is out for it.</summary>
    InProgress = 1,
    Resolved = 2,
    Duplicate = 3,

    /// <summary>Closed without a job, with the reason.</summary>
    NoAction = 4,
}

/// <summary>A problem someone reported. Several people may report the same one, so many requests can share a job.</summary>
[Audited]
public class ServiceRequest : BaseEntity
{
    public string RequestNumber { get; set; } = string.Empty;
    public ServiceRequestStatus RequestState { get; set; }
    public RequestSource Source { get; set; }
    public Guid ProblemTypeId { get; set; }
    public virtual ProblemType ProblemType { get; set; } = null!;
    public MaintenancePriority Priority { get; set; }
    public string Description { get; set; } = string.Empty;

    public Guid? ConsumerId { get; set; }
    public virtual Consumer? Consumer { get; set; }
    public Guid? AssetId { get; set; }
    public virtual Asset? Asset { get; set; }
    public Guid? ZoneId { get; set; }
    public virtual Zone? Zone { get; set; }
    public string? Address { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }

    public string ReporterName { get; set; } = string.Empty;
    public string? ReporterContact { get; set; }
    public DateTime ReportedAt { get; set; }
    public string TakenBy { get; set; } = string.Empty;

    /// <summary>When the office first acted on it.</summary>
    public DateTime? AcknowledgedAt { get; set; }
    public string? AcknowledgedBy { get; set; }

    public Guid? JobOrderId { get; set; }
    public virtual JobOrder? JobOrder { get; set; }

    /// <summary>The request this one repeats. A plain id, so the table doesn't point at itself.</summary>
    public Guid? DuplicateOfId { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedBy { get; set; }
    public string? Resolution { get; set; }
}
