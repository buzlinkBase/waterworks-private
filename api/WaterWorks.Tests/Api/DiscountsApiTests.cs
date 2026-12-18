using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class DiscountsApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    private static readonly string[] Setup =
    [
        "waterworks:Location Settings:View", "waterworks:Location Settings:Edit", "waterworks:Structure:View", "waterworks:Structure:Create",
        "waterworks:Master Data:View", "waterworks:Consumer:View", "waterworks:Consumer:Create",
    ];

    public DiscountsApiTests(ApiFactory factory)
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
        return (tenant, consumer.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task FromATypeToAnApprovedEnrollment_OverHttp_WithTheApplicationAndTheDecisionSeparate()
    {
        var (tenant, consumerId) = await SetUpAsync();
        var manager = _factory.ClientFor(tenant, "waterworks:Discount:View", "waterworks:Discount:Manage", "waterworks:Discount:Approve");
        var clerk = _factory.ClientFor(tenant, "waterworks:Discount:View", "waterworks:Discount:Request");

        // The clerk can ask but not define types or decide.
        (await clerk.PostAsJsonAsync("/api/v1/discounts/types", new { code = "X" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var type = await Ok(manager.PostAsJsonAsync("/api/v1/discounts/types", new
        {
            code = "SENIOR", name = "Senior citizen", method = "Percent", value = 5, maxConsumption = 30, requiredDocuments = new[] { "Senior citizen ID" }, validityMonths = 12, isActive = true,
        }));
        (await Ok(clerk.GetAsync("/api/v1/discounts/types"))).GetArrayLength().Should().Be(1);

        var enrollment = await Ok(clerk.PostAsJsonAsync("/api/v1/discounts/enrollments", new { consumerId, discountTypeId = type.GetProperty("id") }));
        var id = enrollment.GetProperty("id").GetGuid();
        enrollment.GetProperty("status").GetString().Should().Be("Pending");
        (await clerk.PostAsJsonAsync($"/api/v1/discounts/enrollments/{id}/approve", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var refused = await manager.PostAsJsonAsync($"/api/v1/discounts/enrollments/{id}/approve", new { });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DataOf(refused)).GetProperty("detail").GetString().Should().Contain("Senior citizen ID");

        await Ok(clerk.PutAsJsonAsync($"/api/v1/discounts/enrollments/{id}/documents", new { documents = new[] { "Senior citizen ID" } }));
        var approved = await Ok(manager.PostAsJsonAsync($"/api/v1/discounts/enrollments/{id}/approve", new { }));
        (approved.GetProperty("status").GetString(), approved.GetProperty("endsSoon").GetBoolean()).Should().Be(("Approved", false));

        (await Ok(manager.GetAsync("/api/v1/discounts/enrollments?status=Approved"))).GetProperty("total").GetInt32().Should().Be(1);
        var revoked = await Ok(manager.PostAsJsonAsync($"/api/v1/discounts/enrollments/{id}/revoke", new { reason = "Moved away" }));
        revoked.GetProperty("status").GetString().Should().Be("Revoked");
    }

    [Fact]
    public async Task AnotherLocation_CannotSeeAnEnrollment()
    {
        var (tenant, consumerId) = await SetUpAsync();
        var manager = _factory.ClientFor(tenant, "waterworks:Discount:View", "waterworks:Discount:Manage", "waterworks:Discount:Request");
        var type = await Ok(manager.PostAsJsonAsync("/api/v1/discounts/types", new { code = "S", name = "Senior", method = "Percent", value = 5, validityMonths = 12, isActive = true }));
        var enrollment = await Ok(manager.PostAsJsonAsync("/api/v1/discounts/enrollments", new { consumerId, discountTypeId = type.GetProperty("id") }));

        var other = _factory.ClientFor(Guid.NewGuid(), "waterworks:Discount:View");

        (await other.GetAsync($"/api/v1/discounts/enrollments/{enrollment.GetProperty("id").GetGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
