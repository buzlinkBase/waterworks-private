using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Setup;

namespace WaterWorks.Api.Controllers;

/// <summary>Tools for working on Water Works itself. Every one answers 404 unless the API runs as Development.</summary>
[Route("api/v1/development")]
[ApiController]
public class DevelopmentController(IWebHostEnvironment environment, ILocationResetService reset) : ControllerBase
{
    /// <summary>Deletes everything the current location has and gives it its starting data again. Other locations are not touched.</summary>
    [HttpPost("purge-and-reseed"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<LocationResetResult>> PurgeAndReseed(CancellationToken token) =>
        environment.IsDevelopment() ? Ok(await reset.PurgeAndReseedAsync(token)) : NotFound();
}
