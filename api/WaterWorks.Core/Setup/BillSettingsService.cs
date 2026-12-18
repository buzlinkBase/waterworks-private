using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Setup;

/// <summary>The text a bill carries besides its figures: under the location's name, and at the foot.</summary>
public sealed record BillSettings(string? Header, string? Footer);

public interface IBillSettingsService
{
    Task<BillSettings> GetAsync(CancellationToken token);
    Task<BillSettings> SaveAsync(BillSettings settings, CancellationToken token);
}

/// <summary>
/// The location's name, address and tax numbers come from Admin's company details and are never copied here;
/// only what Admin has no place for (the bill's header and footer lines) is kept by Water Works.
/// </summary>
public sealed class BillSettingsService(WaterWorksContext db) : IBillSettingsService
{
    public async Task<BillSettings> GetAsync(CancellationToken token)
    {
        var profile = await db.LocationProfiles.AsNoTracking().FirstOrDefaultAsync(token);
        return new BillSettings(profile?.BillHeader, profile?.BillFooter);
    }

    public async Task<BillSettings> SaveAsync(BillSettings settings, CancellationToken token)
    {
        var profile = await db.LocationProfiles.FirstOrDefaultAsync(token) ?? throw new RuleException("Set up this location first.");
        profile.BillHeader = Text.Optional(settings.Header, "The header", 500);
        profile.BillFooter = Text.Optional(settings.Footer, "The footer", 500);
        await db.SaveChangesAsync(token);
        return new BillSettings(profile.BillHeader, profile.BillFooter);
    }
}
