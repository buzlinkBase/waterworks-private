using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Setup;

namespace WaterWorks.Api.Controllers;

/// <summary>Whether the location's data may be purged on this server.</summary>
public sealed record DevelopmentTools(bool PurgeEnabled);

/// <summary>
/// Tools for working on Water Works itself. On when the API runs as Development. Elsewhere only while
/// <c>Development:AllowPurge</c> is true; without it the purge answers 404.
/// </summary>
[Route("api/v1/development")]
[ApiController]
public class DevelopmentController(IWebHostEnvironment environment, IConfiguration configuration, ILocationResetService reset) : ControllerBase
{
    private bool PurgeEnabled => configuration.GetValue("Development:AllowPurge", environment.IsDevelopment());

    /// <summary>What the Settings page shows.</summary>
    [HttpGet, RequirePermission("waterworks:Location Settings:Edit")]
    public ActionResult<DevelopmentTools> Tools() => Ok(new DevelopmentTools(PurgeEnabled));

    /// <summary>Deletes everything the current location has and gives it its starting data again. Other locations are not touched.</summary>
    [HttpPost("purge-and-reseed"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<LocationResetResult>> PurgeAndReseed(CancellationToken token) =>
        PurgeEnabled ? Ok(await reset.PurgeAndReseedAsync(token)) : NotFound();
}
