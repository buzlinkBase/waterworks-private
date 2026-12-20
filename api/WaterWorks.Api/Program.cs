using Microsoft.AspNetCore.HttpOverrides;
using Onepunch.Common.Web.Subscriptions;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Api.Extensions;
using WaterWorks.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.RegisterWaterWorks();

var app = builder.Build();

// Development: bring the database up to date on start. Elsewhere it is a deliberate release step
// (dotnet ef database update), or switch it on with Database:MigrateOnStartup.
if (app.Configuration.GetValue("Database:MigrateOnStartup", app.Environment.IsDevelopment()))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<WaterWorksContext>().Database.Migrate();
}

// Behind a proxy (nginx): take the client address and scheme from its headers.
var forwarded = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
};
forwarded.KnownNetworks.Clear();
forwarded.KnownProxies.Clear();
app.UseForwardedHeaders(forwarded);

app.UseExceptionHandler();
// Before authentication: the API docs page itself needs no sign-in (its calls still do).
app.UseWaterWorksSwagger();
app.UseRouting();
app.UseCors(ServiceRegistrations.CorsPolicy);
app.UseAuthentication();
app.UseAuthorization();
// A lapsed subscription (trial ended, suspended, canceled): read-only for the owner, locked for everyone else.
app.UseMiddleware<SubscriptionAccessMiddleware>();
app.MapControllers();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "waterworks" })).AllowAnonymous();

app.Run();

// Lets the integration tests start the app.
public partial class Program;
