using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure;

/// <summary>
/// The one sanctioned way to read records of several locations in a single query (an account's
/// dashboards and reports). Every other query is confined to the caller's location by the global
/// filter, and an empty current location means no filter at all, so a cross-location read must name
/// the locations it may reach and never be left open. Read-only (no tracking); project to a DTO.
/// </summary>
public static class TenantScope
{
    public static IQueryable<T> IgnoringTenants<T>(this DbSet<T> set, IReadOnlyCollection<Guid> tenantIds) where T : BaseEntity
    {
        if (tenantIds.Count == 0)
            throw new InvalidOperationException("A cross-location read needs at least one location.");
        if (tenantIds.Contains(Guid.Empty))
            throw new InvalidOperationException("A cross-location read can't include an empty location id.");

        var ids = tenantIds.ToList();
        return set.IgnoreQueryFilters().AsNoTracking().Where(e => e.DeletedAt == null && ids.Contains(e.TenantId));
    }
}
