using BuzlinkRepository;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// Every table of Water Works inherits this. One shared database serves every location (tenant): the
/// query filter in the context confines each query to <see cref="TenantId"/>, and the tenant
/// interceptor stamps it on insert. Child rows (bill lines, rate tiers, allocations) carry it too.
/// CreatedAt, UpdatedAt and DeletedAt are filled in on save by the soft-delete interceptor (both are
/// registered in <c>DbOptions.AddWaterWorksInterceptors</c>); deleting a row only sets DeletedAt.
/// </summary>
public abstract class BaseEntity : EntityBase, IEntityTenant, ITimeStamp
{
    public string Status { get; set; } = "Active";
    public Guid TenantId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}
