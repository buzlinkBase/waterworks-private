using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Api.Messaging;

/// <summary>
/// On start, gives the locations already set up the starting data a new release added, so nobody is asked to set
/// up theirs again. It needs no broker. A location never set up is left to its message or its button.
/// </summary>
public sealed class LocationCatchUpWorker(IServiceScopeFactory scopes, LocationInitializer locations, ILogger<LocationCatchUpWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            List<Guid> behind;
            await using (var scope = scopes.CreateAsyncScope())
            {
                // No current location here, so this reads across all of them; only the ids are taken.
                behind = await scope.ServiceProvider.GetRequiredService<WaterWorksContext>().LocationProfiles.AsNoTracking()
                    .Where(p => p.SetupState == LocationSetupState.Completed && p.SeedVersion < SeedDefaults.Version).Select(p => p.TenantId).ToListAsync(stoppingToken);
            }

            foreach (var id in behind.Where(t => t != Guid.Empty))
            {
                try { await locations.InitializeAsync(id, stoppingToken); }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogError(ex, "Location {TenantId} did not get this release's starting data", id); }
            }
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogError(ex, "The locations behind this release could not be read"); }
    }
}
