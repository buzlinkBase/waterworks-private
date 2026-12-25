using BuzlinkRepository;
using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum MeterStatus
{
    /// <summary>Working and free: new, repaired, or taken off a consumer in good condition.</summary>
    InStock = 0,
    Installed = 1,

    /// <summary>Came off an account closed before Water Works, so nobody has said where it is. Put it back in stock once it is found.</summary>
    Removed = 2,
    Defective = 3,
}

[Audited]
public class Meter : BaseEntity
{
    public string MeterNo { get; set; } = string.Empty;
    public Guid? BrandId { get; set; }
    public virtual MeterBrand? Brand { get; set; }

    /// <summary>Rates can differ by meter size, e.g. "1/2 in".</summary>
    public string? Size { get; set; }

    public MeterStatus MeterState { get; set; } = MeterStatus.InStock;
    public string? Remarks { get; set; }
}

/// <summary>
/// A meter on a consumer from one date to another (open while <see cref="ToDate"/> is null). The initial
/// reading is where the meter stood when it was connected, so the first bill has a "previous reading".
/// A meter is on one consumer at a time, and a consumer has one meter at a time.
/// </summary>
[Audited]
public class MeterAssignment : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public Guid MeterId { get; set; }
    public virtual Meter Meter { get; set; } = null!;
    public DateOnly FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public decimal InitialReading { get; set; }
    public decimal? FinalReading { get; set; }
}

/// <summary>
/// One change of a meter's condition (marked faulty, or back to good), kept for the audit trail: who, when and why.
/// Append-only: it is never edited or deleted.
/// </summary>
public class MeterConditionLog : BaseEntity, IDisableSoftDelete
{
    public Guid MeterId { get; set; }
    public virtual Meter Meter { get; set; } = null!;
    public MeterStatus FromState { get; set; }
    public MeterStatus ToState { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid? ChangedByUserId { get; set; }
    public string ChangedBy { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; }
}
