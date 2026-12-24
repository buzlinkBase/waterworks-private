using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Setup;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// The current location's Water Works setup. A location is the platform's company (tenant); creating
/// it happens in Admin, and this is the Water Works half: seeding its defaults on demand.
/// </summary>
[Route("api/v1/[controller]")]
[ApiController]
public class LocationController(ILocationSetupService setup, ISetupChecklistService checklist, IMigrationService migration) : ControllerBase
{
    /// <summary>Whether this location has been set up. Any signed-in member of a location with Water Works may ask.</summary>
    [HttpGet("status")]
    public async Task<ActionResult<LocationStatus>> Status(CancellationToken token) =>
        Ok(await setup.GetStatusAsync(token));

    /// <summary>What the location has set up so far, for the Home page.</summary>
    [HttpGet("checklist")]
    public async Task<ActionResult<IReadOnlyList<ChecklistItem>>> Checklist(CancellationToken token) => Ok(await checklist.GetAsync(token));

    /// <summary>The migration's steps and whether it was declared complete. The menu asks, so any member may.</summary>
    [HttpGet("migration")]
    public async Task<ActionResult<MigrationStatus>> Migration(CancellationToken token) => Ok(await migration.GetAsync(token));

    [HttpPost("migration/complete")]
    [RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<MigrationStatus>> CompleteMigration(CancellationToken token) => Ok(await migration.CompleteAsync(token));

    [HttpPost("migration/reopen")]
    [RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<MigrationStatus>> ReopenMigration(CancellationToken token) => Ok(await migration.ReopenAsync(token));

    /// <summary>
    /// "Set up this location". Safe to call again: it is also the retry after a failure and the
    /// catch-up after a release adds defaults. Returns the status, which is Failed with the reason when
    /// a step stopped.
    /// </summary>
    [HttpPost("setup")]
    [RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<LocationStatus>> Setup(CancellationToken token) =>
        Ok(await setup.SetupAsync(token));
}
