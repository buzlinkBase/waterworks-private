using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class ApplicationsApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    private static readonly string[] Setup =
    [
        "waterworks:Location Settings:View", "waterworks:Location Settings:Edit", "waterworks:Structure:View", "waterworks:Structure:Create", "waterworks:Master Data:View",
    ];

    public ApplicationsApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    private static async Task<JsonElement> DataOf(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");

    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await DataOf(response);
    }

    [Fact]
    public async Task EachStepOfANewConnection_NeedsItsOwnPermission_OverHttp()
    {
        var tenant = Guid.NewGuid();
        var m = _factory.ClientFor(tenant, Setup);
        await Ok(m.PostAsync("/api/v1/location/setup", null));
        var barangay = await Ok(m.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "B", name = "Poblacion", isActive = true }));
        var zone = await Ok(m.PostAsJsonAsync("/api/v1/structure/zones", new { barangayId = barangay.GetProperty("id"), code = "Z", name = "Zone 1", isActive = true }));
        var route = await Ok(m.PostAsJsonAsync("/api/v1/structure/routes", new { zoneId = zone.GetProperty("id"), code = "R", name = "Route A", isActive = true }));
        var classification = (await Ok(m.GetAsync("/api/v1/masterdata/classifications")))[0];

        var manager = _factory.ClientFor(tenant, "waterworks:Service Application:View", "waterworks:Service Application:Manage", "waterworks:Service Application:Approve");
        var clerk = _factory.ClientFor(tenant, "waterworks:Service Application:View", "waterworks:Service Application:Create");
        var technician = _factory.ClientFor(tenant, "waterworks:Service Application:View", "waterworks:Service Application:Inspect", "waterworks:Service Application:Install");

        (await clerk.PostAsJsonAsync("/api/v1/applications/fees", new { feeTypeId = Guid.NewGuid(), amount = 1500 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var feeType = (await Ok(m.GetAsync("/api/v1/masterdata/fee-types")))[0];
        await Ok(manager.PostAsJsonAsync("/api/v1/applications/fees", new { feeTypeId = feeType.GetProperty("id"), amount = 1500, isActive = true }));

        var app = await Ok(clerk.PostAsJsonAsync("/api/v1/applications", new { applicantName = "Maria Santos", classificationId = classification.GetProperty("id"), routeId = route.GetProperty("id") }));
        var id = app.GetProperty("id").GetGuid();
        (app.GetProperty("applicationNumber").GetString(), app.GetProperty("feesTotal").GetDecimal()).Should().Be(("SA-000001", 1500m));

        (await clerk.PostAsJsonAsync($"/api/v1/applications/{id}/inspect", new { passed = true, notes = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await Ok(technician.PostAsJsonAsync($"/api/v1/applications/{id}/inspect", new { passed = true, notes = "Ready" }));
        (await technician.PostAsync($"/api/v1/applications/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var approved = await Ok(manager.PostAsync($"/api/v1/applications/{id}/approve", null));
        (approved.GetProperty("status").GetString(), approved.GetProperty("feesPaid").GetBoolean()).Should().Be(("Approved", false));

        var early = await technician.PostAsJsonAsync($"/api/v1/applications/{id}/install", new { meterId = Guid.NewGuid(), initialReading = 0 });
        early.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DataOf(early)).GetProperty("detail").GetString().Should().Contain("fees are not paid yet");
        (await _factory.ClientFor(Guid.NewGuid(), "waterworks:Service Application:View").GetAsync($"/api/v1/applications/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
