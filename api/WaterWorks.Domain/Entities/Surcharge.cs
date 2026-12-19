using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// A fixed charge added to every bill (a garbage fee, a sewer fee, a maintenance fee), for every consumer or only
/// one classification. Locations that have none are billed the water charge alone.
/// </summary>
[Audited]
public class Surcharge : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public Guid? ClassificationId { get; set; }
    public virtual Classification? Classification { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
