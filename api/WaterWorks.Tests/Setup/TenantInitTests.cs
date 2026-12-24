using BuzlinkRepository;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Onepunch.Common.Lib.DTO;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Api.Messaging;
using WaterWorks.Core;
using WaterWorks.Core.Setup;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Setup;

/// <summary>The platform's messages about companies, consumed as the API does: a company with Water Works gets its starting data.</summary>
public class TenantInitTests
{
    private sealed class Plans : IEntitlementProvider
    {
        public Dictionary<Guid, EntitlementSnapshot> Of { get; } = [];
        public List<Guid> Dropped { get; } = [];
        public Task<EntitlementSnapshot> GetAsync(Guid tenantId, CancellationToken token = default) => Task.FromResult(Of[tenantId]);
        public Task InvalidateAsync(IEnumerable<Guid> tenantIds) { Dropped.AddRange(tenantIds); return Task.CompletedTask; }
    }

    private static EntitlementSnapshot Plan(bool waterWorks, SubscriptionAccessMode mode = SubscriptionAccessMode.Full) =>
        new() { Status = "Active", AccessMode = mode, Features = new() { [EntitlementKeys.WaterWorksCore] = waterWorks } };

    private static ServiceProvider Host(TestDatabase database, Plans plans, Action<IBusRegistrationConfigurator>? bus = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ITenantProvider>(_ => new FakeTenantProvider(Guid.Empty));
        services.AddScoped(p => database.Create(p.GetRequiredService<ITenantProvider>()));
        services.AddScoped<IUnitOfWorkService, UnitOfWorkService>();
        services.AddScoped<ILocationSetupService, LocationSetupService>();
        services.AddSingleton<IEntitlementProvider>(plans);
        services.AddSingleton<LocationInitializer>();
        if (bus is null) services.AddMassTransitTestHarness(x => x.AddWaterWorksConsumers());
        else services.AddMassTransit(bus);
        return services.BuildServiceProvider(true);
    }

    private static async Task<(string? State, int Classifications)> SeededAsync(TestDatabase database, Guid tenant)
    {
        await using var db = database.Create(new FakeTenantProvider(tenant));
        return ((await db.LocationProfiles.SingleOrDefaultAsync())?.SetupState.ToString(), await db.Classifications.CountAsync());
    }

    private static readonly (string?, int) Nothing = (null, 0), Complete = ("Completed", SeedDefaults.Classifications.Count);

    [Fact]
    public async Task ACompanyCreatedWithWaterWorks_GetsItsStartingData_AndOthersDoNot()
    {
        var database = new TestDatabase();
        await using var host = Host(database, new Plans());
        var harness = host.GetRequiredService<ITestHarness>();
        await harness.Start();
        var (water, both, hris, older, again) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        await harness.Bus.Publish(new TenantCreationCompleted { TenantId = water, Products = ["waterworks"] });
        await harness.Bus.Publish(new TenantCreationCompleted { TenantId = water, Products = ["waterworks"] });
        await harness.Bus.Publish(new TenantCreationCompleted { TenantId = both, Products = ["hrms", "WaterWorks"] });
        await harness.Bus.Publish(new TenantCreationCompleted { TenantId = hris, Products = ["hrms"] });
        await harness.Bus.Publish(new TenantCreationCompleted { TenantId = older });
        await harness.Bus.Publish(new TenantCreationCompleted { TenantId = again, Products = ["hrms", "waterworks"], HrisOnly = true });
        await harness.InactivityTask;

        (await SeededAsync(database, both)).Should().Be(Complete);
        (await SeededAsync(database, water)).Item2.Should().BeGreaterThan(0);
        foreach (var other in new[] { hris, older, again }) (await SeededAsync(database, other)).Should().Be(Nothing);
    }

    [Fact]
    public async Task ACompanyThatTakesWaterWorksLater_GetsItsStartingDataThen()
    {
        var database = new TestDatabase();
        var (taken, without, lapsed) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var plans = new Plans { Of = { [taken] = Plan(true), [without] = Plan(false), [lapsed] = Plan(true, SubscriptionAccessMode.ReadOnly) } };
        await using var host = Host(database, plans);
        var harness = host.GetRequiredService<ITestHarness>();
        await harness.Start();

        await harness.Bus.Publish(new SubscriptionChanged { TenantIds = [taken, without, lapsed] });
        (await harness.GetConsumerHarness<SubscriptionChangedWorker>().Consumed.Any<SubscriptionChanged>(x => x.Exception is null)).Should().BeTrue();

        (await SeededAsync(database, taken)).Should().Be(Complete);
        (await SeededAsync(database, without)).Should().Be(Nothing);
        (await SeededAsync(database, lapsed)).Should().Be(Nothing);
        plans.Dropped.Should().Equal(taken, without, lapsed);
    }

