using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Lib.Subscriptions;
using Onepunch.Common.Web.Authorization;

namespace WaterWorks.Tests.Api;

public class ApiTests : IClassFixture<ApiFactory>
{
    private static readonly Guid Location = Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a");
    private static readonly Guid Other = Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b");
    private readonly ApiFactory _factory;

    // Everything a Location Manager holds, as the permission catalog grants it.
    private static readonly string[] Manager =
    [
        "waterworks:Location Settings:View", "waterworks:Location Settings:Edit",
        "waterworks:Structure:View", "waterworks:Structure:Create", "waterworks:Structure:Edit",
        "waterworks:Master Data:View", "waterworks:Master Data:Create", "waterworks:Master Data:Edit",
        "waterworks:Consumer:View", "waterworks:Consumer:Create", "waterworks:Consumer:Edit",
        "waterworks:Meter:View", "waterworks:Meter:Create", "waterworks:Meter:Edit",
        "waterworks:Data Import:Run", "waterworks:Ledger:View",
    ];

    public ApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    private static async Task<JsonElement> DataOf(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);
        return body.GetProperty("data");
    }

    private static async Task<T> Read<T>(HttpResponseMessage response) =>
        (await DataOf(response)).Deserialize<T>(ApiFactory.Json)!;

    private async Task<HttpClient> SetUpLocationAsync(Guid? tenant = null)
    {
        var client = _factory.ClientFor(tenant ?? Location, Manager);
        (await client.PostAsync("/api/v1/location/setup", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return client;
    }

    [Fact]
    public async Task Health_IsOpen_AndEverythingElseNeedsSignIn()
    {
        var anonymous = _factory.CreateClient();

        (await anonymous.GetAsync("/health")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await anonymous.GetAsync("/api/v1/consumers")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonymous.GetAsync("/api/v1/location/status")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Setup_NeedsThePermission_AndAnswersInThePlatformEnvelope()
    {
        var reader = _factory.ClientFor(Guid.Parse("cccccccc-0000-0000-0000-00000000000c"), "waterworks:Consumer:View");
        var manager = _factory.ClientFor(Guid.Parse("dddddddd-0000-0000-0000-00000000000d"), Manager);

        (await reader.PostAsync("/api/v1/location/setup", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var response = await manager.PostAsync("/api/v1/location/setup", null);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);
        body.GetProperty("status").GetInt32().Should().Be(200);
        body.GetProperty("message").GetString().Should().Be("Success");
        body.GetProperty("data").GetProperty("state").GetString().Should().Be("Completed");
        body.GetProperty("data").GetProperty("needsSetup").GetBoolean().Should().BeFalse();

        // Any member of the location can ask whether it is set up.
        var status = await reader.GetAsync("/api/v1/location/status");
        status.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AnAccountWithoutWaterWorks_IsToldThePlanLacksIt()
    {
        _factory.Entitlements.Snapshot = EntitlementSnapshot.Unrestricted(Location) with
        {
            Features = EntitlementKeys.Features.ToDictionary(k => k, k => k != EntitlementKeys.WaterWorksCore),
        };
        var client = _factory.ClientFor(Location, Manager);

        var response = await client.GetAsync("/api/v1/consumers");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = (await DataOf(response)).GetProperty("type").GetString();
        problem.Should().Contain("plan-required");
    }

    [Fact]
    public async Task ARegistryFlowWorksOverHttp_WithDatesEnumsAndQueryFilters()
    {
        var client = await SetUpLocationAsync();

        var barangay = await Read<JsonElement>(await client.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "pob", name = "Poblacion", isActive = true }));
        barangay.GetProperty("code").GetString().Should().Be("POB");
        var zone = await Read<JsonElement>(await client.PostAsJsonAsync("/api/v1/structure/zones", new { barangayId = barangay.GetProperty("id"), code = "z1", name = "Zone 1", isActive = true }));
        var route = await Read<JsonElement>(await client.PostAsJsonAsync("/api/v1/structure/routes", new { zoneId = zone.GetProperty("id"), code = "ra", name = "Route A", isActive = true }));
        var classification = (await Read<JsonElement[]>(await client.GetAsync("/api/v1/masterdata/classifications"))).First(c => c.GetProperty("code").GetString() == "RES");

        var created = await client.PostAsJsonAsync("/api/v1/consumers", new
        {
            name = "Ana Reyes", address = "Purok 1", classificationId = classification.GetProperty("id"), routeId = route.GetProperty("id"),
        });
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        var consumer = await DataOf(created);
        consumer.GetProperty("accountNo").GetString().Should().Be("000001");
        consumer.GetProperty("state").GetString().Should().Be("Active");
        var id = consumer.GetProperty("id").GetGuid();

        // A date as JSON text becomes a DateOnly; the ledger has the entry.
        var withBalance = await DataOf(await client.PostAsJsonAsync($"/api/v1/consumers/{id}/opening-balance", new { date = "2026-11-30", amount = 350.5 }));
        withBalance.GetProperty("balance").GetDecimal().Should().Be(350.5m);
        withBalance.GetProperty("hasOpeningBalance").GetBoolean().Should().BeTrue();
        var ledger = await DataOf(await client.GetAsync($"/api/v1/consumers/{id}/ledger?kind=Opening&from=2026-11-30&to=2026-11-30&search=Opening&page=1&pageSize=25"));
        ledger.GetProperty("items")[0].GetProperty("entryDate").GetString().Should().Be("2026-11-30");
        (await DataOf(await client.GetAsync($"/api/v1/consumers/{id}/ledger?kind=Payment"))).GetProperty("total").GetInt32().Should().Be(0);

        var meter = await Read<JsonElement>(await client.PostAsJsonAsync("/api/v1/meters", new { meterNo = "M-1", size = "1/2" }));
        var assigned = await client.PostAsJsonAsync($"/api/v1/consumers/{id}/meter", new { meterId = meter.GetProperty("id"), fromDate = "2026-12-01", initialReading = 12.5 });
        assigned.StatusCode.Should().Be(HttpStatusCode.OK);

        // Query-string binding: text search, ids, and an enum by name.
        var page = await DataOf(await client.GetAsync($"/api/v1/consumers?search=M-1&barangayId={barangay.GetProperty("id").GetGuid()}&state=Active&page=1&pageSize=10"));
        page.GetProperty("total").GetInt32().Should().Be(1);
        var item = page.GetProperty("items")[0];
        (item.GetProperty("meterNo").GetString(), item.GetProperty("balance").GetDecimal()).Should().Be(("M-1", 350.5m));
        (await DataOf(await client.GetAsync("/api/v1/consumers?state=Closed"))).GetProperty("total").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task MoneyIsHiddenFromACallerWhoMayNotSeeIt()
    {
        var manager = await SetUpLocationAsync(Guid.Parse("eeeeeeee-0000-0000-0000-00000000000e"));
        var barangay = await Read<JsonElement>(await manager.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "B", name = "B", isActive = true }));
        var zone = await Read<JsonElement>(await manager.PostAsJsonAsync("/api/v1/structure/zones", new { barangayId = barangay.GetProperty("id"), code = "Z", name = "Z", isActive = true }));
        var route = await Read<JsonElement>(await manager.PostAsJsonAsync("/api/v1/structure/routes", new { zoneId = zone.GetProperty("id"), code = "R", name = "R", isActive = true }));
        var classification = (await Read<JsonElement[]>(await manager.GetAsync("/api/v1/masterdata/classifications"))).First();
        var consumer = await Read<JsonElement>(await manager.PostAsJsonAsync("/api/v1/consumers", new { name = "Ana", classificationId = classification.GetProperty("id"), routeId = route.GetProperty("id") }));
        var id = consumer.GetProperty("id").GetGuid();
        await manager.PostAsJsonAsync($"/api/v1/consumers/{id}/opening-balance", new { date = "2026-11-30", amount = 99 });

        var reader = _factory.ClientFor(Guid.Parse("eeeeeeee-0000-0000-0000-00000000000e"), "waterworks:Consumer:View");
        var detail = await DataOf(await reader.GetAsync($"/api/v1/consumers/{id}"));
        var list = await DataOf(await reader.GetAsync("/api/v1/consumers"));

        detail.GetProperty("balance").ValueKind.Should().Be(JsonValueKind.Null);
        detail.GetProperty("hasOpeningBalance").ValueKind.Should().Be(JsonValueKind.Null);
        (await reader.GetAsync($"/api/v1/consumers/{id}/ledger")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        list.GetProperty("items")[0].GetProperty("balance").ValueKind.Should().Be(JsonValueKind.Null);
        (await reader.PostAsJsonAsync("/api/v1/consumers", new { name = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ABrokenRule_Is400WithItsMessage_AndAMissingThing_Is404()
    {
        var client = await SetUpLocationAsync(Guid.Parse("ffffffff-0000-0000-0000-00000000000f"));

        var duplicateless = await client.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "", name = "X", isActive = true });
        duplicateless.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DataOf(duplicateless)).GetProperty("detail").GetString().Should().Be("Code is required.");

        (await client.GetAsync($"/api/v1/consumers/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task TheImportRunsOverHttp_AndTheSameKeyLoadsOnce()
    {
        var client = await SetUpLocationAsync(Guid.Parse("99999999-0000-0000-0000-000000000009"));
        object Row(int n, string name) => new
        {
            row = n, name, classification = "Residential", barangay = "Poblacion", zone = "Zone 1", route = "Route A",
            meterNo = $"M-{n}", initialReading = "10", openingBalance = "1,000.00",
        };
        var request = new
        {
            key = "http-1", fileName = "f.xlsx", createMissingStructure = true, skipInvalid = false, balanceDate = "2026-11-30",
            rows = new[] { Row(2, "Ana"), Row(3, "Ben") },
        };

        var preview = await DataOf(await client.PostAsJsonAsync("/api/v1/import/consumers/preview", request));
        (preview.GetProperty("valid").GetInt32(), preview.GetProperty("newBarangays").GetInt32()).Should().Be((2, 1));

        var first = await DataOf(await client.PostAsJsonAsync("/api/v1/import/consumers/commit", request));
        var again = await DataOf(await client.PostAsJsonAsync("/api/v1/import/consumers/commit", request));
        first.GetProperty("imported").GetInt32().Should().Be(2);
        again.GetProperty("repeated").GetBoolean().Should().BeTrue();
        (await DataOf(await client.GetAsync("/api/v1/consumers"))).GetProperty("total").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task OneLocation_NeverSeesAnotherOnesConsumers()
    {
        var a = await SetUpLocationAsync(Guid.Parse("11111111-0000-0000-0000-000000000001"));
        var b = await SetUpLocationAsync(Other);
        var request = new
        {
            key = "iso-1", createMissingStructure = true, skipInvalid = false, balanceDate = (string?)null,
            rows = new[] { new { row = 2, name = "Ana", classification = "Residential", barangay = "P", zone = "Z", route = "R" } },
        };
        await a.PostAsJsonAsync("/api/v1/import/consumers/commit", request);

        (await DataOf(await a.GetAsync("/api/v1/consumers"))).GetProperty("total").GetInt32().Should().Be(1);
        (await DataOf(await b.GetAsync("/api/v1/consumers"))).GetProperty("total").GetInt32().Should().Be(0);
    }

    // The permission codes the controllers ask for must be codes the catalog really has, or the endpoint
    // could never be reached (and the menu would hide it from everyone but the Owner).
    [Fact]
    public void EveryPermissionACodeAsksFor_IsInTheCatalog()
    {
        var catalog = CatalogCodes();
        var asked = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetCustomAttributes(typeof(RequirePermissionAttribute), true)
                .Concat(t.GetMethods().SelectMany(m => m.GetCustomAttributes(typeof(RequirePermissionAttribute), true))))
            .Cast<RequirePermissionAttribute>()
            .SelectMany(a => a.Codes)
            .Distinct()
            .ToList();

        asked.Should().NotBeEmpty();
        asked.Except(catalog).Should().BeEmpty("a controller asks for a permission the catalog does not define");
    }

    private static HashSet<string> CatalogCodes()
    {
        var root = typeof(ApiTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "TenantStoreDir").Value!;
        var file = Path.Combine(root, "Services", "TenantApi", "TenantStoreApi.Core", "Services", "WaterWorksPermissionCatalog.cs");
        var source = File.ReadAllText(file);
        var codes = new HashSet<string>();
        foreach (Match row in Regex.Matches(source, "\\(\"(?<module>[^\"]+)\",\\s*\"(?<feature>[^\"]+)\",\\s*\\[(?<actions>[^\\]]*)\\]\\)"))
            foreach (Match action in Regex.Matches(row.Groups["actions"].Value, "\"([^\"]+)\""))
                codes.Add($"waterworks:{row.Groups["feature"].Value}:{action.Groups[1].Value}");
        codes.Should().NotBeEmpty("the catalog file should be readable from the TenantStore checkout");
        return codes;
    }

    [Fact]
    public async Task PaymentAppPayments_ArePostedByWhoeverMayReceivePayments()
    {
        var cashier = _factory.ClientFor(Location, "waterworks:Cashiering:Receive");
        var other = _factory.ClientFor(Location, "waterworks:Data Import:Run", "waterworks:Cashiering:View");

        (await other.GetAsync("/api/v1/import/biller-payments/template")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await other.PostAsJsonAsync("/api/v1/import/biller-payments/commit", new { key = "x", rows = Array.Empty<object>() })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var rows = new[] { new { row = 2, cells = new Dictionary<string, string?> { ["Payment app"] = "GCash", ["Reference no."] = "1", ["Amount"] = "5" } } };
        var preview = await DataOf(await cashier.PostAsJsonAsync("/api/v1/import/biller-payments/preview", new { key = "x", rows }));
        preview.GetProperty("invalid").GetInt32().Should().Be(1);
        preview.GetProperty("problems")[0].GetProperty("errors").EnumerateArray().Select(e => e.GetString()).Should().Contain("Account no. is required.");
    }

    [Theory]
    [InlineData("structure", "waterworks:Structure:Create")]
    [InlineData("classifications", "waterworks:Master Data:Create")]
    [InlineData("meter-brands", "waterworks:Master Data:Create")]
    [InlineData("meters", "waterworks:Meter:Create")]
    [InlineData("surcharges", "waterworks:Rates:Create")]
    [InlineData("penalties", "waterworks:Location Settings:Edit")]
    [InlineData("discounts", "waterworks:Discount:Manage")]
    [InlineData("rates", "waterworks:Rates:Create")]
    [InlineData("consumer-installments", "waterworks:Consumer:Edit")]
    public async Task AMasterImport_TakesThePermissionToAddByHand(string kind, string permission)
    {
        var holder = _factory.ClientFor(Location, permission);
        var other = _factory.ClientFor(Location, "waterworks:Data Import:Run", "waterworks:Consumer:View");

        var template = await holder.GetAsync($"/api/v1/import/masters/{kind}/template");
        template.StatusCode.Should().Be(HttpStatusCode.OK);
        template.Content.Headers.ContentDisposition!.FileName.Should().Contain(kind);
        (await other.GetAsync($"/api/v1/import/masters/{kind}/template")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await other.PostAsJsonAsync($"/api/v1/import/masters/{kind}/commit", new { key = "x", rows = Array.Empty<object>() })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DepositsHeldBefore_AreLoadedAndRemovedByWhoeverRunsImports()
    {
        const string template = "/api/v1/import/masters/consumer-deposits/template";
        var (runner, other) = (_factory.ClientFor(Location, "waterworks:Data Import:Run"), _factory.ClientFor(Location, "waterworks:Consumer:Edit", "waterworks:Ledger:View"));
        (await runner.GetAsync(template)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await other.GetAsync(template)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await runner.DeleteAsync($"/api/v1/deposits/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await other.DeleteAsync($"/api/v1/deposits/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DiscountsAlreadyGiven_SkipApproval_SoTheyTakeBothPermissions()
    {
        const string address = "/api/v1/import/masters/consumer-discounts/";
        (await _factory.ClientFor(Location, "waterworks:Discount:Approve", "waterworks:Data Import:Run").GetAsync(address + "template")).StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var one in new[] { "waterworks:Discount:Approve", "waterworks:Data Import:Run" })
            (await _factory.ClientFor(Location, one).PostAsJsonAsync(address + "commit", new { key = "x", rows = Array.Empty<object>() })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task EachImport_AnswersOnItsOwnAddress()
    {
        var client = await SetUpLocationAsync();
        foreach (var kind in new[] { "consumers", "consumer-meters", "consumer-balances" })
            (await client.GetAsync($"/api/v1/import/{kind}/template")).StatusCode.Should().Be(HttpStatusCode.OK, kind);
        (await client.GetAsync("/api/v1/import/shoes/template")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Cells travel by their header.
        var rows = new[] { new { row = 2, cells = new Dictionary<string, string?> { ["Name"] = "Kent " + Guid.NewGuid().ToString("N")[..6], ["Code"] = null } } };
        var result = await DataOf(await client.PostAsJsonAsync("/api/v1/import/masters/meter-brands/commit", new { key = Guid.NewGuid().ToString("N"), fileName = "b.xlsx", skipInvalid = false, rows }));
        result.GetProperty("imported").GetInt32().Should().Be(1);

        // The address decides: an unknown account is refused, never added.
        var unknown = await DataOf(await client.PostAsJsonAsync("/api/v1/import/consumer-balances/preview", new { key = "k", rows = new[] { new { row = 2, accountNo = "NOPE", openingBalance = "5" } } }));
        unknown.GetProperty("invalid").GetInt32().Should().Be(1);
    }
}
