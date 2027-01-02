using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>Location &gt; Barangay &gt; Zone &gt; Route: the structure every consumer, schedule and report follows.</summary>
[Audited]
public class Barangay : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

/// <summary>A zone of one barangay. The reading and billing schedule is set per zone.</summary>
[Audited]
public class Zone : BaseEntity
{
    public Guid BarangayId { get; set; }
    public virtual Barangay Barangay { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>Its place among the zones of the barangay, in every list, sheet and printed batch.</summary>
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>A reading route of one zone. Consumers are read in their <see cref="Consumer.Sequence"/> order along it.</summary>
[Audited]
public class Route : BaseEntity
{
    public Guid ZoneId { get; set; }
    public virtual Zone Zone { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>Its place among the routes of the zone, in every list, sheet and printed batch.</summary>
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
