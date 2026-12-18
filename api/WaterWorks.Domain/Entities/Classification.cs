using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>A consumer class (residential, commercial ...). Rates are set per classification.</summary>
[Audited]
public class Classification : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
