using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WaterWorks.Core.Setup;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;
using WaterWorks.Tests.Api;
using WaterWorks.Tests.Penalties;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Setup;

public class LocationResetTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task OutsideDevelopment_ItDoesNotExist()
    {
        factory.Entitlements.Snapshot = null;
        var tenant = Guid.NewGuid();
        (await factory.ClientFor(tenant, "waterworks:Location Settings:View").PostAsync("/api/v1/development/purge-and-reseed", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.ClientFor(tenant, "waterworks:Location Settings:Edit").PostAsync("/api/v1/development/purge-and-reseed", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("true", true), InlineData("false", false), InlineData(null, false)]
    public async Task OnAServer_ItIsThereOnlyWhileTheSettingIsOn(string? setting, bool on)
    {
        var reset = new FakeReset();
        await using var server = factory.WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            if (setting is not null) b.UseSetting("Development:AllowPurge", setting);
            b.ConfigureTestServices(s => s.AddScoped<ILocationResetService>(_ => reset));
        });
        HttpClient For(string permission)
        {
            var client = server.CreateClient();
            client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
            client.DefaultRequestHeaders.Add("X-Test-Tenant", Guid.NewGuid().ToString());
            client.DefaultRequestHeaders.Add("X-Test-Permissions", permission);
            return client;
        }

        var editor = For("waterworks:Location Settings:Edit");
        (await editor.GetStringAsync("/api/v1/development")).Should().Contain($"\"purgeEnabled\":{(on ? "true" : "false")}");
        (await editor.PostAsync("/api/v1/development/purge-and-reseed", null)).StatusCode.Should().Be(on ? HttpStatusCode.OK : HttpStatusCode.NotFound);
        (await For("waterworks:Location Settings:View").PostAsync("/api/v1/development/purge-and-reseed", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        reset.Calls.Should().Be(on ? 1 : 0);
    }

    private sealed class FakeReset : ILocationResetService
    {
        public int Calls;
        public Task<LocationResetResult> PurgeAndReseedAsync(CancellationToken token) { Calls++; return Task.FromResult(new LocationResetResult(0, LocationStatus.NotStarted)); }
    }

    [Fact]
    public void EveryTable_IsEmptiedBeforeTheOnesItPointsTo()
    {
        using var db = new TestDatabase().Create(new FakeTenantProvider(Guid.NewGuid()));
        var order = LocationResetService.DependentsFirst(db.Model).ToList();

        order.Should().HaveCountGreaterThan(40).And.OnlyHaveUniqueItems();
        foreach (var type in order)
            foreach (var key in type.GetForeignKeys().Where(f => f.PrincipalEntityType != type && order.Contains(f.PrincipalEntityType)))
                order.IndexOf(type).Should().BeLessThan(order.IndexOf(key.PrincipalEntityType), $"{type.ClrType.Name} points to {key.PrincipalEntityType.ClrType.Name}");
    }

    // The deletes are SQL, which in-memory EF can't run.
    [Fact]
    public async Task OnMySql_TheLocationStartsAgain_AndAnotherKeepsEverything()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;
        await using var database = await MySqlTestDatabase.CreateAsync();
        var mine = await PenaltyTests.SetUpAsync(existing: await Location.CreateAsync(database, Guid.Parse("66666666-0000-0000-0000-000000000041")));
        var other = await PenaltyTests.SetUpAsync(existing: await Location.CreateAsync(database, Guid.Parse("66666666-0000-0000-0000-000000000042")));
        var othersRows = await CountAsync(other.L.Db);
        var l = mine.L;
        l.Db.Barangays.Add(new Barangay { Code = "OLD", Name = "Old", DeletedAt = DateTime.UtcNow });
        await l.Db.SaveChangesAsync();

        // A setup that fails takes the deletes back.
        var before = await CountAsync(l.Db);
        var failing = () => Reset(l, new Failing()).PurgeAndReseedAsync(default);
        await failing.Should().ThrowAsync<WaterWorks.Core.Common.RuleException>();
        l.Db.ChangeTracker.Clear();
        (await CountAsync(l.Db)).Should().Be(before);

        var result = await Reset(l, new LocationSetupService(l.Uow, l.Tenant, TimeProvider.System, NullLogger<LocationSetupService>.Instance)).PurgeAndReseedAsync(default);

        result.Deleted.Should().Be(before);
        result.Status.SeedVersion.Should().Be(SeedDefaults.Version);
        (await l.Db.Classifications.OrderBy(c => c.SortOrder).Select(c => c.Code).ToListAsync()).Should().Equal(SeedDefaults.Classifications.Select(c => c.Code));
        (await l.Db.Barangays.IgnoreQueryFilters().CountAsync(b => b.TenantId == l.Tenant.TenantId)).Should().Be(0, "rows marked as deleted go too");
        (await l.Db.Consumers.CountAsync() + await l.Db.Bills.CountAsync() + await l.Db.LedgerEntries.CountAsync()).Should().Be(0);
        (await l.Db.SharedChanges.SingleAsync()).Message.Should().Contain("\"Deleted\":true");
        (await CountAsync(other.L.Db)).Should().Be(othersRows);
        await l.DisposeAsync(); await other.L.DisposeAsync();
    }

    private static LocationResetService Reset(Location l, ILocationSetupService setup) => new(l.Uow, l.Tenant, setup, NullLogger<LocationResetService>.Instance);

    private sealed class Failing : ILocationSetupService
    {
        public Task<LocationStatus> GetStatusAsync(CancellationToken token) => Task.FromResult(LocationStatus.NotStarted);
        public Task<LocationStatus> SetupAsync(CancellationToken token) => Task.FromResult(LocationStatus.NotStarted);
    }

    private static async Task<int> CountAsync(WaterWorksContext db)
    {
        var count = typeof(LocationResetTests).GetMethod(nameof(CountOfAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var total = 0;
        foreach (var type in LocationResetService.DependentsFirst(db.Model)) total += await (Task<int>)count.MakeGenericMethod(type.ClrType).Invoke(null, [db])!;
        return total;
    }

    private static Task<int> CountOfAsync<T>(WaterWorksContext db) where T : class
    {
        var tenant = db.CurrentTenantId;
        return db.Set<T>().IgnoreQueryFilters().CountAsync(e => EF.Property<Guid>(e, "TenantId") == tenant);
    }
}
