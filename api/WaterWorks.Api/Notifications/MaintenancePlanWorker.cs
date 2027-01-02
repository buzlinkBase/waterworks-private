using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Core.Maintenance;
using WaterWorks.Infrastructure;

namespace WaterWorks.Api.Notifications;

/// <summary>Every hour, makes the job orders of the maintenance schedules that are due in each location.</summary>
public sealed class MaintenancePlanWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<MaintenancePlanWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await SweepAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogError(ex, "The maintenance schedules sweep failed"); }
        }
    }

    public async Task SweepAsync(CancellationToken token)
    {
        // The most days a job can be made ahead; each location then works out which ones are due.
        var until = Core.Common.LocalClock.Today(clock).AddDays(90);
        List<Guid> tenants;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // No current location here, so this reads across all of them; only the ids are taken.
            tenants = await scope.ServiceProvider.GetRequiredService<WaterWorksContext>().MaintenancePlans.AsNoTracking()
                .Where(p => p.IsActive && p.NextDueOn <= until).Select(p => p.TenantId).Distinct().ToListAsync(token);
        }

        foreach (var id in tenants.Where(t => t != Guid.Empty))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ITenantProvider>().SetTenantId(id);
                // A location whose plan lapsed or could not be read waits until that changes.
                var plan = await scope.ServiceProvider.GetRequiredService<IEntitlementProvider>().GetAsync(id, token);
                if (plan.Status == "Unavailable" || plan.IsReadOnly || plan.IsBlocked || !plan.HasFeature(EntitlementKeys.WaterWorksCore)) continue;
                await scope.ServiceProvider.GetRequiredService<IMaintenancePlanService>().RunDueAsync(token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested) { logger.LogError(ex, "Maintenance schedules failed for location {TenantId}", id); }
        }
    }
}
