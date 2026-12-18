using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class ApprovalsApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApprovalsApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    private static async Task<JsonElement> DataOf(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");

    [Fact]
    public async Task TheRules_AreSavedWithTheSettingsPermission_AndTheInboxNeedsAnApprovalRight()
    {
        var tenant = Guid.NewGuid();
        var manager = _factory.ClientFor(tenant, "waterworks:Location Settings:View", "waterworks:Location Settings:Edit");

        var saved = await manager.PutAsJsonAsync("/api/v1/approvals/rules", new { secondApprovalAmount = 5000, reminderHours = 24 });
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var rules = await DataOf(await manager.GetAsync("/api/v1/approvals/rules"));
        (rules.GetProperty("secondApprovalAmount").GetDecimal(), rules.GetProperty("reminderHours").GetInt32()).Should().Be((5000m, 24));
        (await manager.PutAsJsonAsync("/api/v1/approvals/rules", new { secondApprovalAmount = 5000, reminderHours = 0 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await manager.GetAsync("/api/v1/approvals/inbox")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var approver = _factory.ClientFor(tenant, "waterworks:Adjustment:Approve");
        var inbox = await DataOf(await approver.GetAsync("/api/v1/approvals/inbox"));
        inbox.GetProperty("count").GetInt32().Should().Be(0);
        (await _factory.ClientFor(tenant, "waterworks:Adjustment:View").PutAsJsonAsync("/api/v1/approvals/rules", new { secondApprovalAmount = 1, reminderHours = 1 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
