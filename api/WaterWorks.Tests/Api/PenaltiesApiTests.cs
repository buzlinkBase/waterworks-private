using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class PenaltiesApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public PenaltiesApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    [Fact]
    public async Task TheRule_IsReadAndSaved_WithTheSettingsPermissions_AndABadValueIs400()
    {
        var tenant = Guid.NewGuid();
        var manager = _factory.ClientFor(tenant, "waterworks:Location Settings:View", "waterworks:Location Settings:Edit");
        var viewer = _factory.ClientFor(tenant, "waterworks:Location Settings:View");

        var off = (await (await manager.GetAsync("/api/v1/penalties/rule")).Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");
        off.GetProperty("isEnabled").GetBoolean().Should().BeFalse();

        var body = new { isEnabled = true, method = "Percent", value = 10, graceDays = 5, recurrence = "Once", capPercent = (decimal?)null };
        (await viewer.PutAsJsonAsync("/api/v1/penalties/rule", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var saved = await manager.PutAsJsonAsync("/api/v1/penalties/rule", body);
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        (await (await viewer.GetAsync("/api/v1/penalties/rule")).Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data").GetProperty("graceDays").GetInt32().Should().Be(5);

        (await manager.PutAsJsonAsync("/api/v1/penalties/rule", body with { value = 500 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _factory.ClientFor(Guid.NewGuid(), "waterworks:Location Settings:View").GetAsync("/api/v1/penalties/rule")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
