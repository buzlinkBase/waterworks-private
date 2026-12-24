using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Setup;

/// <param name="Key">Stable name the screen maps to a page.</param>
/// <param name="Required">Billing can't start without it; the rest are rules a location may choose to use.</param>
public sealed record ChecklistItem(string Key, string Title, bool Done, int Count, bool Required);

public interface ISetupChecklistService
{
    Task<IReadOnlyList<ChecklistItem>> GetAsync(CancellationToken token);
}

/// <summary>What a location has set up so far, counted from its own data, so the Home page can show what is left.</summary>
public sealed class SetupChecklistService(IUnitOfWorkService uow) : ISetupChecklistService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<ChecklistItem>> GetAsync(CancellationToken token)
    {
        var routes = await db.Routes.AsNoTracking().CountAsync(token);
        var consumers = await db.Consumers.AsNoTracking().CountAsync(token);
        var rates = await db.RateSets.AsNoTracking().CountAsync(token);
        var periods = await db.BillingPeriods.AsNoTracking().CountAsync(token);
        var discounts = await db.DiscountTypes.AsNoTracking().CountAsync(d => d.IsActive, token);
        var surcharges = await db.Surcharges.AsNoTracking().CountAsync(s => s.IsActive, token);
        var fees = await db.ConnectionFees.AsNoTracking().CountAsync(token);
        var penalty = await db.PenaltyRules.AsNoTracking().CountAsync(r => r.IsEnabled, token);
        var charges = penalty + discounts + surcharges;
        var rules = await db.LocationSettings.AsNoTracking().CountAsync(s =>
            (s.Key == SettingKeys.ReconnectionFee || s.Key == SettingKeys.DisconnectionMinAmount) && s.Value != "0", token);

        return
        [
            new("structure", "Barangays, zones and routes", routes > 0, routes, true),
            new("consumers", "Consumers", consumers > 0, consumers, true),
            new("rates", "Water rates", rates > 0, rates, true),
            new("periods", "Billing periods", periods > 0, periods, true),
            new("charges", "Charges: surcharges, penalties and discount types", charges > 0, charges, false),
            new("fees", "Connection fees and deposits", fees > 0, fees, false),
            new("disconnection", "Disconnection and reconnection rules", rules > 0, rules, false),
        ];
    }
}
