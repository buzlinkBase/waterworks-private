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

        var saved = await manager.PutAsJsonAsync("/api/v1/approvals/rules", new { ownerAdminOverride = true, reminderHours = 24 });
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var rules = await DataOf(await manager.GetAsync("/api/v1/approvals/rules"));
        (rules.GetProperty("ownerAdminOverride").GetBoolean(), rules.GetProperty("reminderHours").GetInt32()).Should().Be((true, 24));
        (await manager.PutAsJsonAsync("/api/v1/approvals/rules", new { ownerAdminOverride = true, reminderHours = 0 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await manager.GetAsync("/api/v1/approvals/inbox")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var approver = _factory.ClientFor(tenant, "waterworks:Adjustment:Approve");
        var inbox = await DataOf(await approver.GetAsync("/api/v1/approvals/inbox"));
        inbox.GetProperty("count").GetInt32().Should().Be(0);
        (await _factory.ClientFor(tenant, "waterworks:Adjustment:View").PutAsJsonAsync("/api/v1/approvals/rules", new { ownerAdminOverride = false, reminderHours = 1 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AWorkflow_IsAddedListedAndRemoved_WithTheSettingsPermission()
    {
        var tenant = Guid.NewGuid();
        var manager = _factory.ClientFor(tenant, "waterworks:Location Settings:View", "waterworks:Location Settings:Edit");
        var body = new
        {
            type = "Memo", name = "Large memos", minAmount = 1000, isActive = true,
            steps = new[] { new { minApprovals = 1, noteRequired = false, approvers = new[] { new { kind = "Permission", permissionAction = "ApproveLarge" } } } },
        };

        var created = await manager.PostAsJsonAsync("/api/v1/approvals/workflows", body);
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var id = (await DataOf(created)).GetProperty("id").GetGuid();
        (await DataOf(await manager.GetAsync("/api/v1/approvals/workflows"))).GetArrayLength().Should().Be(1);

        (await _factory.ClientFor(tenant, "waterworks:Adjustment:Approve").PostAsJsonAsync("/api/v1/approvals/workflows", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await manager.DeleteAsync($"/api/v1/approvals/workflows/{id}")).IsSuccessStatusCode.Should().BeTrue();
        (await DataOf(await manager.GetAsync("/api/v1/approvals/workflows"))).GetArrayLength().Should().Be(0);
    }
}
