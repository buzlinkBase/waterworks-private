using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class DisconnectionsApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public DisconnectionsApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    private static async Task<JsonElement> DataOf(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");

    [Fact]
    public async Task EachStep_NeedsItsOwnPermission_AndTheRulesFollowTheSettingsPermissions()
    {
        var tenant = Guid.NewGuid();
        var lister = _factory.ClientFor(tenant, "waterworks:Disconnection:View", "waterworks:Disconnection:Request");
        var manager = _factory.ClientFor(tenant, "waterworks:Disconnection:View", "waterworks:Disconnection:Approve");
        var crew = _factory.ClientFor(tenant, "waterworks:Disconnection:View", "waterworks:Disconnection:Execute");
        var settings = _factory.ClientFor(tenant, "waterworks:Location Settings:View", "waterworks:Location Settings:Edit");

        (await manager.GetAsync("/api/v1/disconnections/candidates")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lister.PostAsJsonAsync("/api/v1/disconnections/orders", new { consumerIds = Array.Empty<Guid>() })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await lister.PostAsync($"/api/v1/disconnections/orders/{Guid.NewGuid()}/approve", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await manager.PostAsync($"/api/v1/disconnections/orders/{Guid.NewGuid()}/approve", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await manager.PostAsJsonAsync($"/api/v1/disconnections/orders/{Guid.NewGuid()}/disconnect", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.PostAsJsonAsync($"/api/v1/disconnections/orders/{Guid.NewGuid()}/disconnect", new { })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await (await lister.GetAsync("/api/v1/disconnections/candidates")).Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data").GetArrayLength().Should().Be(0);

        var saved = await settings.PutAsJsonAsync("/api/v1/disconnections/rules", new { minAmount = 200, reconnectionFee = 150 });
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        (await DataOf(await settings.GetAsync("/api/v1/disconnections/rules"))).GetProperty("reconnectionFee").GetDecimal().Should().Be(150m);
    }
}
