using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WaterWorks.Api.Notifications;

namespace WaterWorks.Tests.Api;

public class MaintenanceApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public MaintenanceApiTests(ApiFactory factory) { _factory = factory; _factory.Entitlements.Snapshot = null; }

    private static async Task<JsonElement> Data(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("data");
    }

    private static string Job(string action) => $"waterworks:Job Order:{action}";

    [Fact]
    public async Task EachPartOfTheWork_NeedsItsOwnPermission()
    {
        var tenant = Guid.NewGuid();
        var clerk = _factory.ClientFor(tenant, "waterworks:Service Request:View", "waterworks:Service Request:Create");
        var crew = _factory.ClientFor(tenant, Job("View"), Job("Execute"));
        var planner = _factory.ClientFor(tenant, Job("View"), Job("Create"), "waterworks:Maintenance:View");
        var path = $"/api/v1/job-orders/{Guid.NewGuid()}";
        var note = new { reason = "x" };

        async Task Expect(HttpStatusCode code, params Task<HttpResponseMessage>[] calls) { foreach (var call in calls) (await call).StatusCode.Should().Be(code); }
        await Expect(HttpStatusCode.Forbidden, clerk.GetAsync("/api/v1/job-orders"), clerk.PostAsJsonAsync($"/api/v1/service-requests/{Guid.NewGuid()}/no-action", note), crew.PostAsync($"{path}/approve", null), crew.PostAsJsonAsync($"{path}/verify", new { passed = true }),
            crew.PostAsJsonAsync($"{path}/assign", new { }), crew.PostAsJsonAsync($"{path}/cancel", note), planner.PostAsJsonAsync($"{path}/start", new { }), planner.PostAsJsonAsync($"{path}/charge", new { amount = 1 }),
            planner.PostAsync("/api/v1/maintenance/plans/run", null), planner.PutAsJsonAsync("/api/v1/maintenance/rules", new { soonHours = 4, nearbyMeters = 100, repeatDays = 90, causes = new[] { "Worn part" } }), crew.GetAsync("/api/v1/service-requests"));
        await Expect(HttpStatusCode.NotFound, crew.PostAsJsonAsync($"{path}/start", new { }), planner.PostAsJsonAsync($"{path}/cancel", note), crew.PutAsJsonAsync($"{path}/lines", new { lines = Array.Empty<object>() }), crew.GetAsync($"{path}/print"));
        await Expect(HttpStatusCode.OK, clerk.GetAsync("/api/v1/maintenance/problem-types"), clerk.GetAsync("/api/v1/maintenance/rules"), crew.GetAsync("/api/v1/job-orders/counts"), planner.GetAsync("/api/v1/maintenance/plans"));
    }

    [Fact]
    public async Task OverHttp_AReportBecomesAJob_IsPrinted_AndTheWorkerMakesTheScheduledOnes()
    {
        var tenant = Guid.NewGuid();
        var all = _factory.ClientFor(tenant, "waterworks:Service Request:View", "waterworks:Service Request:Create", Job("View"), Job("Create"), Job("Assign"), Job("Execute"), "waterworks:Maintenance:View", "waterworks:Maintenance:Manage");
        var type = (await Data(await all.GetAsync("/api/v1/maintenance/problem-types"))).EnumerateArray().First().GetProperty("id").GetGuid();
        var call = await Data(await all.PostAsJsonAsync("/api/v1/service-requests", new { problemTypeId = type, source = "Phone", description = "Leak", reporterName = "Ben", address = "Here" }));
        call.GetProperty("status").GetString().Should().Be("Open");
        var job = (await Data(await all.PostAsJsonAsync("/api/v1/job-orders", new { problemTypeId = type, kind = "Corrective", description = "Leak", address = "Here", requestIds = new[] { call.GetProperty("id").GetGuid() } }))).GetProperty("job");
        job.GetProperty("reportedAt").GetString().Should().EndWith("Z");
        var print = await all.GetAsync($"/api/v1/job-orders/{job.GetProperty("id").GetGuid()}/print");
        (print.StatusCode, print.Content.Headers.ContentType!.MediaType).Should().Be((HttpStatusCode.OK, "application/pdf"));
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        (await all.GetAsync($"/api/v1/job-orders/day-sheet?on={today:yyyy-MM-dd}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await Data(await all.PostAsJsonAsync($"/api/v1/job-orders/{job.GetProperty("id").GetGuid()}/assign", new { scheduledOn = today }));
        (await all.GetAsync($"/api/v1/job-orders/day-sheet?on={today:yyyy-MM-dd}")).StatusCode.Should().Be(HttpStatusCode.OK);

        var asset = (await Data(await all.PostAsJsonAsync("/api/v1/maintenance/assets", new { code = "P-1", name = "Pump", kind = "Pump", condition = "Good", address = "Pump house" }))).GetProperty("id").GetGuid();
        await Data(await all.PostAsJsonAsync("/api/v1/maintenance/plans", new { name = "Oil", problemTypeId = type, assetId = asset, every = 1, unit = "Months", nextDueOn = today, leadDays = 0, isActive = true }));
        var worker = ActivatorUtilities.CreateInstance<MaintenancePlanWorker>(_factory.Services);
        await worker.SweepAsync(default);
        await worker.SweepAsync(default);
        (await Data(await all.GetAsync("/api/v1/job-orders?kind=Preventive"))).GetProperty("total").GetInt32().Should().Be(1);
    }
}
