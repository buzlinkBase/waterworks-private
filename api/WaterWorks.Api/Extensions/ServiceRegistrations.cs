using BuzlinkRepository;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Onepunch.AuditEngine;
using Onepunch.AuditEngine.AspNetCore;
using Onepunch.AuditEngine.EntityFrameworkCore;
using Onepunch.Common.Lib.Cache;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Lib.Subscriptions;
using Onepunch.Common.Web.Authorization;
using StackExchange.Redis;
using WaterWorks.Api.Exceptions;
using WaterWorks.Api.Filters;
using WaterWorks.Api.Messaging;
using WaterWorks.Api.Notifications;
using WaterWorks.Api.Providers;
using WaterWorks.Core;
using WaterWorks.Infrastructure;

namespace WaterWorks.Api.Extensions;

public static class ServiceRegistrations
{
    public const string CorsPolicy = "WaterWorksWeb";
    public const string AuditSource = "waterworks-api";

    public static void RegisterWaterWorks(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var services = builder.Services;

        services.AddHttpContextAccessor();
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.Configure<RouteOptions>(o => o.LowercaseUrls = true);

        // Redis: the shared permission, entitlement and JWKS caches.
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(config.GetConnectionString("Redis")!));
        services.AddScoped<ICacheService, RedisCacheService>();

        // Who the request is for: the location (tenant) of the signed-in user.
        services.AddScoped<ITenantProvider, TenantProviderAccessor>();

        // Plan entitlements, resolved by Tenant Service and cached here: read by RequireProduct and by the
        // subscription middleware (a lapsed subscription becomes read-only or locked).
        services.AddTenantEntitlements(config["ApiServices:TenantService"]!, config["ApiServices:TenantServiceApiKey"]);

        // The one database, shared by every location. The tenant is stamped on insert and filtered on read.
        services.AddDbContext<WaterWorksContext>((provider, options) =>
        {
            options.UseWaterWorksMySql(config.GetConnectionString("WaterWorksConnection")!);
            options.AddWaterWorksInterceptors(provider.GetRequiredService<ITenantProvider>());
        });

        // Who changed what, in the same transaction as the change ([Audited] entities).
        services.AddAuditEngine(o =>
        {
            o.Options.SourceName = AuditSource;
            o.Options.Enabled = config.GetValue("AuditEngine:Enabled", true);
            o.UseEntityFrameworkCore<WaterWorksContext>();
            o.UseAspNetCore(claims => claims.OrganizationResolver = CompanyOf);
        });

        services.AddScoped<WaterWorks.Core.Readings.ICurrentUser, HttpCurrentUser>();
        services.AddWaterWorksCore();
        var hasBroker = builder.AddWaterWorksMessaging();
        builder.AddApprovalMessaging(hasBroker);
        builder.AddReportMessaging(hasBroker);

        services.AddControllers(options =>
        {
            options.Filters.Add<ResponseWrapperFilter>();
            options.Filters.Add<SendApprovalNoticesFilter>();
            options.Filters.Add<WaterWorksProductGateFilter>();
            options.Filters.Add<LocationReadyFilter>();
        }).AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        });

        var origins = config.GetSection("Cors:Origins").Get<string[]>() ?? [];
        services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy
            .WithOrigins(origins)
            .AllowCredentials()
            .AllowAnyMethod()
            .AllowAnyHeader()));

        services.AddWaterWorksSwagger();

        AddAuth(builder);
    }

    private static void AddAuth(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var services = builder.Services;

        // Staff permission codes come from Tenant Service (the token no longer lists them), then feed
        // [RequirePermission]. Same as HRIS.
        services.AddHttpClient<WaterWorks.Core.Maintenance.IEmployeeDirectory, Providers.TenantServiceEmployeeDirectory>(c =>
        {
            c.BaseAddress = new Uri(config["ApiServices:TenantService"]!.TrimEnd('/') + "/");
            c.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddTenantServicePermissionLookup(config["ApiServices:TenantService"], config["ApiServices:TenantServiceApiKey"]);

        // Everything needs a signed-in user unless it says [AllowAnonymous].
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                // AuthApi mints "sub" / "email" as the short claim names: keep them as they are.
                options.MapInboundClaims = false;
                // Say why a token was refused: a bare 401 in the browser says nothing about the cause.
                options.Events = new JwtBearerEvents
                {
                    OnAuthenticationFailed = context =>
                    {
                        context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("WaterWorks.Auth")
                            .LogWarning("Token refused on {Method} {Path}: {Reason}", context.Request.Method, context.Request.Path, context.Exception.Message);
                        return Task.CompletedTask;
                    },
                };
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = "Onepunch",
                    ValidateAudience = true,
                    ValidAudience = "Onepunch.AuthService",
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });

        // The Auth service's signing keys (JWKS): in-process, then the shared Redis copy, then fetched.
        services.AddJwksKeyCache(config["ApiServices:AuthService"] ?? "", config.GetConnectionString("Redis"));
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<JwksKeyCache>((options, jwks) =>
            {
                options.TokenValidationParameters.IssuerSigningKeyResolver = JwksServiceCollectionExtensions.CreateSigningKeyResolver(
                    jwks,
                    config["JwtSettings:SigningKey"],
                    // Water Works is new: JWKS only, no shared-secret fallback.
                    config.GetValue<bool?>("JwtSettings:AllowLegacyHmacValidation") ?? false);
            });
    }

    // The request's location for the audit trail.
    private static string? CompanyOf(IServiceProvider services) =>
        services.GetService<ITenantProvider>()?.TenantId is { } id && id != Guid.Empty ? id.ToString() : null;
}
