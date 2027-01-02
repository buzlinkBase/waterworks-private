using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class BillingApiTests : IClassFixture<ApiFactory>
{
    private static readonly Guid Tenant = Guid.Parse("abababab-0000-0000-0000-00000000000a");
    private readonly ApiFactory _factory;

    private static readonly string[] Manager =
    [
        "waterworks:Location Settings:Edit", "waterworks:Structure:View", "waterworks:Structure:Create", "waterworks:Master Data:View",
        "waterworks:Consumer:View", "waterworks:Consumer:Create", "waterworks:Meter:Create", "waterworks:Meter:Edit", "waterworks:Meter:View",
        "waterworks:Rates:View", "waterworks:Rates:Create", "waterworks:Rates:Edit",
        "waterworks:Billing Schedule:View", "waterworks:Billing Schedule:Create", "waterworks:Billing Schedule:Edit", "waterworks:Billing Schedule:Lock",
        "waterworks:Reading:View", "waterworks:Reading:Capture", "waterworks:Reading:Approve",
    ];

    public BillingApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    private static async Task<JsonElement> DataOf(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);
        return body.GetProperty("data");
    }

    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await DataOf(response);
    }

    [Fact]
    public async Task FromARateSetToAnApprovedReading_OverHttp()
    {
        var m = _factory.ClientFor(Tenant, Manager);
        await Ok(m.PostAsync("/api/v1/location/setup", null));

        var barangay = await Ok(m.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "B", name = "Poblacion", isActive = true }));
        var zone = await Ok(m.PostAsJsonAsync("/api/v1/structure/zones", new { barangayId = barangay.GetProperty("id"), code = "Z", name = "Zone 1", isActive = true }));
        var route = await Ok(m.PostAsJsonAsync("/api/v1/structure/routes", new { zoneId = zone.GetProperty("id"), code = "R", name = "Route A", isActive = true }));
        var classification = (await Ok(m.GetAsync("/api/v1/masterdata/classifications")))[0];
        var consumer = await Ok(m.PostAsJsonAsync("/api/v1/consumers", new { name = "Ana", classificationId = classification.GetProperty("id"), routeId = route.GetProperty("id") }));
        var meter = await Ok(m.PostAsJsonAsync("/api/v1/meters", new { meterNo = "M-1" }));
        await Ok(m.PostAsJsonAsync($"/api/v1/consumers/{consumer.GetProperty("id").GetGuid()}/meter", new { meterId = meter.GetProperty("id"), fromDate = "2026-01-01", initialReading = 100 }));

        // A rate set: enums by name, dates as text, tiers in a list.
        // Over the rates the location started with.
        var startingRates = (await Ok(m.GetAsync("/api/v1/rates")))[0].GetProperty("id").GetGuid();
        var rateSet = await Ok(m.PutAsJsonAsync($"/api/v1/rates/{startingRates}", new
        {
            name = "2026 tariff", method = "WholeUsageBracket", scope = "Location", effectiveFrom = "2026-01-01", isActive = true,
            tiers = new object[]
            {
                new { classificationId = classification.GetProperty("id"), upTo = 10, rate = 0, fixedAmount = 150 },
                new { classificationId = classification.GetProperty("id"), upTo = (int?)null, rate = 18, fixedAmount = 0 },
            },
        }));
        rateSet.GetProperty("method").GetString().Should().Be("WholeUsageBracket");
        rateSet.GetProperty("tiers").GetArrayLength().Should().Be(2);

        var priced = await Ok(m.PostAsJsonAsync($"/api/v1/rates/{rateSet.GetProperty("id").GetGuid()}/calculate", new { classificationId = classification.GetProperty("id"), consumption = 21 }));
        priced.GetProperty("total").GetDecimal().Should().Be(378m);
        priced.GetProperty("lines")[0].GetProperty("description").GetString().Should().Contain("21 m³ × 18");

        var period = await Ok(m.PostAsJsonAsync("/api/v1/periods", new { year = 2026, month = 12 }));
        var periodId = period.GetProperty("id").GetGuid();
        await Ok(m.PutAsJsonAsync($"/api/v1/periods/{periodId}/schedules", new
        {
            zoneId = zone.GetProperty("id"), readerName = "Juan", readingFrom = "2026-12-01", readingTo = "2026-12-05", billDate = "2026-12-08",
            dueDate = "2026-12-20", penaltyDate = "2026-12-25", disconnectionDate = "2026-12-28",
        }));
        (await Ok(m.GetAsync("/api/v1/periods")))[0].GetProperty("scheduledZones").GetInt32().Should().Be(1);

        // The reader sees the sheet and captures, but cannot approve.
        var reader = _factory.ClientFor(Tenant, "waterworks:Reading:View", "waterworks:Reading:Capture");
        var routes = await Ok(reader.GetAsync("/api/v1/readings/routes"));
        routes.GetArrayLength().Should().Be(1);
        var sheet = await Ok(reader.GetAsync($"/api/v1/readings/sheet?periodId={periodId}&routeId={route.GetProperty("id").GetGuid()}"));
        sheet.GetProperty("rows")[0].GetProperty("previousReading").GetDecimal().Should().Be(100m);

        var captured = await Ok(reader.PostAsJsonAsync("/api/v1/readings/capture", new
        {
            billingPeriodId = periodId,
            entries = new[] { new { consumerId = consumer.GetProperty("id"), currentReading = 121 } },
        }));
        captured[0].GetProperty("consumption").GetDecimal().Should().Be(21m);
        captured[0].GetProperty("state").GetString().Should().Be("Entered");
        var readingId = captured[0].GetProperty("readingId").GetGuid();

        (await reader.PostAsJsonAsync("/api/v1/readings/approve", new { readingIds = new[] { readingId } })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var approved = await Ok(m.PostAsJsonAsync("/api/v1/readings/approve", new { readingIds = new[] { readingId } }));
        approved[0].GetProperty("done").GetBoolean().Should().BeTrue();

        var list = await Ok(m.GetAsync($"/api/v1/readings?periodId={periodId}&state=Approved"));
        list.GetProperty("total").GetInt32().Should().Be(1);
        list.GetProperty("items")[0].GetProperty("period" + "Name").GetString().Should().Be("December 2026");

        // Locking the period stops further changes, and says so.
        (await m.PostAsync($"/api/v1/periods/{periodId}/lock", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "someone has no bill yet");
        (await Ok(m.GetAsync($"/api/v1/periods/{periodId}/unbilled"))).GetProperty("consumers").GetArrayLength().Should().Be(1);
        await Ok(m.PostAsJsonAsync($"/api/v1/periods/{periodId}/lock", new { reason = "Billed on paper", carryUnbilled = false }));
        (await Ok(m.PutAsJsonAsync("/api/v1/billing/catch-up-rules", new { enabled = true, pricing = "Together" }))).GetProperty("pricing").GetString().Should().Be("Together");
        var refused = await reader.PostAsJsonAsync("/api/v1/readings/capture", new { billingPeriodId = periodId, entries = new[] { new { consumerId = consumer.GetProperty("id"), currentReading = 130 } } });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DataOf(refused)).GetProperty("detail").GetString().Should().Contain("is locked");
    }

    [Fact]
    public async Task APeriodsScheduleBreakingTheDateOrder_Is400()
    {
        var m = _factory.ClientFor(Guid.Parse("cdcdcdcd-0000-0000-0000-00000000000c"), Manager);
        await Ok(m.PostAsync("/api/v1/location/setup", null));
        var barangay = await Ok(m.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "B", name = "B", isActive = true }));
        var zone = await Ok(m.PostAsJsonAsync("/api/v1/structure/zones", new { barangayId = barangay.GetProperty("id"), code = "Z", name = "Z", isActive = true }));
        var period = await Ok(m.PostAsJsonAsync("/api/v1/periods", new { year = 2026, month = 12 }));

        var response = await m.PutAsJsonAsync($"/api/v1/periods/{period.GetProperty("id").GetGuid()}/schedules", new
        {
            zoneId = zone.GetProperty("id"), readingFrom = "2026-12-10", readingTo = "2026-12-05", billDate = "2026-12-12",
            dueDate = "2026-12-20", penaltyDate = "2026-12-25", disconnectionDate = "2026-12-28",
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DataOf(response)).GetProperty("detail").GetString().Should().Contain("last day of reading");
    }

    [Fact]
    public async Task RatesAndPeriods_NeedTheirOwnPermissions()
    {
        var reader = _factory.ClientFor(Tenant, "waterworks:Reading:View", "waterworks:Reading:Capture");

        (await reader.GetAsync("/api/v1/rates")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = new { name = "x", method = "Progressive", scope = "Location", effectiveFrom = "2026-01-01", isActive = true, tiers = Array.Empty<object>() };
        (await reader.PostAsJsonAsync("/api/v1/rates", body)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await reader.GetAsync("/api/v1/periods")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await reader.PostAsync($"/api/v1/periods/{Guid.NewGuid()}/lock", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
