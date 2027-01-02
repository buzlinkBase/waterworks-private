using System.Reflection;
using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;
using Onepunch.MasterData.Contracts;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Setup;

/// <param name="Deleted">Rows deleted, the ones already marked as deleted included.</param>
public sealed record LocationResetResult(int Deleted, LocationStatus Status);

public interface ILocationResetService
{
    /// <summary>Deletes everything the current location has in Water Works and sets it up again as a new one. The API refuses it outside Development unless Development:AllowPurge is on.</summary>
    Task<LocationResetResult> PurgeAndReseedAsync(CancellationToken token);
}

/// <summary>
/// The database is shared by every location, so each delete names the location: another's rows are never touched. All of it
/// is one transaction, so a failure leaves the location as it was. The audit trail is kept.
/// </summary>
public sealed class LocationResetService(IUnitOfWorkService uow, ITenantProvider tenant, ILocationSetupService setup, ILogger<LocationResetService> logger) : ILocationResetService
{
    private static readonly MethodInfo DeleteMethod = typeof(LocationResetService).GetMethod(nameof(DeleteAsync), BindingFlags.NonPublic | BindingFlags.Static)!;
    private readonly WaterWorksContext db = uow.Context;

    public async Task<LocationResetResult> PurgeAndReseedAsync(CancellationToken token)
    {
        var tenantId = tenant.TenantId;
        if (tenantId == Guid.Empty) throw new InvalidOperationException("A reset needs a location (tenant) on the request.");

        var deleted = 0;
        LocationStatus? status = null;
        await uow.InTransactionAsync(async () =>
        {
            // The deletes below pass no interceptor, so Admin's Consumers list is told here.
            var consumers = await db.Consumers.AsNoTracking().ToListAsync(token);

            foreach (var type in DependentsFirst(db.Model))
                deleted += await (Task<int>)DeleteMethod.MakeGenericMethod(type.ClrType).Invoke(null, [db, tenantId, token])!;
            db.ChangeTracker.Clear();

            foreach (var c in consumers)
                db.SharedChanges.Add(SharedRecordInterceptor.Change(new MasterRecordChanged { Record = SharedRecordMap.Of(c)!, Deleted = true, OccurredAtUtc = DateTime.UtcNow }));
            await uow.CommitChangesAsync("", token);

            status = await setup.SetupAsync(token);
            if (status.NeedsSetup) throw new RuleException($"The location could not be set up again, so nothing was deleted: {status.Error}");
        }, token);

        logger.LogWarning("Location {TenantId} was purged ({Deleted} rows) and set up again", tenantId, deleted);
        return new LocationResetResult(deleted, status!);
    }

    /// <summary>Every table with a location, each before the ones it points to. A table added later is included by itself.</summary>
    public static IReadOnlyList<IEntityType> DependentsFirst(IModel model)
    {
        var left = model.GetEntityTypes().Where(t => typeof(IEntityTenant).IsAssignableFrom(t.ClrType)).ToList();
        var order = new List<IEntityType>();
        while (left.Count > 0)
        {
            var free = left.Where(t => !left.Any(other => other != t && other.GetForeignKeys().Any(f => f.PrincipalEntityType == t))).ToList();
            if (free.Count == 0) throw new InvalidOperationException($"These tables point at each other: {string.Join(", ", left.Select(t => t.ClrType.Name))}");
            order.AddRange(free);
            left.RemoveAll(free.Contains);
        }
        return order;
    }

    private static Task<int> DeleteAsync<T>(WaterWorksContext db, Guid tenantId, CancellationToken token) where T : class =>
        db.Set<T>().IgnoreQueryFilters().Where(e => EF.Property<Guid>(e, nameof(IEntityTenant.TenantId)) == tenantId).ExecuteDeleteAsync(token);
}
