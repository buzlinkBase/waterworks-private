using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WaterWorks.Core.Setup;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Setup;

public class LocationSetupServiceTests
{
    private static readonly Guid LocationA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid LocationB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static LocationSetupService Service(WaterWorksContext db, FakeTenantProvider tenant, TimeProvider? clock = null) =>
        new(new WaterWorks.Core.UnitOfWorkService(db), tenant, clock ?? TimeProvider.System, NullLogger<LocationSetupService>.Instance);

    [Fact]
    public async Task ALocationNobodySetUp_ReadsAsNotStarted_AndNeedsSetup()
    {
        var tenant = new FakeTenantProvider(LocationA);
        await using var db = new TestDatabase().Create(tenant);

        var status = await Service(db, tenant).GetStatusAsync(default);

        status.State.Should().Be("NotStarted");
        status.NeedsSetup.Should().BeTrue();
    }

    [Fact]
    public async Task Setup_SeedsTheLocation_AndCompletes()
    {
        var tenant = new FakeTenantProvider(LocationA);
        await using var db = new TestDatabase().Create(tenant);

        var status = await Service(db, tenant).SetupAsync(default);

        status.State.Should().Be("Completed");
        status.NeedsSetup.Should().BeFalse();
        status.SeedVersion.Should().Be(SeedDefaults.Version);
        (await db.Classifications.Select(x => x.Code).ToListAsync()).Should().BeEquivalentTo(SeedDefaults.Classifications.Select(x => x.Code));
        (await db.FeeTypes.Select(x => x.Code).ToListAsync()).Should().BeEquivalentTo(SeedDefaults.FeeTypes.Select(x => x.Code));
        (await db.NumberSeries.Select(x => x.Code).ToListAsync()).Should().BeEquivalentTo(SeedDefaults.NumberSeries.Select(x => x.Code));
        (await db.PaymentChannels.Select(x => x.Code).ToListAsync()).Should().BeEquivalentTo(SeedDefaults.PaymentChannels.Select(x => x.Code));
        (await db.LocationSettings.Select(x => x.Key).ToListAsync()).Should().BeEquivalentTo(SeedDefaults.Settings.Select(x => x.Key));
        (await db.LocationProfiles.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task EveryClassification_StartsWithAPriceList_AndALocationWithRatesKeepsItsOwn()
    {
        await using var l = await Location.CreateAsync(rates: true);
        var set = (await l.Rates.ListAsync(default)).Should().ContainSingle().Subject;
        (set.Name, set.Status, set.Scope).Should().Be((SeedDefaults.RateSetName, "Current", RateScope.Location));
        foreach (var (code, first, at21) in new[] { ("RES", 100m, 442.89m), ("COM", 200m, 885.78m), ("IND", 200m, 885.78m), ("GOV", 100m, 442.89m) })
        {
            var id = (await l.Db.Classifications.SingleAsync(c => c.Code == code)).Id;
            (await l.Rates.CalculateAsync(set.Id, new(id, null, 5m), default)).Total.Should().Be(first, code);
            (await l.Rates.CalculateAsync(set.Id, new(id, null, 21m), default)).Total.Should().Be(at21, code);
        }

        // Its own, turned off: the next release's catch-up adds none.
        (await l.Db.RateSets.SingleAsync()).IsActive = false;
        (await l.Db.LocationProfiles.SingleAsync()).SeedVersion = 0;
        await l.Db.SaveChangesAsync();
        await Service(l.Db, l.Tenant).SetupAsync(default);
        (await l.Db.RateSets.SingleAsync()).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Setup_RunTwice_AddsNothingTheSecondTime()
    {
        var tenant = new FakeTenantProvider(LocationA);
        await using var db = new TestDatabase().Create(tenant);
        var sut = Service(db, tenant);

        await sut.SetupAsync(default);
        var rows = await CountAllAsync(db);
        var again = await sut.SetupAsync(default);

        again.State.Should().Be("Completed");
        (await CountAllAsync(db)).Should().Be(rows);
    }

    [Fact]
    public async Task Setup_CatchesUpAnExistingLocation_WhenAReleaseAddsDefaults()
    {
        var tenant = new FakeTenantProvider(LocationA);
        await using var db = new TestDatabase().Create(tenant);
        var sut = Service(db, tenant);
        await sut.SetupAsync(default);

        // A location set up by an older release: one default missing, the old seed version recorded.
        db.RateTiers.RemoveRange(db.RateTiers.Where(t => t.Classification.Code == "GOV"));
        db.Classifications.Remove(await db.Classifications.FirstAsync(x => x.Code == "GOV"));
        (await db.LocationProfiles.SingleAsync()).SeedVersion = 0;
        await db.SaveChangesAsync();

        await sut.SetupAsync(default);

        (await db.Classifications.CountAsync()).Should().Be(SeedDefaults.Classifications.Count);
    }

    [Fact]
    public async Task Setup_KeepsWhatTheLocationEdited()
    {
        var tenant = new FakeTenantProvider(LocationA);
        await using var db = new TestDatabase().Create(tenant);
        var sut = Service(db, tenant);
        await sut.SetupAsync(default);
        (await db.LocationSettings.SingleAsync(x => x.Key == SettingKeys.BackdatingMaxDays)).Value = "5";
        (await db.LocationProfiles.SingleAsync()).SeedVersion = 0;
        await db.SaveChangesAsync();

        await sut.SetupAsync(default);

        (await db.LocationSettings.SingleAsync(x => x.Key == SettingKeys.BackdatingMaxDays)).Value.Should().Be("5");
    }

    [Fact]
    public async Task Setup_OfOneLocation_LeavesAnotherLocationUntouched()
    {
        var database = new TestDatabase();
        var tenant = new FakeTenantProvider(LocationA);
        await using (var a = database.Create(tenant))
            await Service(a, tenant).SetupAsync(default);

        tenant.SetTenantId(LocationB);
        await using var b = database.Create(tenant);
        var statusB = await Service(b, tenant).GetStatusAsync(default);
        statusB.State.Should().Be("NotStarted");
        (await b.Classifications.CountAsync()).Should().Be(0);

        await Service(b, tenant).SetupAsync(default);

        (await b.Classifications.CountAsync()).Should().Be(SeedDefaults.Classifications.Count);
        (await b.Classifications.IgnoringTenants([LocationA, LocationB]).CountAsync()).Should().Be(SeedDefaults.Classifications.Count * 2);
    }

    [Fact]
    public async Task ARunInProgress_IsNotStartedAgain_ButAStaleOneIsTakenOver()
    {
        var database = new TestDatabase();
        var tenant = new FakeTenantProvider(LocationA);
        var clock = new Clock(DateTimeOffset.Parse("2026-12-18T08:00:00Z"));
        await using (var seed = database.Create(tenant))
        {
            seed.LocationProfiles.Add(new LocationProfile
            {
                SetupState = LocationSetupState.Running,
                SetupStep = LocationSetupSteps.Settings,
                SetupStartedAt = clock.Now.UtcDateTime,
            });
            await seed.SaveChangesAsync();
        }

        await using var db = database.Create(tenant);
        var sut = Service(db, tenant, clock);

        clock.Now = clock.Now.AddMinutes(1);
        (await sut.SetupAsync(default)).State.Should().Be("Running");
        (await db.Classifications.CountAsync()).Should().Be(0, "another run owns it");

        clock.Now = clock.Now.AddMinutes(10);
        (await sut.SetupAsync(default)).State.Should().Be("Completed");
    }

    [Fact]
    public async Task WithoutALocation_SetupIsRefused()
    {
        var tenant = new FakeTenantProvider(Guid.Empty);
        await using var db = new TestDatabase().Create(tenant);

        var act = () => Service(db, tenant).SetupAsync(default);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private static async Task<int> CountAllAsync(WaterWorksContext db) =>
        await db.Classifications.CountAsync() + await db.NumberSeries.CountAsync() + await db.PaymentChannels.CountAsync()
        + await db.LocationSettings.CountAsync() + await db.LocationProfiles.CountAsync();
}
