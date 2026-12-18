using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

[Audited]
public class MeterBrand : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}
