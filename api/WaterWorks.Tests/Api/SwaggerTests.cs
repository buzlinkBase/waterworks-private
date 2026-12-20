using System.Net;

namespace WaterWorks.Tests.Api;

public class SwaggerTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task TheDocumentAndThePage_OpenWithoutSigningIn()
    {
        var client = factory.CreateClient();

        var document = await client.GetAsync("/swagger/v1/swagger.json");
        var body = await document.Content.ReadAsStringAsync();
        document.StatusCode.Should().Be(HttpStatusCode.OK, body);
        body.Should().Contain("/api/v1/consumers").And.Contain("Bearer");

        (await client.GetAsync("/swagger/index.html")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
