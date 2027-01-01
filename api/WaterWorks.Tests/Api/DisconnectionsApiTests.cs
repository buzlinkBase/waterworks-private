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

        // Notices, reasons and undo belong to whoever lists; visits and the last charge to the crew; the crew sheet to anyone who sees orders.
        var id = Guid.NewGuid();
        (await crew.GetAsync("/api/v1/disconnections/notices")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lister.GetAsync("/api/v1/disconnections/notices")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await crew.PostAsJsonAsync("/api/v1/disconnections/notices/print", new { consumerIds = new[] { id } })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lister.PostAsJsonAsync("/api/v1/disconnections/notices/print", new { consumerIds = new[] { id } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await crew.GetAsync("/api/v1/disconnections/crew-sheet")).StatusCode.Should().Be(HttpStatusCode.BadRequest, "there is nothing to print");
        var blank = await crew.GetAsync("/api/v1/disconnections/application-form");
        (blank.StatusCode, blank.Content.Headers.ContentType!.MediaType).Should().Be((HttpStatusCode.OK, "application/pdf"));
        (await settings.GetAsync("/api/v1/disconnections/application-form")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.GetAsync($"/api/v1/disconnections/orders/{id}/application-form")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await settings.GetAsync($"/api/v1/disconnections/orders/{id}/application-form")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.PostAsJsonAsync($"/api/v1/disconnections/consumers/{id}/orders", new { reason = "Violation", notes = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lister.PostAsJsonAsync($"/api/v1/disconnections/consumers/{id}/orders", new { reason = "Violation", notes = "x" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await lister.PostAsync($"/api/v1/disconnections/consumers/{id}/request-reconnection", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await lister.GetAsync($"/api/v1/disconnections/orders/{id}/final-charge?reading=5")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.GetAsync($"/api/v1/disconnections/orders/{id}/final-charge?reading=5")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await lister.PostAsJsonAsync($"/api/v1/disconnections/orders/{id}/visits", new { result = "NobodyHome" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.PostAsJsonAsync($"/api/v1/disconnections/orders/{id}/visits", new { result = "NobodyHome" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await crew.PostAsync($"/api/v1/disconnections/orders/{id}/undo-reconnection", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Promises to pay: whoever sees orders sees them, whoever lists records and cancels them.
        (await crew.GetAsync("/api/v1/payment-promises")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await DataOf(await lister.GetAsync("/api/v1/payment-promises/limit"))).GetProperty("daysAhead").GetInt32().Should().Be(30);
        (await crew.GetAsync("/api/v1/payment-promises/limit")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await settings.GetAsync("/api/v1/payment-promises")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crew.PostAsJsonAsync($"/api/v1/payment-promises/consumers/{id}", new { promisedOn = "2027-01-05", amount = 1 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lister.PostAsJsonAsync($"/api/v1/payment-promises/consumers/{id}", new { promisedOn = "2027-01-05", amount = 1 })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await crew.PostAsync($"/api/v1/payment-promises/{id}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lister.PostAsync($"/api/v1/payment-promises/{id}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var saved = await settings.PutAsJsonAsync("/api/v1/disconnections/rules", new { minAmount = 200, reconnectionFee = 150 });
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        (await DataOf(await settings.GetAsync("/api/v1/disconnections/rules"))).GetProperty("reconnectionFee").GetDecimal().Should().Be(150m);
    }
}
