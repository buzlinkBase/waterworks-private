using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Rates;

/// <summary>What decides a consumer's rate: where they are, their class, and the size of their meter.</summary>
public sealed record RatingKey(Guid ConsumerId, Guid ClassificationId, Guid RouteId, Guid ZoneId, Guid BarangayId, string? MeterSize);

/// <summary>
/// Every rate set in force on a date, loaded once, so a bill run can price thousands of consumers without
/// a query each. It is the one place that decides which rate applies: the most specific scope first
/// (consumer, route, zone, barangay, location); within a scope the set in force on the date; a price
/// list for the exact meter size before one for any size; and when a set has no list for the consumer,
/// the next less specific set is tried.
/// </summary>
public sealed class RateBook
{
    // Most specific first.
    private static readonly RateScope[] BySpecificity = [RateScope.Consumer, RateScope.Route, RateScope.Zone, RateScope.Barangay, RateScope.Location];

    private readonly List<RateSet> _sets;

    private RateBook(List<RateSet> sets) => _sets = sets;

    public static async Task<RateBook> LoadAsync(WaterWorksContext db, DateOnly date, CancellationToken token) =>
        new(await db.RateSets.AsNoTracking().Include(r => r.Tiers)
            .Where(r => r.IsActive && r.EffectiveFrom <= date && (r.EffectiveTo == null || r.EffectiveTo >= date)).ToListAsync(token));

    public ResolvedRate? TryResolve(RatingKey key)
    {
        foreach (var scope in BySpecificity)
        {
            var scopeId = scope switch
            {
                RateScope.Consumer => key.ConsumerId,
                RateScope.Route => key.RouteId,
                RateScope.Zone => key.ZoneId,
                RateScope.Barangay => key.BarangayId,
                _ => (Guid?)null,
            };
            foreach (var set in _sets.Where(r => r.Scope == scope && r.ScopeId == scopeId))
                if (PickTiers(set.Tiers, key.ClassificationId, key.MeterSize) is { } tiers)
                    return new ResolvedRate(set.Id, set.Name, set.Scope, set.Method, tiers);
        }
        return null;
    }

    /// <summary>
    /// Why no rate was found, in words the person fixing it can act on: no set in force on the date, no price list for the class,
    /// or price lists only for other meter sizes. Called only after <see cref="TryResolve"/> returned null.
    /// </summary>
    public string WhyNone(RatingKey key, DateOnly date, string className)
    {
        var applicable = _sets.Where(r => r.Scope switch
        {
            RateScope.Consumer => r.ScopeId == key.ConsumerId,
            RateScope.Route => r.ScopeId == key.RouteId,
            RateScope.Zone => r.ScopeId == key.ZoneId,
            RateScope.Barangay => r.ScopeId == key.BarangayId,
            _ => true,
        }).ToList();
        if (applicable.Count == 0) return $"No active rate set is in force on {date:yyyy-MM-dd}, the bill date. Check the first and last day of your rate sets.";
        var sizes = applicable.SelectMany(r => r.Tiers).Where(t => t.ClassificationId == key.ClassificationId).Select(t => t.MeterSize).Distinct().ToList();
        if (sizes.Count == 0) return $"{string.Join(", ", applicable.Select(r => r.Name))} is in force on {date:yyyy-MM-dd} but has no price list for {className}. Add one on the Rates page.";
        var wanted = key.MeterSize is null ? "no meter size" : $"a {key.MeterSize} meter";
        return $"The rate set has price lists for {className} only for meter size {string.Join(", ", sizes.Select(s => s ?? "any"))}, and this consumer has {wanted}. Add a list for that size, or for any size.";
    }

    /// <summary>A price list for the classification and the meter's size; a list for exactly that size beats one for any size.</summary>
    public static IReadOnlyList<TariffTier>? PickTiers(IEnumerable<RateTier> tiers, Guid classificationId, string? meterSize)
    {
        var ofClass = tiers.Where(t => t.ClassificationId == classificationId).ToList();
        var exact = meterSize is null ? [] : ofClass.Where(t => string.Equals(t.MeterSize, meterSize, StringComparison.OrdinalIgnoreCase)).ToList();
        var chosen = exact.Count > 0 ? exact : ofClass.Where(t => t.MeterSize is null).ToList();
        return chosen.Count == 0 ? null : TariffCalculator.Validate(chosen.Select(t => new TariffTier(t.UpTo, t.Rate, t.FixedAmount)).ToList());
    }
}
