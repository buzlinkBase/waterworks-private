using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Rates;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Rates;

public class RateServiceTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);

    private static RateTierRequest[] Tiers(Guid classification, string? size = null, decimal first = 150m, decimal rate = 18m) =>
        [new(classification, size, 10, 0m, first), new(classification, size, null, rate, 0m)];

    private static RateSetRequest Set(string name, Guid classification, RateScope scope = RateScope.Location, Guid? scopeId = null,
        DateOnly? from = null, DateOnly? to = null, string? size = null, decimal first = 150m, decimal rate = 18m, RateMethod method = RateMethod.WholeUsageBracket) =>
        new(name, method, scope, scopeId, from ?? Jan1, to, true, Tiers(classification, size, first, rate));

    private static async Task<(Location, Guid, Core.Registry.ConsumerDetail)> SetUpAsync()
    {
        var l = await Location.CreateAsync();
        var residential = (await l.ResidentialAsync()).Id;
        var consumer = await l.AddConsumerAsync("Ana", await l.AddRouteAsync());
        return (l, residential, consumer);
    }

    [Fact]
    public async Task ARateSet_IsSavedWithItsTiers_AndReadBackInOrder()
    {
        var (l, res, _) = await SetUpAsync();
        await using var _ = l;

        var saved = await l.Rates.SaveAsync(null, Set("2026 tariff", res), default);

        saved.Name.Should().Be("2026 tariff");
        saved.ScopeName.Should().Be("Whole location");
        saved.Tiers.Select(t => (t.UpTo, t.Rate, t.FixedAmount)).Should().Equal((10m, 0m, 150m), ((decimal?)null, 18m, 0m));
        (await l.Rates.ListAsync(default)).Single().Should().Match<RateSetListItem>(r => r.TierCount == 2 && r.Status == "Current" && !r.IsLocked);
    }

    [Fact]
    public async Task APriceListThatBreaksARule_IsRefused_NamingTheClassification()
    {
        var (l, res, _) = await SetUpAsync();
        await using var _ = l;
        var request = Set("Bad", res) with { Tiers = [new(res, null, 10, 0m, 150m)] };

        var act = () => l.Rates.SaveAsync(null, request, default);

        await act.Should().ThrowAsync<RuleException>().WithMessage("Residential: *last tier must have no upper limit*");
    }

    [Fact]
    public async Task ScopeAndDates_AreChecked()
    {
        var (l, res, consumer) = await SetUpAsync();
        await using var _ = l;

        var noScopeId = () => l.Rates.SaveAsync(null, Set("x", res, RateScope.Zone), default);
        var locationWithId = () => l.Rates.SaveAsync(null, Set("x", res, RateScope.Location, consumer.ZoneId), default);
        var unknownZone = () => l.Rates.SaveAsync(null, Set("x", res, RateScope.Zone, Guid.NewGuid()), default);
        var backwards = () => l.Rates.SaveAsync(null, Set("x", res, to: Jan1.AddDays(-1)), default);

        await noScopeId.Should().ThrowAsync<RuleException>().WithMessage("Choose the zone*");
        await locationWithId.Should().ThrowAsync<RuleException>();
        await unknownZone.Should().ThrowAsync<RuleException>().WithMessage("That zone was not found.");
        await backwards.Should().ThrowAsync<RuleException>().WithMessage("*can't be before*");
    }

    [Fact]
    public async Task TwoSetsOfTheSameScope_CannotOverlapInTime_ButCanFollowEachOther()
    {
        var (l, res, _) = await SetUpAsync();
        await using var _ = l;
        await l.Rates.SaveAsync(null, Set("2026", res, from: Jan1, to: new DateOnly(2026, 6, 30)), default);

        var overlap = () => l.Rates.SaveAsync(null, Set("Mid-year", res, from: new DateOnly(2026, 6, 1)), default);
        await overlap.Should().ThrowAsync<RuleException>().WithMessage("*already covers this scope*");

        var next = await l.Rates.SaveAsync(null, Set("2026 H2", res, from: new DateOnly(2026, 7, 1)), default);
        next.EffectiveFrom.Should().Be(new DateOnly(2026, 7, 1));

        // A set of another scope is not in the way.
        var zone = (await l.Structure.GetZonesAsync(null, default)).Single();
        await l.Rates.SaveAsync(null, Set("Zone 1 special", res, RateScope.Zone, zone.Id), default);
    }

    [Fact]
    public async Task ASetUsedByBills_CannotBeChanged()
    {
        var (l, res, _) = await SetUpAsync();
        await using var _ = l;
        var saved = await l.Rates.SaveAsync(null, Set("2026", res), default);
        (await l.Db.RateSets.FindAsync(saved.Id))!.LockedAt = DateTime.UtcNow;
        await l.Db.SaveChangesAsync();

        var act = () => l.Rates.SaveAsync(saved.Id, Set("2026 edited", res), default);

        await act.Should().ThrowAsync<RuleException>().WithMessage("Bills already use this rate set*");
        (await l.Rates.ListAsync(default)).Single().IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task EditingASet_ReplacesItsTiers()
    {
        var (l, res, _) = await SetUpAsync();
        await using var _ = l;
        var saved = await l.Rates.SaveAsync(null, Set("2026", res), default);

        var edited = await l.Rates.SaveAsync(saved.Id, Set("2026", res, first: 200m, rate: 20m), default);

        edited.Tiers.Select(t => (t.Rate, t.FixedAmount)).Should().Equal((0m, 200m), (20m, 0m));
        (await l.Db.RateTiers.CountAsync()).Should().Be(2, "the old tiers are gone, not piled up");
    }

    [Fact]
    public async Task TheCalculator_PricesAConsumptionUnderASavedSet()
    {
        var (l, res, _) = await SetUpAsync();
        await using var _ = l;
        var saved = await l.Rates.SaveAsync(null, Set("2026", res), default);

        var result = await l.Rates.CalculateAsync(saved.Id, new CalculationRequest(res, null, 21m), default);

        result.Total.Should().Be(378m); // whole 21 m³ at 18.00
        var other = Guid.NewGuid();
        var noList = () => l.Rates.CalculateAsync(saved.Id, new CalculationRequest(other, null, 1m), default);
        await noList.Should().ThrowAsync<RuleException>().WithMessage("*no price list*");
    }

    // ── Which rate applies ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheMostSpecificScope_WinsForAConsumer()
    {
        var (l, res, consumer) = await SetUpAsync();
        await using var _ = l;
        await l.Rates.SaveAsync(null, Set("Location", res, rate: 10m), default);
        await l.Rates.SaveAsync(null, Set("Barangay", res, RateScope.Barangay, consumer.BarangayId, rate: 11m), default);

        (await l.Rates.ResolveAsync(consumer.Id, new DateOnly(2026, 3, 1), default)).RateSetName.Should().Be("Barangay");

        await l.Rates.SaveAsync(null, Set("Zone", res, RateScope.Zone, consumer.ZoneId, rate: 12m), default);
        await l.Rates.SaveAsync(null, Set("Route", res, RateScope.Route, consumer.RouteId, rate: 13m), default);
        (await l.Rates.ResolveAsync(consumer.Id, new DateOnly(2026, 3, 1), default)).RateSetName.Should().Be("Route");

        await l.Rates.SaveAsync(null, Set("Just Ana", res, RateScope.Consumer, consumer.Id, rate: 14m), default);
        var resolved = await l.Rates.ResolveAsync(consumer.Id, new DateOnly(2026, 3, 1), default);
        (resolved.RateSetName, resolved.Scope, resolved.Tiers.Last().Rate).Should().Be(("Just Ana", RateScope.Consumer, 14m));
    }

    [Fact]
    public async Task ARateSetOfAnotherPlace_DoesNotApply()
    {
        var (l, res, consumer) = await SetUpAsync();
        await using var _ = l;
        var other = await l.AddRouteAsync("San Jose", "Zone 9", "Route Z");
        await l.Rates.SaveAsync(null, Set("Location", res, rate: 10m), default);
        await l.Rates.SaveAsync(null, Set("Elsewhere", res, RateScope.Route, other.Id, rate: 99m), default);

        (await l.Rates.ResolveAsync(consumer.Id, new DateOnly(2026, 3, 1), default)).RateSetName.Should().Be("Location");
    }

    [Fact]
    public async Task TheRate_IsTheOneInForceOnTheDate()
    {
        var (l, res, consumer) = await SetUpAsync();
        await using var _ = l;
        await l.Rates.SaveAsync(null, Set("Old", res, from: Jan1, to: new DateOnly(2026, 6, 30), rate: 10m), default);
        await l.Rates.SaveAsync(null, Set("New", res, from: new DateOnly(2026, 7, 1), rate: 12m), default);

        (await l.Rates.ResolveAsync(consumer.Id, new DateOnly(2026, 6, 30), default)).RateSetName.Should().Be("Old");
        (await l.Rates.ResolveAsync(consumer.Id, new DateOnly(2026, 7, 1), default)).RateSetName.Should().Be("New");
        var before = () => l.Rates.ResolveAsync(consumer.Id, new DateOnly(2025, 12, 31), default);
        await before.Should().ThrowAsync<RuleException>().WithMessage("No rate applies to Ana*");
    }

    [Fact]
    public async Task AnInactiveSet_IsNeverUsed()
    {
        var (l, res, consumer) = await SetUpAsync();
        await using var _ = l;
        await l.Rates.SaveAsync(null, Set("Off", res) with { IsActive = false }, default);

        var act = () => l.Rates.ResolveAsync(consumer.Id, new DateOnly(2026, 3, 1), default);

        await act.Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task ThePriceList_IsPickedByMeterSize_ExactBeatingAny_AndFallingBackToALessSpecificSet()
    {
        var (l, res, consumer) = await SetUpAsync();
        await using var _ = l;
        var meter = await l.Meters.SaveAsync(null, new Core.Registry.MeterRequest("M-1", null, "3/4", null), default);
        await l.Meters.AssignAsync(consumer.Id, new Core.Registry.AssignMeterRequest(meter.Id, Jan1, 0), default);

        // The route's set has only a 1/2 list, so for this 3/4 meter the location's "any size" list is used.
        await l.Rates.SaveAsync(null, Set("Location any size", res, rate: 10m), default);
        await l.Rates.SaveAsync(null, Set("Route half inch", res, RateScope.Route, consumer.RouteId, size: "1/2", rate: 99m), default);
        (await l.Rates.ResolveAsync(consumer.Id, new DateOnly(2026, 3, 1), default)).RateSetName.Should().Be("Location any size");

        // An exact 3/4 list beats the location's "any" list.
        await l.Rates.SaveAsync(null, Set("Zone three quarter", res, RateScope.Zone, consumer.ZoneId, size: "3/4", rate: 15m), default);
        (await l.Rates.ResolveAsync(consumer.Id, new DateOnly(2026, 3, 1), default)).RateSetName.Should().Be("Zone three quarter");
    }

    [Fact]
    public async Task AnotherLocationsRates_AreNotVisible()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        await a.Rates.SaveAsync(null, Set("A", (await a.ResidentialAsync()).Id), default);

        (await b.Rates.ListAsync(default)).Should().BeEmpty();
    }
}
