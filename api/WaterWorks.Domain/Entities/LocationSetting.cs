using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// A rule or option of one location, as data (never a constant): photo on or off, allocation order,
/// estimate limit, backdating days and so on. Regulatory rules are settings too (REQ-NEW-13).
/// </summary>
[Audited]
public class LocationSetting : BaseEntity
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Description { get; set; }
}
