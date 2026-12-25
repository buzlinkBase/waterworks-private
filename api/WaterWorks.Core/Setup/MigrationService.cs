using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Setup;

/// <param name="Key">Stable name the screen maps to a page.</param>
/// <param name="Count">What the location has so far.</param>
/// <param name="Missing">Records still lacking something; 0 where that does not apply.</param>
public sealed record MigrationStep(string Key, bool Done, bool Required, int Count, int Missing);

public sealed record MigrationStatus(DateTime? CompletedAt, string? CompletedBy, IReadOnlyList<MigrationStep> Steps);

/// <summary>
/// Moving a location's records into Water Works. The steps are counted from its own data; only the person
/// decides when the migration is complete, and may reopen it.
/// </summary>
public interface IMigrationService
{
    Task<MigrationStatus> GetAsync(CancellationToken token);
    Task<MigrationStatus> CompleteAsync(CancellationToken token);
    Task<MigrationStatus> ReopenAsync(CancellationToken token);
}

public sealed class MigrationService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock) : IMigrationService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<MigrationStatus> GetAsync(CancellationToken token)
    {
        var profile = await db.LocationProfiles.AsNoTracking().FirstOrDefaultAsync(token);

        var routes = await db.Routes.AsNoTracking().CountAsync(token);
        var classifications = await db.Classifications.AsNoTracking().CountAsync(c => c.IsActive, token);
        var rates = await db.RateSets.AsNoTracking().CountAsync(token);
        var charges = await db.Surcharges.AsNoTracking().CountAsync(s => s.IsActive, token)
            + await db.DiscountTypes.AsNoTracking().CountAsync(d => d.IsActive, token)
            + await db.PenaltyRules.AsNoTracking().CountAsync(r => r.IsEnabled, token);
        var paymentApps = await db.PaymentChannels.AsNoTracking().CountAsync(c => c.IsBiller && c.IsActive, token);
        var consumers = await db.Consumers.AsNoTracking().CountAsync(token);
        // A metered consumer who is being served needs a meter, with its last reading, before the first reading here.
        var unmetered = await db.Consumers.AsNoTracking().CountAsync(c => c.ConsumerState == ConsumerStatus.Active && c.FlatRateAmount == null
            && !db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null), token);
        var metered = await db.MeterAssignments.AsNoTracking().CountAsync(a => a.ToDate == null, token);
        var balances = await db.LedgerEntries.AsNoTracking().Where(e => e.Kind == LedgerEntryKind.Opening).Select(e => e.ConsumerId).Distinct().CountAsync(token);
        var installments = await db.ConsumerCharges.AsNoTracking().CountAsync(c => c.IsActive, token);
        var deposits = await db.ConsumerDeposits.AsNoTracking().CountAsync(token);
        var today = LocalClock.Today(clock);
        var discounted = await db.DiscountEnrollments.AsNoTracking().CountAsync(e => e.EnrollmentState == EnrollmentStatus.Approved && e.ValidTo >= today, token);
        var periods = await db.BillingPeriods.AsNoTracking().CountAsync(token);

        return new MigrationStatus(profile?.MigrationCompletedAt, profile?.MigrationCompletedBy,
        [
            new("structure", routes > 0, true, routes, 0),
            new("lists", classifications > 0, true, classifications, 0),
            new("rates", rates > 0, true, rates, 0),
            new("charges", charges > 0, false, charges, 0),
            // A location need not be a biller of any app.
            new("payment-apps", paymentApps > 0, false, paymentApps, 0),
            new("consumers", consumers > 0, true, consumers, 0),
            new("readings", consumers > 0 && unmetered == 0, true, metered, unmetered),
            // A location may have nobody in arrears, so this one is never required.
            new("balances", balances > 0, false, balances, 0),
            // Both change the first bill, so they come before the first month. Not every location has them.
            new("installments", installments > 0, false, installments, 0),
            new("discounts", discounted > 0, false, discounted, 0),
            // Held for the day an account closes, so it changes no bill.
            new("deposits", deposits > 0, false, deposits, 0),
            new("periods", periods > 0, true, periods, 0),
        ]);
    }

    public async Task<MigrationStatus> CompleteAsync(CancellationToken token)
    {
        var profile = await ProfileAsync(token);
        if (profile.MigrationCompletedAt is null)
        {
            profile.MigrationCompletedAt = clock.GetUtcNow().UtcDateTime;
            profile.MigrationCompletedBy = user.Name ?? "Unknown";
            await uow.CommitChangesAsync("", token);
        }
        return await GetAsync(token);
    }

    public async Task<MigrationStatus> ReopenAsync(CancellationToken token)
    {
        var profile = await ProfileAsync(token);
        profile.MigrationCompletedAt = null;
        profile.MigrationCompletedBy = null;
        await uow.CommitChangesAsync("", token);
        return await GetAsync(token);
    }

    private async Task<LocationProfile> ProfileAsync(CancellationToken token) =>
        await db.LocationProfiles.FirstOrDefaultAsync(token) ?? throw new RuleException("Set up this location first.");
}
