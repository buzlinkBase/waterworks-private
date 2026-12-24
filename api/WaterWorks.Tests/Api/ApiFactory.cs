using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using BuzlinkRepository;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Infrastructure;

namespace WaterWorks.Tests.Api;

/// <summary>Stands in for Tenant Service's answer about the company's plan.</summary>
public sealed class FakeEntitlements : IEntitlementProvider
{
    public EntitlementSnapshot? Snapshot { get; set; }

    public Task<EntitlementSnapshot> GetAsync(Guid tenantId, CancellationToken token = default) =>
        Task.FromResult((Snapshot ?? EntitlementSnapshot.Unrestricted(tenantId)) with { TenantId = tenantId });

    public Task InvalidateAsync(IEnumerable<Guid> tenantIds) => Task.CompletedTask;
}

public sealed class PassThroughClaims : Microsoft.AspNetCore.Authentication.IClaimsTransformation
{
    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal) => Task.FromResult(principal);
}

/// <summary>Signs a request in from headers, so a test says who it is and what it may do.</summary>
public sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Scheme = "Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-User", out var user)) return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim> { new("sub", user.ToString()) };
        if (Request.Headers.TryGetValue("X-Test-Tenant", out var tenant)) claims.Add(new Claim("tenantId", tenant.ToString()));
        foreach (var code in Request.Headers["X-Test-Permissions"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            claims.Add(new Claim(PermissionClaims.PermissionClaimType, code));

        var ticket = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme)), Scheme);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

/// <summary>The real API (its filters, middleware, controllers, JSON) on an in-memory database and a fake sign-in.</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _database = Guid.NewGuid().ToString();
    public FakeEntitlements Entitlements { get; } = new();

    /// <summary>Sign in from test headers. A subclass turns it off to run the API's real JWT validation.</summary>
    protected virtual bool UseFakeSignIn => true;

    protected virtual void ConfigureMore(IServiceCollection services) { }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // The settings the API insists on: none of them is called in these tests.
        builder.UseSetting("ConnectionStrings:WaterWorksConnection", "server=unused");
        builder.UseSetting("ConnectionStrings:Redis", "localhost:1,abortConnect=false");
        builder.UseSetting("ApiServices:TenantService", "http://localhost:1");
        builder.UseSetting("ApiServices:AuthService", "http://localhost:1");
        builder.UseSetting("AuditEngine:Enabled", "false");
        builder.UseSetting("Database:MigrateOnStartup", "false");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<WaterWorksContext>>();
            services.RemoveAll(typeof(Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<WaterWorksContext>));
            services.AddDbContext<WaterWorksContext>((provider, options) => options
                .UseInMemoryDatabase(_database)
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
                .AddWaterWorksInterceptors(provider.GetRequiredService<ITenantProvider>()));

            // The permission lookup asks Tenant Service: leave the claims exactly as the test gave them.
            services.RemoveAll<Microsoft.AspNetCore.Authentication.IClaimsTransformation>();
            services.AddSingleton<Microsoft.AspNetCore.Authentication.IClaimsTransformation, PassThroughClaims>();
            services.RemoveAll<IEntitlementProvider>();
            services.AddSingleton<IEntitlementProvider>(Entitlements);

            if (UseFakeSignIn)
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultScheme = TestAuthHandler.Scheme;
                    options.DefaultAuthenticateScheme = TestAuthHandler.Scheme;
                    options.DefaultChallengeScheme = TestAuthHandler.Scheme;
                }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.Scheme, _ => { });
            }

            ConfigureMore(services);
        });
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>A client signed in as someone in a location, holding exactly these permission codes.</summary>
    public HttpClient ClientFor(Guid tenantId, params string[] permissions)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add("X-Test-Tenant", tenantId.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Permissions", string.Join(',', permissions));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }
}
