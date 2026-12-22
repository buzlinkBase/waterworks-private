using System.Net.Http.Json;
using System.Text.Json;

namespace WaterWorks.Tests.Api;

public class ChargesApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ChargesApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Entitlements.Snapshot = null;
    }

    [Fact]
    public async Task Presets_AreServedAsTheFormsNeedThem_WithTheMethodSpelledOut()
    {
        var client = _factory.ClientFor(Guid.NewGuid(), "waterworks:Location Settings:View");
        var response = await client.GetAsync("/api/v1/charges/presets");
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);

        var data = JsonDocument.Parse(body).RootElement.GetProperty("data");
        data.GetProperty("surcharges").EnumerateArray().Select(p => p.GetProperty("id").GetGuid()).Should().OnlyHaveUniqueItems();
        var sewer = data.GetProperty("surcharges").EnumerateArray().Single(p => p.GetProperty("title").GetString() == "Sewerage").GetProperty("values");
        (sewer.GetProperty("method").GetString(), sewer.GetProperty("amount").GetDecimal(), sewer.GetProperty("minAmount").GetDecimal()).Should().Be(("Percent", 10m, 15m));
        data.GetProperty("penalties")[0].GetProperty("values").GetProperty("method").GetString().Should().Be("Percent");
    }
}
