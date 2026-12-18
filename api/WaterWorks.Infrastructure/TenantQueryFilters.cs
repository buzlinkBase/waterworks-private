using System.Linq.Expressions;
using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;

namespace WaterWorks.Infrastructure;

/// <summary>A DbContext whose query filters read the tenant at query time.</summary>
public interface ICurrentTenantContext
{
    Guid CurrentTenantId { get; }
}

/// <summary>
/// Tenant + soft-delete global query filters, as in HRIS (<c>Hrms.Infrastructure.TenantQueryFilters</c>).
/// The filter reads the tenant from the executing context at query time and EF passes it as a SQL
/// parameter, so one compiled model serves every location. An empty current tenant (background jobs,
/// design time) applies no tenant restriction, so a job must always set its tenant explicitly.
/// </summary>
public static class TenantQueryFilters
{
    public static void ApplyTenantAndDateFilters<TContext>(this ModelBuilder modelBuilder, TContext context)
        where TContext : DbContext, ICurrentTenantContext
    {
        var entityTypes = modelBuilder.Model
            .GetEntityTypes()
            .Select(e => e.ClrType)
            .Where(t => typeof(ITimeStamp).IsAssignableFrom(t))
            .ToList();

        var currentTenant = Expression.Property(
            Expression.Constant(context, typeof(TContext)),
            nameof(ICurrentTenantContext.CurrentTenantId));
        var noTenant = Expression.Equal(currentTenant, Expression.Constant(Guid.Empty));

        foreach (var entityType in entityTypes)
        {
            var parameter = Expression.Parameter(entityType, "x");
            var filter = CreateDeletedFilter(entityType, parameter);

            var tenantIdProperty = entityType.GetProperty(nameof(IEntityTenant.TenantId));
            if (tenantIdProperty?.PropertyType == typeof(Guid))
            {
                var sameTenant = Expression.Equal(
                    Expression.Call(
                        typeof(EF), nameof(EF.Property), [typeof(Guid)],
                        parameter, Expression.Constant(nameof(IEntityTenant.TenantId))),
                    currentTenant);
                filter = Expression.AndAlso(filter, Expression.OrElse(noTenant, sameTenant));
            }

            modelBuilder.Entity(entityType).HasQueryFilter(Expression.Lambda(filter, parameter));
        }
    }

    private static Expression CreateDeletedFilter(Type entityType, ParameterExpression parameter)
    {
        var deletedAtProperty = entityType.GetProperty(nameof(ITimeStamp.DeletedAt));
        if (deletedAtProperty?.PropertyType != typeof(DateTime?))
            return Expression.Constant(true);

        return Expression.Equal(
            Expression.Call(
                typeof(EF), nameof(EF.Property), [typeof(DateTime?)],
                parameter, Expression.Constant(nameof(ITimeStamp.DeletedAt))),
            Expression.Constant(null, typeof(DateTime?)));
    }
}
