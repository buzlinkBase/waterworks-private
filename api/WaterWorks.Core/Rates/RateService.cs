using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Rates;

public interface IRateService
{
    Task<IReadOnlyList<RateSetListItem>> ListAsync(CancellationToken token);
    Task<RateSetDetail> GetAsync(Guid id, CancellationToken token);
    Task<RateSetDetail> SaveAsync(Guid? id, RateSetRequest request, CancellationToken token);

    /// <summary>What a consumption would cost under a saved rate set: the "try it" of the rates screen.</summary>
    Task<TariffResult> CalculateAsync(Guid rateSetId, CalculationRequest request, CancellationToken token);

    /// <summary>The rate for a consumer on a date: the most specific scope that has a price list for it.</summary>
    Task<ResolvedRate> ResolveAsync(Guid consumerId, DateOnly date, CancellationToken token);
}

public sealed class RateService(IUnitOfWorkService uow, TimeProvider clock) : IRateService
{
    private readonly WaterWorksContext db = uow.Context;

    private DateOnly Today => LocalClock.Today(clock);

    public async Task<IReadOnlyList<RateSetListItem>> ListAsync(CancellationToken token)
    {
        var sets = await db.RateSets.AsNoTracking().Include(r => r.Tiers).OrderByDescending(r => r.EffectiveFrom).ThenBy(r => r.Name).ToListAsync(token);
        var names = await ScopeNamesAsync(sets, token);
        return sets.Select(r => new RateSetListItem(r.Id, r.Name, r.Method, r.Scope, r.ScopeId, ScopeName(r, names),
            r.EffectiveFrom, r.EffectiveTo, r.IsActive, r.LockedAt is not null, StatusOf(r), r.Tiers.Count)).ToList();
    }

    public async Task<RateSetDetail> GetAsync(Guid id, CancellationToken token)
    {
        var set = await db.RateSets.AsNoTracking().Include(r => r.Tiers).ThenInclude(t => t.Classification)
            .FirstOrDefaultAsync(r => r.Id == id, token) ?? throw new NotFoundException("The rate set");
        var names = await ScopeNamesAsync([set], token);
        return ToDetail(set, names);
    }

    public async Task<RateSetDetail> SaveAsync(Guid? id, RateSetRequest request, CancellationToken token)
    {
        var name = Text.Required(request.Name, "Name", 100);
        if (request.EffectiveTo is { } to && to < request.EffectiveFrom) throw new RuleException("The last day can't be before the first day.");
        await CheckScopeAsync(request.Scope, request.ScopeId, token);

        var set = id is null
            ? new RateSet()
            : await db.RateSets.Include(r => r.Tiers).FirstOrDefaultAsync(r => r.Id == id, token) ?? throw new NotFoundException("The rate set");
        if (set.LockedAt is not null)
            throw new RuleException("Bills already use this rate set, so it can't change. Add a new rate set that takes effect on a later date.");

        var tiers = await ReadTiersAsync(request.Tiers, token);

        if (request.IsActive)
        {
            var clash = await db.RateSets.Where(r => r.Id != set.Id && r.IsActive && r.Scope == request.Scope && r.ScopeId == request.ScopeId).ToListAsync(token);
            var other = clash.FirstOrDefault(r => r.EffectiveFrom <= (request.EffectiveTo ?? DateOnly.MaxValue) && request.EffectiveFrom <= (r.EffectiveTo ?? DateOnly.MaxValue));
            if (other is not null)
                throw new RuleException($"\"{other.Name}\" already covers this scope on some of these dates. End it first, or choose later dates.");
        }

        set.Name = name; set.Method = request.Method; set.Scope = request.Scope; set.ScopeId = request.ScopeId;
        set.EffectiveFrom = request.EffectiveFrom; set.EffectiveTo = request.EffectiveTo; set.IsActive = request.IsActive;

        foreach (var old in set.Tiers.ToList()) db.RateTiers.Remove(old);
        set.Tiers = tiers;
        if (id is null) db.RateSets.Add(set);
        await uow.CommitChangesAsync("", token);
        return await GetAsync(set.Id, token);
    }

    public async Task<TariffResult> CalculateAsync(Guid rateSetId, CalculationRequest request, CancellationToken token)
    {
        var set = await db.RateSets.AsNoTracking().Include(r => r.Tiers).FirstOrDefaultAsync(r => r.Id == rateSetId, token) ?? throw new NotFoundException("The rate set");
        var tiers = RateBook.PickTiers(set.Tiers, request.ClassificationId, request.MeterSize)
            ?? throw new RuleException("This rate set has no price list for that classification and meter size.");
        return TariffCalculator.Compute(set.Method, tiers, request.Consumption);
    }