    [Fact]
    public async Task WhenThePlanCannotBeRead_NothingIsAssumed_TheOthersGoOn_AndTheMessageFailsToBeTriedAgain()
    {
        var database = new TestDatabase();
        var (unknown, taken) = (Guid.NewGuid(), Guid.NewGuid());
        var plans = new Plans { Of = { [unknown] = EntitlementSnapshot.Unrestricted(unknown) with { Status = "Unavailable" }, [taken] = Plan(true) } };
        await using var host = Host(database, plans);
        var harness = host.GetRequiredService<ITestHarness>();
        await harness.Start();

        await harness.Bus.Publish(new SubscriptionChanged { TenantIds = [unknown, taken] });
        (await harness.GetConsumerHarness<SubscriptionChangedWorker>().Consumed.Any<SubscriptionChanged>(x => x.Exception is not null)).Should().BeTrue();

        (await SeededAsync(database, unknown)).Should().Be(Nothing);
        (await SeededAsync(database, taken)).Should().Be(Complete);
    }

    [Fact]
    public async Task OnStart_LocationsAlreadySetUp_GetWhatANewReleaseAdded_AndOthersAreLeftAlone()
    {
        var database = new TestDatabase();
        await using var host = Host(database, new Plans());
        var locations = host.GetRequiredService<LocationInitializer>();
        var (old, second, failed) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        foreach (var id in new[] { old, second, failed })
        {
            await locations.InitializeAsync(id, default);
            await using var db = database.Create(new FakeTenantProvider(id));
            db.FeeTypes.RemoveRange(db.FeeTypes);
            var profile = await db.LocationProfiles.SingleAsync();
            profile.SeedVersion = SeedDefaults.Version - 1;
            if (id == failed) profile.SetupState = LocationSetupState.Failed;
            await db.SaveChangesAsync();
        }

        using var worker = new LocationCatchUpWorker(host.GetRequiredService<IServiceScopeFactory>(), locations, host.GetRequiredService<ILogger<LocationCatchUpWorker>>());
        await worker.StartAsync(default);
        await worker.ExecuteTask!;

        async Task<(int, int)> Now(Guid id) { await using var db = database.Create(new FakeTenantProvider(id)); return ((await db.LocationProfiles.SingleAsync()).SeedVersion, await db.FeeTypes.CountAsync()); }
        (await Now(old)).Should().Be((SeedDefaults.Version, SeedDefaults.FeeTypes.Count));
        (await Now(second)).Should().Be((SeedDefaults.Version, SeedDefaults.FeeTypes.Count));
        (await Now(failed)).Should().Be((SeedDefaults.Version - 1, 0));
    }

    /// <summary>On real MySQL, and on a real RabbitMQ when WATERWORKS_TEST_RABBIT names one too; otherwise it does nothing.</summary>
    [Fact]
    public async Task MySql_TwoMessagesAboutANewCompanyAtOnce_SetItUpOnce()
    {
        if (MySqlTestDatabase.ServerConnection is null || Environment.GetEnvironmentVariable("WATERWORKS_TEST_RABBIT") is not { Length: > 0 } rabbit) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        var companies = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToList();
        var plans = new Plans();
        foreach (var id in companies) plans.Of[id] = Plan(true);
        await using var host = Host(database, plans, x =>
        {
            x.AddWaterWorksConsumers();
            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(new Uri(rabbit));
                cfg.UseMessageRetry(r => r.Interval(10, TimeSpan.FromSeconds(1)));
                cfg.ConfigureEndpoints(context);
            });
        });
        var bus = host.GetRequiredService<IBusControl>();
        await bus.StartAsync(new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token);
        try
        {
            await Task.WhenAll(companies.SelectMany(id => new[]
            {
                bus.Publish(new TenantCreationCompleted { TenantId = id, Products = ["waterworks"] }),
                bus.Publish(new SubscriptionChanged { TenantIds = [id] }),
            }));
            for (var i = 0; i < 60 && !(await Task.WhenAll(companies.Select(id => SeededAsync(database, id)))).All(s => s == Complete); i++) await Task.Delay(500);
            await Task.Delay(3000); // any late retry has run
            foreach (var id in companies) (await SeededAsync(database, id)).Should().Be(Complete);
        }
        finally { await bus.StopAsync(); }
    }
}
