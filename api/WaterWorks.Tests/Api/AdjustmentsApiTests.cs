using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class AdjustmentsApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    private static readonly string[] Setup =
    [
        "waterworks:Location Settings:View", "waterworks:Location Settings:Edit", "waterworks:Structure:View", "waterworks:Structure:Create",
        "waterworks:Master Data:View", "waterworks:Consumer:View", "waterworks:Consumer:Create",
    ];

    public AdjustmentsApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    private static async Task<JsonElement> DataOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");

    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await DataOf(response);
    }

    [Fact]
    public async Task AskingAndDeciding_AreSeparatePeople_OverHttp()
    {
        var tenant = Guid.NewGuid();
        var m = _factory.ClientFor(tenant, Setup);
        await Ok(m.PostAsync("/api/v1/location/setup", null));
        var barangay = await Ok(m.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "B", name = "Poblacion", isActive = true }));
        var zone = await Ok(m.PostAsJsonAsync("/api/v1/structure/zones", new { barangayId = barangay.GetProperty("id"), code = "Z", name = "Zone 1", isActive = true }));
        var route = await Ok(m.PostAsJsonAsync("/api/v1/structure/routes", new { zoneId = zone.GetProperty("id"), code = "R", name = "Route A", isActive = true }));
        var classification = (await Ok(m.GetAsync("/api/v1/masterdata/classifications")))[0];
        var consumerId = (await Ok(m.PostAsJsonAsync("/api/v1/consumers", new { name = "Ana Reyes", classificationId = classification.GetProperty("id"), routeId = route.GetProperty("id") }))).GetProperty("id").GetGuid();

        var clerk = _factory.ClientFor(tenant, "waterworks:Adjustment:View", "waterworks:Adjustment:Request");
        var manager = _factory.ClientFor(tenant, "waterworks:Adjustment:View", "waterworks:Adjustment:Approve");

        var request = await Ok(clerk.PostAsJsonAsync("/api/v1/adjustments", new { consumerId, kind = "Debit", category = "Other", amount = 40, reason = "Missed fee" }));
        var id = request.GetProperty("id").GetGuid();
        (await clerk.PostAsync($"/api/v1/adjustments/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await manager.PostAsJsonAsync("/api/v1/adjustments", new { consumerId, kind = "Debit", category = "Other", amount = 1, reason = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var approved = await Ok(manager.PostAsync($"/api/v1/adjustments/{id}/approve", null));
        (approved.GetProperty("status").GetString(), approved.GetProperty("memoNumber").GetString()).Should().Be(("Approved", "DM-000001"));
        (await Ok(clerk.GetAsync("/api/v1/adjustments?status=Approved"))).GetProperty("total").GetInt32().Should().Be(1);
        (await _factory.ClientFor(Guid.NewGuid(), "waterworks:Adjustment:View").GetAsync($"/api/v1/adjustments/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
