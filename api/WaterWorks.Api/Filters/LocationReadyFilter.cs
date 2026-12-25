using System.Collections.Concurrent;
using BuzlinkRepository;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Api.Messaging;
using WaterWorks.Infrastructure;

namespace WaterWorks.Api.Filters;

/// <summary>
/// A location nobody set up gets its starting data on its first request, whichever page that comes from: one created
/// before the workers existed, or whose message never arrived. It runs after the product gate. A setup that was
/// started before, even one that failed, is left to the "Set up this location" card.
/// </summary>
public sealed class LocationReadyFilter(LocationReadiness readiness, ITenantProvider tenant) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (tenant.TenantId != Guid.Empty && !context.ActionDescriptor.EndpointMetadata.Any(m => m is IAllowAnonymous))
            await readiness.EnsureAsync(tenant.TenantId);
        await next();
    }
}

/// <summary>Remembers which locations have been looked at, so only the first request of each asks the database.</summary>
public sealed class LocationReadiness(IServiceScopeFactory scopes, LocationInitializer locations, ILogger<LocationReadiness> logger)
{
    private readonly ConcurrentDictionary<Guid, bool> _known = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _gates = new();

    /// <summary>Takes no cancellation: closing the browser must not leave a setup half done. Never fails the request.</summary>
    public async Task EnsureAsync(Guid tenantId)
    {
        if (_known.ContainsKey(tenantId)) return;

        // A page asks several things at once: the first one sets up, the others wait for it.
        var gate = _gates.GetOrAdd(tenantId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            if (_known.ContainsKey(tenantId)) return;
            await using (var scope = scopes.CreateAsyncScope())
            {
                scope.ServiceProvider.GetRequiredService<ITenantProvider>().SetTenantId(tenantId);
                if (!await scope.ServiceProvider.GetRequiredService<WaterWorksContext>().LocationProfiles.AnyAsync())
                {
                    // As the subscription worker: nothing is written for a lapsed plan, or one that could not be read.
                    var plan = await scope.ServiceProvider.GetRequiredService<IEntitlementProvider>().GetAsync(tenantId);
                    if (plan.Status == "Unavailable" || plan.IsReadOnly || plan.IsBlocked) return;
                    await locations.InitializeAsync(tenantId, default);
                }
            }
            _known[tenantId] = true;
        }
        catch (Exception ex) { logger.LogError(ex, "Location {TenantId} was not set up on its first request", tenantId); }
        finally { gate.Release(); }
    }
}
