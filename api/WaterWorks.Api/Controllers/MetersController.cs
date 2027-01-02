using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;

namespace WaterWorks.Api.Controllers;

[Route("api/v1/meters")]
[ApiController]
public class MetersController(IMeterService meters) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Meter:View")]
    public async Task<ActionResult<PagedResult<MeterListItem>>> Search([FromQuery] MeterQuery query, CancellationToken token) =>
        Ok(await meters.SearchAsync(query, token));

    [HttpPost, RequirePermission("waterworks:Meter:Create")]
    public async Task<ActionResult<MeterListItem>> Create(MeterRequest request, CancellationToken token) =>
        Ok(await meters.SaveAsync(null, request, token));

    [HttpPut("{id:guid}"), RequirePermission("waterworks:Meter:Edit")]
    public async Task<ActionResult<MeterListItem>> Update(Guid id, MeterRequest request, CancellationToken token) =>
        Ok(await meters.SaveAsync(id, request, token));

    /// <summary>Marks a meter faulty, or back to good (in stock) when it was repaired or wrongly called faulty.</summary>
    [HttpPost("{id:guid}/condition"), RequirePermission("waterworks:Meter:Edit")]
    public async Task<ActionResult<MeterListItem>> SetCondition(Guid id, MeterConditionRequest request, CancellationToken token) =>
        Ok(await meters.SetConditionAsync(id, request, token));

    /// <summary>Who marked the meter faulty or good, when, and why (newest first).</summary>
    [HttpGet("{id:guid}/history"), RequirePermission("waterworks:Meter:View")]
    public async Task<ActionResult<IReadOnlyList<MeterConditionItem>>> History(Guid id, CancellationToken token) =>
        Ok(await meters.HistoryAsync(id, token));

    /// <summary>Corrects the date a meter was installed and the reading it started from, until a bill or a charge has counted from it.</summary>
    [HttpPut("assignments/{assignmentId:guid}/installation"), RequirePermission("waterworks:Meter:Edit")]
    public async Task<IActionResult> CorrectInstallation(Guid assignmentId, CorrectInstallationRequest request, CancellationToken token)
    {
        await meters.CorrectInstallationAsync(assignmentId, request, token);
        return NoContent();
    }

    /// <summary>What taking the meter off would charge: the usage since the last bill.</summary>
    [HttpGet("assignments/{assignmentId:guid}/remove-preview"), RequirePermission("waterworks:Meter:Edit")]
    public async Task<ActionResult<TakeOffPreview>> PreviewRemove(Guid assignmentId, [FromQuery] DateOnly? on, [FromQuery] decimal? reading, CancellationToken token) =>
        Ok(await meters.PreviewUnassignAsync(assignmentId, on, reading, token));

    /// <summary>Takes a meter off a consumer (end of an assignment) and charges its last usage.</summary>
    [HttpPost("assignments/{assignmentId:guid}/remove"), RequirePermission("waterworks:Meter:Edit")]
    public async Task<IActionResult> Remove(Guid assignmentId, UnassignMeterRequest request, CancellationToken token)
    {
        await meters.UnassignAsync(assignmentId, request, token);
        return NoContent();
    }
}
