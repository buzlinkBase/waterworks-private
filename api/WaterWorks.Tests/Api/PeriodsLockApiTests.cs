using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class PeriodsLockApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public PeriodsLockApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    [Fact]
    public async Task ReopeningNeedsAReason_OverHttp_AndTheLockPermission()
    {
        var tenant = Guid.NewGuid();
        var manager = _factory.ClientFor(tenant, "waterworks:Location Settings:Edit", "waterworks:Billing Schedule:View", "waterworks:Billing Schedule:Create", "waterworks:Billing Schedule:Lock");
        (await manager.PostAsync("/api/v1/location/setup", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var period = (await (await manager.PostAsJsonAsync("/api/v1/periods", new { year = 2026, month = 11 })).Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");
        var id = period.GetProperty("id").GetGuid();

        (await manager.PostAsync($"/api/v1/periods/{id}/lock", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var silent = await manager.PostAsJsonAsync($"/api/v1/periods/{id}/unlock", new { reason = "" });
        silent.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var open = await manager.PostAsJsonAsync($"/api/v1/periods/{id}/unlock", new { reason = "Correction" });
        (await open.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data").GetProperty("unlockReason").GetString().Should().Be("Correction");

        var viewer = _factory.ClientFor(tenant, "waterworks:Billing Schedule:View");
        (await viewer.PostAsJsonAsync($"/api/v1/periods/{id}/unlock", new { reason = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await manager.DeleteAsync($"/api/v1/periods/{id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden, "removing needs its own permission");
        var remover = _factory.ClientFor(tenant, "waterworks:Billing Schedule:Delete");
        (await remover.DeleteAsync($"/api/v1/periods/{id}")).IsSuccessStatusCode.Should().BeTrue();
        (await manager.GetAsync($"/api/v1/periods/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
