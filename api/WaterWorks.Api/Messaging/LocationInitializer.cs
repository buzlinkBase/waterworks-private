using BuzlinkRepository;
using WaterWorks.Core.Setup;

namespace WaterWorks.Api.Messaging;

/// <summary>
/// Gives a location its starting data (settings, classifications, water rates, fee types, number series, payment channels, E-VAT, late charge, early payment discount)
/// outside a request: what "Set up this location" does. A location already set up is left as it is.
/// </summary>
public sealed class LocationInitializer(IServiceScopeFactory scopes)
{
    /// <summary>Throws when the setup did not complete, so the message that asked for it is tried again.</summary>
    public async Task InitializeAsync(Guid tenantId, CancellationToken token)
    {
        if (tenantId == Guid.Empty) throw new InvalidOperationException("The message names no location.");

        // A scope per location: everything in it reads and writes for this location only.
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantProvider>().SetTenantId(tenantId);
        var status = await scope.ServiceProvider.GetRequiredService<ILocationSetupService>().SetupAsync(token);
        if (status.State != "Completed")
            throw new InvalidOperationException($"Location {tenantId} is not set up yet ({status.State} at {status.Step}): {status.Error}");
    }
}
