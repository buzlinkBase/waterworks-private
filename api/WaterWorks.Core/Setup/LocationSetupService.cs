using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using BuzlinkRepository;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Setup;

public interface ILocationSetupService
{
    /// <summary>The current location's setup status. A location nobody set up reads as not started.</summary>
    Task<LocationStatus> GetStatusAsync(CancellationToken token);

    /// <summary>
    /// Sets up the current location: its profile, settings, classifications, number series and payment
    /// channels. Safe to call again: it only adds what is missing, so it doubles as the retry after a
    /// failure and as the catch-up when a release adds defaults. No database is created; the location's
    /// rows go into the shared database under its TenantId.
    /// </summary>
    Task<LocationStatus> SetupAsync(CancellationToken token);
}

public sealed class LocationSetupService(
    IUnitOfWorkService uow,
    ITenantProvider tenant,
    TimeProvider clock,
    ILogger<LocationSetupService> logger) : ILocationSetupService
{
    private readonly WaterWorksContext db = uow.Context;

    /// <summary>A run that has shown no sign of life for this long is taken over rather than waited for.</summary>
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(5);

    public async Task<LocationStatus> GetStatusAsync(CancellationToken token)
    {
        RequireTenant();
        var profile = await db.LocationProfiles.AsNoTracking().FirstOrDefaultAsync(token);
        return profile is null ? LocationStatus.NotStarted : ToStatus(profile);
    }

    public async Task<LocationStatus> SetupAsync(CancellationToken token)
    {
        var tenantId = RequireTenant();
        var profile = await db.LocationProfiles.FirstOrDefaultAsync(token);
        var now = clock.GetUtcNow().UtcDateTime;

        if (profile is { SetupState: LocationSetupState.Completed } && profile.SeedVersion >= SeedDefaults.Version)
            return ToStatus(profile);

        if (profile is { SetupState: LocationSetupState.Running, SetupStartedAt: { } started } && now - started < StaleAfter)
            return ToStatus(profile);

        var isNew = profile is null;
        if (profile is null)
        {
            profile = new LocationProfile();
            db.LocationProfiles.Add(profile);
        }

        profile.SetupState = LocationSetupState.Running;
        profile.SetupStartedAt = now;
        profile.SetupCompletedAt = null;
        profile.SetupError = null;
        profile.SetupStep = LocationSetupSteps.Profile;

        try
        {
            try { await uow.CommitChangesAsync("", token); }
            catch (DbUpdateException) when (isNew)
            {
                // Two messages about a new company (or a message and a person) can start together: the other run owns it.
                db.ChangeTracker.Clear();
                if (await db.LocationProfiles.AnyAsync(token)) return await GetStatusAsync(token);
                throw;
            }

            foreach (var step in LocationSetupSteps.All)
            {
                profile.SetupStep = step;
                await RunStepAsync(step, token);
                profile.SetupStartedAt = clock.GetUtcNow().UtcDateTime; // sign of life, so a slow run isn't taken over
                await uow.CommitChangesAsync("", token);
            }

            profile.SetupStep = LocationSetupSteps.Done;
            profile.SetupState = LocationSetupState.Completed;
            profile.SetupCompletedAt = clock.GetUtcNow().UtcDateTime;
            profile.SeedVersion = SeedDefaults.Version;
            await uow.CommitChangesAsync("", token);
            logger.LogInformation("Water Works set up for location {TenantId}", tenantId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Water Works setup failed for location {TenantId} at step {Step}", tenantId, profile.SetupStep);
            await RecordFailureAsync(ex, profile.SetupStep, token);
        }

        return await GetStatusAsync(token);
    }

    private Guid RequireTenant()
    {
        if (tenant.TenantId == Guid.Empty)
            throw new InvalidOperationException("Water Works setup needs a location (tenant) on the request.");
        return tenant.TenantId;
    }

    private async Task RecordFailureAsync(Exception ex, string? step, CancellationToken token)
    {
        // The failed save left the context in an unusable state: start the failure record from a clean one.
        db.ChangeTracker.Clear();
        var profile = await db.LocationProfiles.FirstOrDefaultAsync(token);
        if (profile is null)
        {
            profile = new LocationProfile();
            db.LocationProfiles.Add(profile);
        }
        profile.SetupState = LocationSetupState.Failed;
        profile.SetupStep = step;
        var message = ex.GetBaseException().Message;
        profile.SetupError = message.Length > 900 ? message[..900] : message;
        await uow.CommitChangesAsync("", token);
    }

    private Task RunStepAsync(string step, CancellationToken token) => step switch
    {
        LocationSetupSteps.Profile => Task.CompletedTask, // the profile row itself, saved above
        LocationSetupSteps.Settings => SeedSettingsAndVatAsync(token),
        LocationSetupSteps.Classifications => SeedClassificationsAsync(token),
        LocationSetupSteps.NumberSeries => SeedNumberSeriesAsync(token),
        LocationSetupSteps.PaymentChannels => SeedPaymentChannelsAsync(token),
        _ => throw new InvalidOperationException($"Unknown setup step '{step}'."),
    };

    private async Task SeedSettingsAndVatAsync(CancellationToken token)
    {
        await SeedVatAsync(token);
        await SeedLateAndEarlyAsync(token);
        var have = await db.LocationSettings.Select(x => x.Key).ToListAsync(token);
        foreach (var (key, value, description) in SeedDefaults.Settings.Where(s => !have.Contains(s.Key)))
            db.LocationSettings.Add(new LocationSetting { Key = key, Value = value, Description = description });
    }

    // Locations set up before VAT was a default were given theirs by the VatOnEveryBill migration.
    private async Task SeedVatAsync(CancellationToken token)
    {
        if (await db.Surcharges.AnyAsync(s => s.IsVat, token)) return;
        if (await db.Surcharges.FirstOrDefaultAsync(s => s.Name == SeedDefaults.VatName, token) is { } own) { own.IsVat = true; own.ClassificationId = null; return; }
        db.Surcharges.Add(new Surcharge { Name = SeedDefaults.VatName, Method = SurchargeMethod.Percent, Amount = SeedDefaults.VatPercent, Base = ChargeBase.NetWater, IsVat = true });
    }

    // A location with a rule of its own, even one turned off, has decided: it is not given another.
    private async Task SeedLateAndEarlyAsync(CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        if (!await db.PenaltyRules.AnyAsync(token))
            db.PenaltyRules.Add(new PenaltyRule
            {
                Name = SeedDefaults.LateChargeName, IsEnabled = true, Method = PenaltyMethod.Percent, Value = SeedDefaults.LateChargePercent,
                Recurrence = PenaltyRecurrence.Once, EffectiveFrom = today,
            });
        if (!await db.EarlyPaymentRules.AnyAsync(token))
            db.EarlyPaymentRules.Add(new EarlyPaymentRule
            {
                Name = SeedDefaults.EarlyDiscountName, IsEnabled = true, Timing = EarlyPaymentTiming.BeforeDueDate, Lead = SeedDefaults.EarlyDiscountDays,
                Method = EarlyPaymentMethod.Percent, Value = SeedDefaults.EarlyDiscountPercent, EffectiveFrom = today,
            });
    }

    private async Task SeedClassificationsAsync(CancellationToken token)
    {
        // By name too: one entered by hand before the setup may have another code.
        var have = await db.Classifications.ToListAsync(token);
        var order = have.Count;
        foreach (var (code, name) in SeedDefaults.Classifications.Where(c => !have.Any(h => Same(h.Code, c.Code) || Same(h.Name, c.Name))))
            db.Classifications.Add(new Classification { Code = code, Name = name, SortOrder = ++order });
        await SeedFeeTypesAsync(token);
        await SeedRatesAsync(token);
        await SeedProblemTypesAsync(token);
    }

    // A location with any rate set, even one turned off, has its own tariff. Bills of last year can be made with this one.
    private async Task SeedRatesAsync(CancellationToken token)
    {
        if (await db.RateSets.AnyAsync(token)) return;
        var tiers = new List<RateTier>();
        foreach (var (code, name) in SeedDefaults.Classifications)
        {
            // The ones just added are not saved yet, so they are taken from the context, as the ones loaded above.
            var classification = db.Classifications.Local.FirstOrDefault(c => Same(c.Code, code)) ?? db.Classifications.Local.FirstOrDefault(c => Same(c.Name, name));
            if (classification is null) continue;
            tiers.AddRange(SeedDefaults.RateTiers.Where(t => t.Classification == code)
                .Select(t => new RateTier { Classification = classification, UpTo = t.UpTo, Rate = t.Rate, FixedAmount = t.FixedAmount }));
        }
        db.RateSets.Add(new RateSet
        {
            Name = SeedDefaults.RateSetName, Method = RateMethod.WholeUsageBracket, Scope = RateScope.Location,
            EffectiveFrom = new DateOnly(LocalClock.Today(clock).Year - 1, 1, 1), Tiers = tiers,
        });
    }

    private async Task SeedFeeTypesAsync(CancellationToken token)
    {
        var have = await db.FeeTypes.Select(x => new { x.Code, x.Name }).ToListAsync(token);
        var order = have.Count;
        foreach (var (code, name, isDeposit) in SeedDefaults.FeeTypes.Where(f => !have.Any(h => Same(h.Code, f.Code) || Same(h.Name, f.Name))))
            db.FeeTypes.Add(new FeeType { Code = code, Name = name, IsDeposit = isDeposit, SortOrder = ++order });
    }

    // Only for a location with none: one that has any keeps its own list.
    private async Task SeedProblemTypesAsync(CancellationToken token)
    {
        if (await db.ProblemTypes.AnyAsync(token)) return;
        MaintenancePriority[] priorities = [MaintenancePriority.Emergency, MaintenancePriority.High, MaintenancePriority.Normal, MaintenancePriority.Low];
        var order = 0;
        foreach (var p in SeedDefaults.ProblemTypes)
            db.ProblemTypes.Add(new ProblemType
            {
                Code = p.Code, Name = p.Name, DefaultPriority = p.Priority, IsLeak = p.IsLeak, SortOrder = ++order, Checklist = p.Checklist.Length == 0 ? null : string.Join('\n', p.Checklist),
                Targets = priorities.Zip(p.Hours, (priority, h) => new ProblemTypeTarget { Priority = priority, ResponseHours = h.Response, RepairHours = h.Repair }).ToList(),
            });
    }

    private async Task SeedNumberSeriesAsync(CancellationToken token)
    {
        var have = await db.NumberSeries.Select(x => x.Code).ToListAsync(token);
        foreach (var (code, name, prefix, padding) in SeedDefaults.NumberSeries.Where(s => !have.Contains(s.Code)))
            db.NumberSeries.Add(new NumberSeries { Code = code, Name = name, Prefix = prefix, Padding = padding });
    }

    private async Task SeedPaymentChannelsAsync(CancellationToken token)
    {
        var have = await db.PaymentChannels.Select(x => new { x.Code, x.Name }).ToListAsync(token);
        var order = have.Count;
        foreach (var (code, name, isCash, isBiller) in SeedDefaults.PaymentChannels.Where(c => !have.Any(h => Same(h.Code, c.Code) || Same(h.Name, c.Name))))
            db.PaymentChannels.Add(new PaymentChannel { Code = code, Name = name, IsCash = isCash, IsBiller = isBiller, SortOrder = ++order });
    }

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static LocationStatus ToStatus(LocationProfile p) => new(
        p.SetupState.ToString(), p.SetupStep, p.SetupError, p.SetupStartedAt, p.SetupCompletedAt, p.SeedVersion,
        LocationSetupSteps.All);
}
