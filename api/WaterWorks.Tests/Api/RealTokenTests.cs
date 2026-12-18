using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Onepunch.Common.Lib.Security;

namespace WaterWorks.Tests.Api;

/// <summary>
/// The API's own JWT validation, with no fake sign-in: a token signed like the Auth service signs its
/// tokens (RS256, issuer "Onepunch", audience "Onepunch.AuthService") must be accepted, and a forged or
/// foreign one must not. This is what catches a broken token-library setup, which refuses every token
/// with the same bare 401 and no clue why.
/// </summary>
public class RealTokenTests : IClassFixture<RealTokenTests.RealAuthFactory>
{
    private static readonly Guid Tenant = Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a");
    private readonly RealAuthFactory _factory;

    public RealTokenTests(RealAuthFactory factory) => _factory = factory;

    public sealed class RealAuthFactory : ApiFactory
    {
        public RsaSecurityKey SigningKey { get; } = new(RSA.Create(2048)) { KeyId = "test-key" };

        protected override bool UseFakeSignIn => false;

        protected override void ConfigureMore(IServiceCollection services)
        {
            var parameters = SigningKey.Rsa!.ExportParameters(false);
            var jwks = JsonSerializer.Serialize(new
            {
                keys = new[]
                {
                    new
                    {
                        kty = "RSA", use = "sig", alg = "RS256", kid = SigningKey.KeyId,
                        n = Base64UrlEncoder.Encode(parameters.Modulus), e = Base64UrlEncoder.Encode(parameters.Exponent),
                    },
                },
            });
            services.RemoveAll<JwksKeyCache>();
            services.AddSingleton(sp => new JwksKeyCache(sp.GetRequiredService<IHttpClientFactory>(), new FixedJwks(jwks), "http://localhost:1"));
        }
    }

    private sealed class FixedJwks(string json) : IJwksStore
    {
        public string? GetJwks() => json;
        public void SetJwks(string json, TimeSpan ttl) { }
        public bool IsFetchFailing() => false;
        public void MarkFetchFailed(TimeSpan ttl) { }
    }

    private static string Token(SecurityKey key, string issuer = "Onepunch", string audience = "Onepunch.AuthService", TimeSpan? lifetime = null)
    {
        var claims = new[] { new Claim("sub", Guid.NewGuid().ToString()), new Claim("tenantId", Tenant.ToString()) };
        var expires = DateTime.UtcNow.Add(lifetime ?? TimeSpan.FromMinutes(5));
        var token = new JwtSecurityToken(issuer, audience, claims, DateTime.UtcNow.AddMinutes(-10), expires,
            new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string LastBody = "";

    private async Task<HttpStatusCode> CallAsync(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/location/status");
        LastBody = await response.Content.ReadAsStringAsync();
        return response.StatusCode;
    }

    [Fact]
    public async Task ATokenTheAuthServiceWouldIssue_IsAccepted()
    {
        (await CallAsync(Token(_factory.SigningKey))).Should().Be(HttpStatusCode.OK, LastBody);
    }

    [Fact]
    public async Task AForgedOrForeignToken_IsRefused()
    {
        var stranger = new RsaSecurityKey(RSA.Create(2048)) { KeyId = "test-key" };

        (await CallAsync(Token(stranger))).Should().Be(HttpStatusCode.Unauthorized, "signed with another key");
        (await CallAsync(Token(_factory.SigningKey, issuer: "Someone Else"))).Should().Be(HttpStatusCode.Unauthorized);
        (await CallAsync(Token(_factory.SigningKey, audience: "Another.Service"))).Should().Be(HttpStatusCode.Unauthorized);
        (await CallAsync(Token(_factory.SigningKey, lifetime: TimeSpan.FromMinutes(-5)))).Should().Be(HttpStatusCode.Unauthorized, "expired");
        (await CallAsync("not.a.token")).Should().Be(HttpStatusCode.Unauthorized);
    }
}
