using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Tests.Api;

/// <summary>A location nobody set up, used from a page other than the one that offers the setup.</summary>
public class LocationReadyApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<T> InAsync<T>(Guid tenant, Func<WaterWorksContext, Task<T>> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantProvider>().SetTenantId(tenant);
        return await work(scope.ServiceProvider.GetRequiredService<WaterWorksContext>());
    }

    [Fact]
    public async Task ItsFirstRequest_GivesItsStartingData_AndKeepsWhatWasEnteredByHand()
    {
        factory.Entitlements.Snapshot = null;
        var tenant = Guid.NewGuid();
        var (classification, route) = await InAsync(tenant, async db =>
        {
            var c = new Classification { Code = "R", Name = "Residential" };
            var r = new WaterWorks.Domain.Entities.Route { Code = "R1", Name = "Route 1", Zone = new Zone { Code = "Z1", Name = "Zone 1", Barangay = new Barangay { Code = "B1", Name = "Barangay 01" } } };
            db.AddRange(c, r, new FeeType { Code = "CF", Name = "Connection Fee" }, new PaymentChannel { Code = "G", Name = "gcash" });
            await db.SaveChangesAsync();
            return (c.Id, r.Id);
        });
        var clerk = factory.ClientFor(tenant, "waterworks:Service Application:View", "waterworks:Service Application:Create");

        // A page asks several things at once; the clerk may not press "Set up this location".
        var calls = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => clerk.GetAsync("/api/v1/applications")));
        calls.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        var response = await clerk.PostAsJsonAsync("/api/v1/applications", new { applicantName = "Junnel", classificationId = classification, routeId = route });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("applicationNumber").GetString().Should().Be("SA-000001");
        await InAsync(tenant, async db =>
        {
            (await db.LocationProfiles.SingleAsync()).SetupState.Should().Be(LocationSetupState.Completed);
            (await db.Classifications.Select(c => c.Code).ToListAsync()).Should().BeEquivalentTo("R", "COM", "IND", "GOV");
            (await db.FeeTypes.CountAsync()).Should().Be(SeedDefaults.FeeTypes.Count);
            (await db.PaymentChannels.CountAsync()).Should().Be(SeedDefaults.PaymentChannels.Count);
            (await db.NumberSeries.CountAsync()).Should().Be(SeedDefaults.NumberSeries.Count);
            return true;
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALapsedOrUnreadablePlan_WritesNothing_AndTheRequestGoesOn(bool lapsed)
    {
        var tenant = Guid.NewGuid();
        var plan = EntitlementSnapshot.Unrestricted(tenant);
        factory.Entitlements.Snapshot = lapsed ? plan with { AccessMode = SubscriptionAccessMode.ReadOnly } : plan with { Status = "Unavailable" };
        try
        {
            await factory.ClientFor(tenant, "waterworks:Service Application:View").GetAsync("/api/v1/applications");
            (await InAsync(tenant, db => db.LocationProfiles.CountAsync())).Should().Be(0);
        }
        finally { factory.Entitlements.Snapshot = null; }
    }
}
