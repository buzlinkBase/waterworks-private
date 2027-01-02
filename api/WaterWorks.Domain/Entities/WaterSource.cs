using BuzlinkRepository;
using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum WaterSourceKind
{
    /// <summary>Water comes into the system here: a well, a spring, a treatment plant or water bought in bulk.</summary>
    Source = 0,
    /// <summary>A meter inside the network, where water the sources already produced enters a zone.</summary>
    ZoneMeter = 1,
}

/// <summary>Where the water put into the network is measured. Only a <see cref="WaterSourceKind.Source"/> adds to what was produced.</summary>
[Audited]
public class WaterSource : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public WaterSourceKind Kind { get; set; }

    /// <summary>The one zone its water goes to. Empty: a source that feeds the whole network. A zone meter always has one.</summary>
    public Guid? ZoneId { get; set; }
    public virtual Zone? Zone { get; set; }

    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>What one source or zone meter measured for one billing month, in m³.</summary>
[Audited]
public class ProductionLog : BaseEntity, IDisableSoftDelete
{
    public Guid WaterSourceId { get; set; }
    public virtual WaterSource WaterSource { get; set; } = null!;
    public Guid BillingPeriodId { get; set; }
    public virtual BillingPeriod BillingPeriod { get; set; } = null!;

    /// <summary>Empty when the volume was typed instead of read, such as after a meter was replaced.</summary>
    public decimal? PreviousReading { get; set; }
    public decimal? CurrentReading { get; set; }
    public decimal Volume { get; set; }
    public DateOnly? ReadOn { get; set; }
    public string? Notes { get; set; }
    public string RecordedBy { get; set; } = string.Empty;
}
