using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class BillRunApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    private static readonly string[] Manager =
    [
        "waterworks:Location Settings:View", "waterworks:Location Settings:Edit",
        "waterworks:Structure:View", "waterworks:Structure:Create", "waterworks:Master Data:View",
        "waterworks:Consumer:View", "waterworks:Consumer:Create", "waterworks:Meter:Create", "waterworks:Meter:Edit",
        "waterworks:Rates:View", "waterworks:Rates:Create", "waterworks:Rates:Edit",
        "waterworks:Billing Schedule:View", "waterworks:Billing Schedule:Create", "waterworks:Billing Schedule:Edit",
        "waterworks:Reading:View", "waterworks:Reading:Capture", "waterworks:Reading:Approve",
        "waterworks:Bill Run:View", "waterworks:Bill Run:Run", "waterworks:Bill Run:Post", "waterworks:Bill Run:Release", "waterworks:Bill Run:Export",
        "waterworks:Bill:View", "waterworks:Bill:Print", "waterworks:Ledger:View",
    ];

    public BillRunApiTests(ApiFactory factory)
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

    /// <summary>A location with one consumer who used 21 m³ in December 2026, reading approved.</summary>
    private async Task<(HttpClient Manager, Guid Tenant, Guid PeriodId, Guid ConsumerId)> SetUpAsync()
    {
        var tenant = Guid.NewGuid(); // each test gets its own location
        var m = _factory.ClientFor(tenant, Manager);
        await Ok(m.PostAsync("/api/v1/location/setup", null));
        var barangay = await Ok(m.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "B", name = "Poblacion", isActive = true }));
        var zone = await Ok(m.PostAsJsonAsync("/api/v1/structure/zones", new { barangayId = barangay.GetProperty("id"), code = "Z", name = "Zone 1", isActive = true }));
        var route = await Ok(m.PostAsJsonAsync("/api/v1/structure/routes", new { zoneId = zone.GetProperty("id"), code = "R", name = "Route A", isActive = true }));
        var classification = (await Ok(m.GetAsync("/api/v1/masterdata/classifications")))[0];
        var consumer = await Ok(m.PostAsJsonAsync("/api/v1/consumers", new { name = "Ana Reyes", classificationId = classification.GetProperty("id"), routeId = route.GetProperty("id") }));
        var consumerId = consumer.GetProperty("id").GetGuid();
        var meter = await Ok(m.PostAsJsonAsync("/api/v1/meters", new { meterNo = "M-1", size = "1/2" }));
        await Ok(m.PostAsJsonAsync($"/api/v1/consumers/{consumerId}/meter", new { meterId = meter.GetProperty("id"), fromDate = "2026-01-01", initialReading = 100 }));
        // Over the rates the location started with.
        var startingRates = (await Ok(m.GetAsync("/api/v1/rates")))[0].GetProperty("id").GetGuid();
        await Ok(m.PutAsJsonAsync($"/api/v1/rates/{startingRates}", new
        {
            name = "2026 tariff", method = "WholeUsageBracket", scope = "Location", effectiveFrom = "2026-01-01", isActive = true,
            tiers = new object[]
            {
                new { classificationId = classification.GetProperty("id"), upTo = 10, rate = 0, fixedAmount = 150 },
                new { classificationId = classification.GetProperty("id"), upTo = (int?)null, rate = 18, fixedAmount = 0 },
            },
        }));
        var period = await Ok(m.PostAsJsonAsync("/api/v1/periods", new { year = 2026, month = 12 }));
        var periodId = period.GetProperty("id").GetGuid();
        await Ok(m.PutAsJsonAsync($"/api/v1/periods/{periodId}/schedules", new
        {
            zoneId = zone.GetProperty("id"), readerName = "Juan", readingFrom = "2026-12-01", readingTo = "2026-12-05", billDate = "2026-12-08",
            dueDate = "2026-12-20", penaltyDate = "2026-12-25", disconnectionDate = "2026-12-28",
        }));
        var captured = await Ok(m.PostAsJsonAsync("/api/v1/readings/capture", new { billingPeriodId = periodId, entries = new[] { new { consumerId, currentReading = 121 } } }));
        await Ok(m.PostAsJsonAsync("/api/v1/readings/approve", new { readingIds = new[] { captured[0].GetProperty("readingId").GetGuid() } }));
        return (m, tenant, periodId, consumerId);
    }

    [Fact]
    public async Task FromApprovedReadingsToAReleasedBill_OverHttp()
    {
        var (m, _, periodId, consumerId) = await SetUpAsync();

        var board = await Ok(m.GetAsync($"/api/v1/billing/board?periodId={periodId}"));
        (board[0].GetProperty("approved").GetInt32(), board[0].GetProperty("drafts").GetInt32()).Should().Be((1, 0));

        var run = await Ok(m.PostAsJsonAsync("/api/v1/billing/runs", new { billingPeriodId = periodId, scope = "Location" }));
        var runId = run.GetProperty("id").GetGuid();
        (run.GetProperty("status").GetString(), run.GetProperty("drafts").GetInt32(), run.GetProperty("totalDue").GetDecimal()).Should().Be(("Draft", 1, 423.36m), "378.00 of water and 12% E-VAT");

        var bills = await Ok(m.GetAsync($"/api/v1/billing/runs/{runId}/bills?page=1&pageSize=10"));
        bills.GetProperty("total").GetInt32().Should().Be(1);
        var bill = bills.GetProperty("items")[0];
        (bill.GetProperty("consumerName").GetString(), bill.GetProperty("consumption").GetDecimal(), bill.GetProperty("state").GetString()).Should().Be(("Ana Reyes", 21m, "Draft"));

        var detail = await Ok(m.GetAsync($"/api/v1/billing/bills/{bill.GetProperty("id").GetGuid()}"));
        detail.GetProperty("lines")[0].GetProperty("description").GetString().Should().Contain("21 m³ × 18");
        (await Ok(m.GetAsync($"/api/v1/billing/runs/{runId}/exceptions"))).GetArrayLength().Should().Be(0);

        var posted = await Ok(m.PostAsync($"/api/v1/billing/runs/{runId}/post", null));
        (posted.GetProperty("posted").GetInt32(), posted.GetProperty("totalCharges").GetDecimal()).Should().Be((1, 423.36m));
        var afterPost = await Ok(m.GetAsync($"/api/v1/billing/runs/{runId}/bills"));
        afterPost.GetProperty("items")[0].GetProperty("billNumber").GetString().Should().Be("B-00000001");

        var consumer = await Ok(m.GetAsync($"/api/v1/consumers/{consumerId}"));
        consumer.GetProperty("balance").GetDecimal().Should().Be(423.36m);
        (await Ok(m.GetAsync($"/api/v1/consumers/{consumerId}/ledger"))).GetProperty("items")[0].GetProperty("kind").GetString().Should().Be("Bill");

        (await Ok(m.PostAsync($"/api/v1/billing/runs/{runId}/release", null))).GetProperty("released").GetInt32().Should().Be(1);
        (await Ok(m.GetAsync($"/api/v1/billing/runs?periodId={periodId}")))[0].GetProperty("status").GetString().Should().Be("Released");
        (await Ok(m.GetAsync("/api/v1/billing/usage")))[0].GetProperty("billsIssued").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task PreparingPostingAndReleasing_AreSeparatePermissions()
    {
        var (m, tenant, periodId, _) = await SetUpAsync();
        var run = await Ok(m.PostAsJsonAsync("/api/v1/billing/runs", new { billingPeriodId = periodId, scope = "Location" }));
        var runId = run.GetProperty("id").GetGuid();
        var preparer = _factory.ClientFor(tenant, "waterworks:Bill Run:View", "waterworks:Bill Run:Run", "waterworks:Bill:View");
        var cashier = _factory.ClientFor(tenant, "waterworks:Bill:View");

        (await preparer.PostAsJsonAsync("/api/v1/billing/runs", new { billingPeriodId = periodId, scope = "Location" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await preparer.PostAsync($"/api/v1/billing/runs/{runId}/post", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await preparer.PostAsync($"/api/v1/billing/runs/{runId}/release", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await cashier.PostAsJsonAsync("/api/v1/billing/runs", new { billingPeriodId = periodId, scope = "Location" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await cashier.GetAsync($"/api/v1/billing/runs/{runId}/bills/pdf")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await cashier.GetAsync($"/api/v1/billing/runs/{runId}/proof/xlsx")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ABrokenRule_Is400WithItsMessage()
    {
        var (m, _, periodId, _) = await SetUpAsync();

        var early = await m.PostAsync($"/api/v1/billing/runs/{Guid.NewGuid()}/post", null);
        early.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var noZone = await m.PostAsJsonAsync("/api/v1/billing/runs", new { billingPeriodId = periodId, scope = "Zone" });
        noZone.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DataOf(noZone)).GetProperty("detail").GetString().Should().StartWith("Choose the zone");

        var run = await Ok(m.PostAsJsonAsync("/api/v1/billing/runs", new { billingPeriodId = periodId, scope = "Location" }));
        await Ok(m.PostAsync($"/api/v1/billing/runs/{run.GetProperty("id").GetGuid()}/post", null));
        var twice = await m.PostAsync($"/api/v1/billing/runs/{run.GetProperty("id").GetGuid()}/post", null);
        twice.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DataOf(twice)).GetProperty("detail").GetString().Should().Contain("no draft bills");
    }

    [Fact]
    public async Task TheBillsPrintAsPdf_AndTheProofListDownloadsAsASpreadsheet()
    {
        var (m, _, periodId, _) = await SetUpAsync();
        var run = await Ok(m.PostAsJsonAsync("/api/v1/billing/runs", new { billingPeriodId = periodId, scope = "Location" }));
        var runId = run.GetProperty("id").GetGuid();
        var billId = (await Ok(m.GetAsync($"/api/v1/billing/runs/{runId}/bills"))).GetProperty("items")[0].GetProperty("id").GetGuid();

        var one = await m.GetAsync($"/api/v1/billing/bills/{billId}/pdf");
        var all = await m.GetAsync($"/api/v1/billing/runs/{runId}/bills/pdf");
        var proof = await m.GetAsync($"/api/v1/billing/runs/{runId}/proof/xlsx");

        one.StatusCode.Should().Be(HttpStatusCode.OK);
        one.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        Encoding.ASCII.GetString((await one.Content.ReadAsByteArrayAsync())[..5]).Should().Be("%PDF-");
        Encoding.ASCII.GetString((await all.Content.ReadAsByteArrayAsync())[..5]).Should().Be("%PDF-");
        proof.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        (await proof.Content.ReadAsByteArrayAsync())[..2].Should().Equal((byte)'P', (byte)'K');
    }

    [Fact]
    public async Task TheBillHeaderAndFooter_AreSettings()
    {
        var m = _factory.ClientFor(Guid.Parse("cdcdcdcd-0000-0000-0000-00000000000d"), Manager);
        await Ok(m.PostAsync("/api/v1/location/setup", null));

        var saved = await Ok(m.PutAsJsonAsync("/api/v1/billing/bill-settings", new { header = "Poblacion, Sample City", footer = "Thank you" }));
        (saved.GetProperty("header").GetString(), saved.GetProperty("footer").GetString()).Should().Be(("Poblacion, Sample City", "Thank you"));
        (await Ok(m.GetAsync("/api/v1/billing/bill-settings"))).GetProperty("footer").GetString().Should().Be("Thank you");

        var preview = await m.PostAsJsonAsync("/api/v1/billing/bill-settings/preview", new { header = "Not saved", footer = (string?)null });
        (preview.StatusCode, preview.Content.Headers.ContentType!.MediaType).Should().Be((HttpStatusCode.OK, "image/png"));
        (await Ok(m.GetAsync("/api/v1/billing/bill-settings"))).GetProperty("header").GetString().Should().Be("Poblacion, Sample City", "a preview saves nothing");
        (await m.PostAsJsonAsync("/api/v1/billing/bill-settings/preview", new { header = new string('x', 501) })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var reader = _factory.ClientFor(Guid.Parse("cdcdcdcd-0000-0000-0000-00000000000d"), "waterworks:Reading:View");
        (await reader.PostAsJsonAsync("/api/v1/billing/bill-settings/preview", new { header = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await reader.PutAsJsonAsync("/api/v1/billing/bill-settings", new { header = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TheAgeGroups_OpenForWhoeverSeesTheSettings_AndChangeOnlyForWhoeverMayEditThem()
    {
        var location = Guid.Parse("cdcdcdcd-0000-0000-0000-00000000000e");
        await Ok(_factory.ClientFor(location, Manager).PostAsync("/api/v1/location/setup", null));
        var viewer = _factory.ClientFor(location, "waterworks:Location Settings:View");
        (await Ok(viewer.GetAsync("/api/v1/aging/buckets"))).GetProperty("boundaries").GetString().Should().NotBeNullOrEmpty();
        (await viewer.PutAsJsonAsync("/api/v1/aging/buckets", new { boundaries = "15, 30" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _factory.ClientFor(location, "waterworks:Reading:View").GetAsync("/api/v1/aging/buckets")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
