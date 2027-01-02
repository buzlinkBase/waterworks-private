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
    public async Task Penalties_AreListedAddedChangedAndCloned_WithTheSettingsPermissions_AndABadValueIs400()
    {
        var tenant = Guid.NewGuid();
        var manager = _factory.ClientFor(tenant, "waterworks:Location Settings:View", "waterworks:Location Settings:Edit");
        var viewer = _factory.ClientFor(tenant, "waterworks:Location Settings:View");

        var seeded = (await (await manager.GetAsync("/api/v1/penalties")).Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");
        seeded.EnumerateArray().Select(p => (p.GetProperty("name").GetString(), p.GetProperty("value").GetDecimal())).Should().Equal(("Late payment charge", 5m));

        var body = new { name = "Late fee", isEnabled = true, method = "Percent", value = 10, graceDays = 5, recurrence = "Once", capPercent = (decimal?)null, labelTemplate = "{name} for {bill}" };
        (await viewer.PostAsJsonAsync("/api/v1/penalties", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var saved = await manager.PostAsJsonAsync("/api/v1/penalties", body);
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var id = (await saved.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data").GetProperty("id").GetGuid();

        var list = (await (await viewer.GetAsync("/api/v1/penalties")).Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");
        list.GetArrayLength().Should().Be(2);
        list.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == id).GetProperty("graceDays").GetInt32().Should().Be(5);

        (await manager.PutAsJsonAsync($"/api/v1/penalties/{id}", body with { value = 500 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await manager.PutAsJsonAsync($"/api/v1/penalties/{id}", body with { labelTemplate = "{nope}" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await manager.PostAsJsonAsync("/api/v1/penalties", body)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "names are unique");

        var copy = await manager.PostAsync($"/api/v1/penalties/{id}/clone", null);
        copy.StatusCode.Should().Be(HttpStatusCode.OK);
        var made = (await copy.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");
        (made.GetProperty("name").GetString(), made.GetProperty("isEnabled").GetBoolean()).Should().Be(("Late fee (copy)", false));

        (await _factory.ClientFor(Guid.NewGuid(), "waterworks:Location Settings:View").GetAsync("/api/v1/penalties")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
