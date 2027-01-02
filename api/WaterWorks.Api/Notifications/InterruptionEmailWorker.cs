using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Core.Maintenance;
using WaterWorks.Infrastructure;

namespace WaterWorks.Api.Notifications;

/// <summary>Every half minute, emails consumers about the water interruptions they haven't been told of yet.</summary>
public sealed class InterruptionEmailWorker(IServiceScopeFactory scopes, ILogger<InterruptionEmailWorker> logger) : BackgroundService
{
    /// <summary>About two a second. The mail provider refuses a burst, and sign-in emails go through the same one.</summary>
    private static readonly TimeSpan Pace = TimeSpan.FromMilliseconds(500);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await SweepAsync(Pace, stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogError(ex, "The water interruption emails sweep failed"); }
        }
    }

    public async Task SweepAsync(TimeSpan pace, CancellationToken token)
    {
        List<Guid> tenants;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // No current location here, so this reads across all of them; only the ids are taken.
            tenants = await scope.ServiceProvider.GetRequiredService<WaterWorksContext>().WaterInterruptions.AsNoTracking()
                .Where(i => i.EmailConsumers && i.EmailRound > i.EmailedRound).Select(i => i.TenantId).Distinct().ToListAsync(token);
        }

        foreach (var id in tenants.Where(t => t != Guid.Empty))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ITenantProvider>().SetTenantId(id);
                // Nothing leaves a location whose plan lapsed, lacks Water Works or could not be read; it waits until that changes.
                var plan = await scope.ServiceProvider.GetRequiredService<IEntitlementProvider>().GetAsync(id, token);
                if (plan.Status == "Unavailable" || plan.IsReadOnly || plan.IsBlocked || !plan.HasFeature(EntitlementKeys.WaterWorksCore)) continue;
                await scope.ServiceProvider.GetRequiredService<IInterruptionEmailService>().SendDueAsync(pace, token);
            }
            catch (Exception ex) when (!token.IsCancellationRequested) { logger.LogError(ex, "Water interruption emails failed for location {TenantId}; they are tried again", id); }
        }
    }
}