    public async Task<ResolvedRate> ResolveAsync(Guid consumerId, DateOnly date, CancellationToken token)
    {
        var consumer = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        var size = await db.MeterAssignments.AsNoTracking().Where(a => a.ConsumerId == consumerId && a.ToDate == null).Select(a => a.Meter.Size).FirstOrDefaultAsync(token);

        var book = await RateBook.LoadAsync(db, date, token);
        return book.TryResolve(new RatingKey(consumer.Id, consumer.ClassificationId, consumer.RouteId, consumer.ZoneId, consumer.BarangayId, size))
            ?? throw new RuleException($"No rate applies to {consumer.Name} ({consumer.AccountNo}) on {date:yyyy-MM-dd}: no rate set has a price list for this classification and meter size.");
    }

    private async Task<List<RateTier>> ReadTiersAsync(IReadOnlyList<RateTierRequest> requested, CancellationToken token)
    {
        if (requested.Count == 0) throw new RuleException("Add at least one price list (the tiers of a classification).");
        var classes = await db.Classifications.ToDictionaryAsync(c => c.Id, token);
        var rows = requested.Select(t => new { t.ClassificationId, Size = Text.Optional(t.MeterSize, "Meter size", 16), t.UpTo, t.Rate, t.FixedAmount }).ToList();

        foreach (var group in rows.GroupBy(r => (r.ClassificationId, Size: r.Size?.ToLowerInvariant())))
        {
            if (!classes.TryGetValue(group.Key.ClassificationId, out var classification)) throw new RuleException("Choose the classification of each tier.");
            try { TariffCalculator.Validate(group.Select(r => new TariffTier(r.UpTo, r.Rate, r.FixedAmount)).ToList()); }
            catch (RuleException ex)
            {
                var size = group.First().Size is { } s ? $" ({s} meter)" : "";
                throw new RuleException($"{classification.Name}{size}: {ex.Message}");
            }
        }
        return rows.Select(r => new RateTier { ClassificationId = r.ClassificationId, MeterSize = r.Size, UpTo = r.UpTo, Rate = r.Rate, FixedAmount = r.FixedAmount }).ToList();
    }

    private async Task CheckScopeAsync(RateScope scope, Guid? scopeId, CancellationToken token)
    {
        if (scope == RateScope.Location)
        {
            if (scopeId is not null) throw new RuleException("A rate set for the whole location has no barangay, zone, route or consumer.");
            return;
        }
        if (scopeId is null) throw new RuleException($"Choose the {scope.ToString().ToLowerInvariant()} this rate set is for.");
        var exists = scope switch
        {
            RateScope.Barangay => await db.Barangays.AnyAsync(x => x.Id == scopeId, token),
            RateScope.Zone => await db.Zones.AnyAsync(x => x.Id == scopeId, token),
            RateScope.Route => await db.Routes.AnyAsync(x => x.Id == scopeId, token),
            _ => await db.Consumers.AnyAsync(x => x.Id == scopeId, token),
        };
        if (!exists) throw new RuleException($"That {scope.ToString().ToLowerInvariant()} was not found.");
    }

    private string StatusOf(RateSet r) =>
        !r.IsActive ? "Inactive"
        : r.EffectiveFrom > Today ? "Upcoming"
        : r.EffectiveTo is { } to && to < Today ? "Expired"
        : "Current";

    private async Task<Dictionary<(RateScope, Guid), string>> ScopeNamesAsync(IEnumerable<RateSet> sets, CancellationToken token)
    {
        var names = new Dictionary<(RateScope, Guid), string>();
        var wanted = sets.Where(s => s.ScopeId is not null).Select(s => (s.Scope, Id: s.ScopeId!.Value)).Distinct().ToList();
        foreach (var scope in wanted.GroupBy(w => w.Scope))
        {
            var ids = scope.Select(s => s.Id).ToList();
            var found = scope.Key switch
            {
                RateScope.Barangay => await db.Barangays.Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToListAsync(token),
                RateScope.Zone => await db.Zones.Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToListAsync(token),
                RateScope.Route => await db.Routes.Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToListAsync(token),
                _ => await db.Consumers.Where(x => ids.Contains(x.Id)).Select(x => new { x.Id, Name = x.AccountNo + " " + x.Name }).ToListAsync(token),
            };
            foreach (var f in found) names[(scope.Key, f.Id)] = f.Name;
        }
        return names;
    }

    private static string ScopeName(RateSet r, Dictionary<(RateScope, Guid), string> names) =>
        r.ScopeId is { } id && names.TryGetValue((r.Scope, id), out var name) ? name : r.Scope == RateScope.Location ? "Whole location" : "—";

    private RateSetDetail ToDetail(RateSet r, Dictionary<(RateScope, Guid), string> names) =>
        new(r.Id, r.Name, r.Method, r.Scope, r.ScopeId, ScopeName(r, names), r.EffectiveFrom, r.EffectiveTo, r.IsActive, r.LockedAt is not null,
            r.Tiers.OrderBy(t => t.Classification.SortOrder).ThenBy(t => t.Classification.Name).ThenBy(t => t.MeterSize).ThenBy(t => t.UpTo ?? decimal.MaxValue)
                .Select(t => new RateTierDto(t.ClassificationId, t.Classification.Name, t.MeterSize, t.UpTo, t.Rate, t.FixedAmount)).ToList());
}
