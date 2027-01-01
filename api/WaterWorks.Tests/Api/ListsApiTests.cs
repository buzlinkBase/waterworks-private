using System.Net;

namespace WaterWorks.Tests.Api;

public class ListsApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("analytics/billing?from=2026-11-01&to=2026-12-31", "waterworks:Water Reports:View")]
    [InlineData("analytics/receivables", "waterworks:Water Reports:View")]
    [InlineData("analytics/approvals/records?figure=pending", "waterworks:Water Reports:View")]
    [InlineData("deposits", "waterworks:Ledger:View")]
    [InlineData("deposits/export", "waterworks:Ledger:Export")]
    [InlineData("disconnections/candidates", "waterworks:Disconnection:Request")]
    [InlineData("disconnections/candidates/export", "waterworks:Disconnection:Request")]
    [InlineData("meters?free=true", "waterworks:Meter:View")]
    public async Task AList_OpensWithItsPermission_AndNotWithout(string path, string permission)
    {
        var tenant = Guid.NewGuid();
        (await factory.ClientFor(tenant, permission).GetAsync($"/api/v1/{path}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.ClientFor(tenant, "waterworks:Structure:View").GetAsync($"/api/v1/{path}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
