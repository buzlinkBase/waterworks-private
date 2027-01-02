using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Setup;

/// <summary>The text a statement carries besides its figures: under the location's name, under the customer, and at the foot.</summary>
public sealed record BillSettings(string? Header, string? Footer, string? Notice = null);

public interface IBillSettingsService
{
    Task<BillSettings> GetAsync(CancellationToken token);
    Task<BillSettings> SaveAsync(BillSettings settings, CancellationToken token);

    /// <summary>What happens to a month a consumer was not billed for.</summary>
    Task<CatchUpRulesDto> GetCatchUpAsync(CancellationToken token);
    Task<CatchUpRulesDto> SaveCatchUpAsync(CatchUpRulesDto rules, CancellationToken token);
}

/// <summary>
/// The location's name, address and tax numbers come from Admin's company details and are never copied here;
/// only what Admin has no place for (the header, notice and footer lines of the statement) is kept by Water Works.
/// </summary>
public sealed class BillSettingsService(IUnitOfWorkService uow) : IBillSettingsService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<BillSettings> GetAsync(CancellationToken token)
    {
        var profile = await db.LocationProfiles.AsNoTracking().FirstOrDefaultAsync(token);
        var notice = await db.LocationSettings.AsNoTracking().Where(s => s.Key == SettingKeys.BillNotice).Select(s => s.Value).FirstOrDefaultAsync(token);
        return new BillSettings(profile?.BillHeader, profile?.BillFooter, string.IsNullOrWhiteSpace(notice) ? null : notice);
    }

    /// <summary>The lines trimmed, empty ones as null. Too long a text is refused.</summary>
    public static BillSettings Clean(BillSettings settings) =>
        new(Text.Optional(settings.Header, "The header", 500), Text.Optional(settings.Footer, "The footer", 500), Text.Optional(settings.Notice, "The notice", 500));

    public async Task<BillSettings> SaveAsync(BillSettings settings, CancellationToken token)
    {
        var profile = await db.LocationProfiles.FirstOrDefaultAsync(token) ?? throw new RuleException("Set up this location first.");
        (profile.BillHeader, profile.BillFooter, var notice) = Clean(settings);

        var row = await db.LocationSettings.FirstOrDefaultAsync(s => s.Key == SettingKeys.BillNotice, token);
        if (row is null) db.LocationSettings.Add(new LocationSetting { Key = SettingKeys.BillNotice, Value = notice ?? string.Empty, Description = "The lines a statement prints under the customer's details." });
        else row.Value = notice ?? string.Empty;
        await uow.CommitChangesAsync("", token);
        return new BillSettings(profile.BillHeader, profile.BillFooter, notice);
    }

    public Task<CatchUpRulesDto> GetCatchUpAsync(CancellationToken token) => CatchUpRules.ReadAsync(db, token);

    public async Task<CatchUpRulesDto> SaveCatchUpAsync(CatchUpRulesDto rules, CancellationToken token)
    {
        await CatchUpRules.WriteAsync(db, rules, token);
        await uow.CommitChangesAsync("", token);
        return await GetCatchUpAsync(token);
    }
}
