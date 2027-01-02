using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class ReportsApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task WhoeverSeesReports_MayNarrowThemToARoute_WithoutSeeingTheSetup()
    {
        factory.Entitlements.Snapshot = null;
        var tenant = Guid.NewGuid();
        var setup = factory.ClientFor(tenant, "waterworks:Structure:View", "waterworks:Structure:Create");
        var cashier = factory.ClientFor(tenant, "waterworks:Water Reports:View");
        async Task<JsonElement> Data(Task<HttpResponseMessage> call)
        {
            var r = await call;
            r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
            return (await r.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");
        }
        var barangay = (await Data(setup.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "B1", name = "Poblacion", isActive = true }))).GetProperty("id").GetGuid();
        var zone = (await Data(setup.PostAsJsonAsync("/api/v1/structure/zones", new { barangayId = barangay, code = "Z1", name = "Zone 1", isActive = true }))).GetProperty("id").GetGuid();
        var route = (await Data(setup.PostAsJsonAsync("/api/v1/structure/routes", new { zoneId = zone, code = "R1", name = "Route A", isActive = true }))).GetProperty("id").GetGuid();

        (await cashier.GetAsync("/api/v1/structure/routes")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await setup.GetAsync("/api/v1/reports/routes")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Data(cashier.GetAsync("/api/v1/reports/routes"))).EnumerateArray().Single().GetProperty("id").GetGuid().Should().Be(route);
        (await Data(cashier.GetAsync($"/api/v1/reports/delinquent?zoneId={zone}&routeId={route}"))).GetProperty("subtitle").GetString().Should().EndWith("0 consumers · Zone 1 · Route A");
    }
}
