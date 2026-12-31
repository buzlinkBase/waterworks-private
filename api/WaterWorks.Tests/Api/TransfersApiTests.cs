using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class TransfersApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    private static readonly object Rules = new
    {
        inspection = "NewSiteOnly", approval = "Always", unpaid = "OverdueOnly", allowException = true, payChargesFirst = true, relocationFee = 100, transferFee = 300,
        allowDisconnected = false, chargeUsageAtMove = false, documents = new[] { "Valid ID" }, documentsRequired = false,
    };

    public TransfersApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    [Fact]
    public async Task EachStep_NeedsItsOwnPermission_AndTheRulesFollowTheSettingsPermissions()
    {
        var tenant = Guid.NewGuid();
        const string View = "waterworks:Service Application:View";
        var clerk = _factory.ClientFor(tenant, View, "waterworks:Service Application:Create");
        var crew = _factory.ClientFor(tenant, View, "waterworks:Service Application:Inspect", "waterworks:Service Application:Install");
        var manager = _factory.ClientFor(tenant, View, "waterworks:Service Application:Approve");
        var settings = _factory.ClientFor(tenant, "waterworks:Location Settings:View", "waterworks:Location Settings:Edit");
        var path = $"/api/v1/transfers/{Guid.NewGuid()}";

        async Task Expect(HttpStatusCode code, params Task<HttpResponseMessage>[] calls)
        {
            foreach (var call in calls) (await call).StatusCode.Should().Be(code);
        }
        await Expect(HttpStatusCode.Forbidden,
            crew.PostAsJsonAsync("/api/v1/transfers", new { consumerId = Guid.NewGuid(), kind = "Relocation", reason = "x" }), crew.PostAsync($"{path}/cancel", null), clerk.PostAsync($"{path}/approve", null), clerk.PostAsJsonAsync($"{path}/inspect", new { passed = true }),
            manager.PostAsJsonAsync($"{path}/move", new { }), manager.GetAsync($"{path}/move-preview"), settings.GetAsync("/api/v1/transfers"), clerk.PutAsJsonAsync("/api/v1/transfers/rules", Rules));
        await Expect(HttpStatusCode.NotFound,
            clerk.PostAsync($"{path}/cancel", null), clerk.PutAsJsonAsync($"{path}/documents", new { documents = new[] { "Valid ID" } }), manager.PostAsync($"{path}/approve", null),
            crew.PostAsJsonAsync($"{path}/inspect", new { passed = true, notes = "x" }), crew.PostAsJsonAsync($"{path}/move", new { }), crew.GetAsync($"{path}/move-preview?reading=5&otherMeter=true"));
        await Expect(HttpStatusCode.OK, clerk.GetAsync("/api/v1/transfers?status=Open"), clerk.GetAsync("/api/v1/transfers/rules"));

        var saved = await settings.PutAsJsonAsync("/api/v1/transfers/rules", Rules);
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var rules = (await (await settings.GetAsync("/api/v1/transfers/rules")).Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");
        (rules.GetProperty("unpaid").GetString(), rules.GetProperty("transferFee").GetDecimal()).Should().Be(("OverdueOnly", 300m));
    }
}
