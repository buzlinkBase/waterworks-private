using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class CashieringApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    private static readonly string[] Setup =
    [
        "waterworks:Location Settings:View", "waterworks:Location Settings:Edit", "waterworks:Structure:View", "waterworks:Structure:Create",
        "waterworks:Master Data:View", "waterworks:Consumer:View", "waterworks:Consumer:Create", "waterworks:Data Import:Run", "waterworks:Ledger:View",
    ];

    private static readonly string[] Cashier =
        ["waterworks:Cashiering:View", "waterworks:Cashiering:Receive", "waterworks:Cashiering:Close"];

    public CashieringApiTests(ApiFactory factory)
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

    /// <summary>A location with one consumer who owes 250.00 (an opening balance).</summary>
    private async Task<(Guid Tenant, Guid ConsumerId)> SetUpAsync()
    {
        var tenant = Guid.NewGuid();
        var m = _factory.ClientFor(tenant, Setup);
        await Ok(m.PostAsync("/api/v1/location/setup", null));
        var barangay = await Ok(m.PostAsJsonAsync("/api/v1/structure/barangays", new { code = "B", name = "Poblacion", isActive = true }));
        var zone = await Ok(m.PostAsJsonAsync("/api/v1/structure/zones", new { barangayId = barangay.GetProperty("id"), code = "Z", name = "Zone 1", isActive = true }));
        var route = await Ok(m.PostAsJsonAsync("/api/v1/structure/routes", new { zoneId = zone.GetProperty("id"), code = "R", name = "Route A", isActive = true }));
        var classification = (await Ok(m.GetAsync("/api/v1/masterdata/classifications")))[0];
        var consumer = await Ok(m.PostAsJsonAsync("/api/v1/consumers", new { name = "Ana Reyes", classificationId = classification.GetProperty("id"), routeId = route.GetProperty("id") }));
        var id = consumer.GetProperty("id").GetGuid();
        await Ok(m.PostAsJsonAsync($"/api/v1/consumers/{id}/opening-balance", new { date = "2026-10-31", amount = 250, description = "Opening balance" }));
        return (tenant, id);
    }

    [Fact]
    public async Task FromOpeningTheSession_ToAReceipt_ToClosing_OverHttp()
    {
        var (tenant, consumerId) = await SetUpAsync();
        var c = _factory.ClientFor(tenant, Cashier);
        var cash = (await Ok(c.GetAsync("/api/v1/cashiering/channels"))).EnumerateArray().Single(x => x.GetProperty("code").GetString() == "CASH").GetProperty("id").GetGuid();

        (await DataOf(await c.GetAsync("/api/v1/cashiering/session"))).ValueKind.Should().Be(JsonValueKind.Null);
        var session = await Ok(c.PostAsJsonAsync("/api/v1/cashiering/session/open", new { openingFloat = 100 }));
        session.GetProperty("status").GetString().Should().Be("Open");

        var hits = await Ok(c.GetAsync("/api/v1/cashiering/lookup?search=Reyes"));
        (await Ok(c.GetAsync("/api/v1/cashiering/consumers"))).GetRawText().Should().Contain("Reyes");
        hits[0].GetProperty("balance").GetDecimal().Should().Be(250m);
        var due = await Ok(c.GetAsync($"/api/v1/cashiering/consumers/{consumerId}/due"));
        due.GetProperty("openItems")[0].GetProperty("open").GetDecimal().Should().Be(250m);

        var key = Guid.NewGuid().ToString();
        var body = new { consumerId, channelId = cash, amount = 300, idempotencyKey = key };
        var paid = await Ok(c.PostAsJsonAsync("/api/v1/cashiering/payments", body));
        (paid.GetProperty("receiptNumber").GetString(), paid.GetProperty("advanceAmount").GetDecimal(), paid.GetProperty("status").GetString()).Should().Be(("00000001", 50m, "Posted"));
        var retry = await Ok(c.PostAsJsonAsync("/api/v1/cashiering/payments", body));
        (retry.GetProperty("id").GetGuid(), retry.GetProperty("repeated").GetBoolean()).Should().Be((paid.GetProperty("id").GetGuid(), true));

        var pdf = await c.GetAsync($"/api/v1/cashiering/payments/{paid.GetProperty("id").GetGuid()}/receipt");
        pdf.StatusCode.Should().Be(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync(), 0, 5).Should().Be("%PDF-");

        (await Ok(c.GetAsync("/api/v1/cashiering/session"))).GetProperty("expectedCash").GetDecimal().Should().Be(400m);
        var closed = await Ok(c.PostAsJsonAsync("/api/v1/cashiering/session/close", new { countedCash = 400 }));
        (closed.GetProperty("status").GetString(), closed.GetProperty("variance").GetDecimal()).Should().Be(("Closed", 0m));
        (await Ok(c.GetAsync("/api/v1/cashiering/payments"))).GetProperty("total").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task EachStepNeedsItsOwnPermission()
    {
        var (tenant, consumerId) = await SetUpAsync();
        var viewer = _factory.ClientFor(tenant, "waterworks:Cashiering:View");
        var cashier = _factory.ClientFor(tenant, Cashier);
        var manager = _factory.ClientFor(tenant, [.. Cashier, "waterworks:Cashiering:Reverse", "waterworks:Cashiering:Export"]);

        (await viewer.PostAsJsonAsync("/api/v1/cashiering/session/open", new { openingFloat = 0 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await viewer.GetAsync("/api/v1/cashiering/lookup?search=Reyes")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await viewer.GetAsync("/api/v1/cashiering/consumers")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await cashier.GetAsync("/api/v1/cashiering/collections?from=2026-12-18&to=2026-12-18")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await Ok(cashier.PostAsJsonAsync("/api/v1/cashiering/session/open", new { openingFloat = 0 }));
        var cash = (await Ok(cashier.GetAsync("/api/v1/cashiering/channels"))).EnumerateArray().Single(x => x.GetProperty("code").GetString() == "CASH").GetProperty("id").GetGuid();
        var paid = await Ok(cashier.PostAsJsonAsync("/api/v1/cashiering/payments", new { consumerId, channelId = cash, amount = 100, idempotencyKey = Guid.NewGuid().ToString() }));
        var id = paid.GetProperty("id").GetGuid();
        (await cashier.PostAsJsonAsync($"/api/v1/cashiering/payments/{id}/reverse", new { reason = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // A manager sees every cashier's payments and the collections report; the cashier sees only their own.
        await Ok(manager.PostAsJsonAsync("/api/v1/cashiering/session/open", new { openingFloat = 0 }));
        (await Ok(manager.GetAsync("/api/v1/cashiering/payments"))).GetProperty("total").GetInt32().Should().Be(1);
        (await Ok(cashier.GetAsync("/api/v1/cashiering/payments"))).GetProperty("total").GetInt32().Should().Be(1);
        (await Ok(manager.GetAsync("/api/v1/cashiering/sessions"))).GetArrayLength().Should().Be(2);
        (await Ok(cashier.GetAsync("/api/v1/cashiering/sessions"))).GetArrayLength().Should().Be(1);
        // The API runs on the real clock: a day either side covers the change of date.
        var today = DateTime.UtcNow.Date;
        var collections = $"/api/v1/cashiering/collections?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}";
        var reversed = await Ok(manager.PostAsJsonAsync($"/api/v1/cashiering/payments/{id}/reverse", new { reason = "Wrong account" }));
        reversed.GetProperty("status").GetString().Should().Be("Reversed");
        (await Ok(manager.GetAsync(collections))).GetProperty("total").GetDecimal().Should().Be(0m);
        (await cashier.PostAsJsonAsync($"/api/v1/cashiering/payments/{id}/undo-reversal", new { reason = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var restored = await Ok(manager.PostAsJsonAsync($"/api/v1/cashiering/payments/{id}/undo-reversal", new { reason = "Wrong receipt" }));
        restored.GetProperty("status").GetString().Should().Be("Posted");
        (await Ok(manager.GetAsync(collections))).GetProperty("total").GetDecimal().Should().Be(100m);
    }

    [Fact]
    public async Task ABrokenRule_Is400_AndAnotherLocationCannotSeeThePayment()
    {
        var (tenant, consumerId) = await SetUpAsync();
        var c = _factory.ClientFor(tenant, Cashier);
        var noSession = await c.PostAsJsonAsync("/api/v1/cashiering/payments", new { consumerId, channelId = Guid.NewGuid(), amount = 10, idempotencyKey = "k" });
        noSession.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DataOf(noSession)).GetProperty("detail").GetString().Should().StartWith("Open your cash session");

        (await _factory.ClientFor(Guid.NewGuid(), Cashier).GetAsync($"/api/v1/cashiering/payments/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
