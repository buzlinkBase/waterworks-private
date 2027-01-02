using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Common;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// Meter readings: the sheet of a route, capture (one or a whole route), and review. A meter reader holds
/// only the reading permissions, so the period and route lists they pick from are served here too.
/// </summary>
[Route("api/v1/readings")]
[ApiController]
public class ReadingsController(IReadingService readings, IPeriodService periods, IStructureService structure) : ControllerBase
{
    [HttpGet("periods"), RequirePermission("waterworks:Reading:View")]
    public async Task<ActionResult<IReadOnlyList<PeriodListItem>>> Periods(CancellationToken token) => Ok(await periods.ListAsync(token));

    [HttpGet("routes"), RequirePermission("waterworks:Reading:View")]
    public async Task<ActionResult<IReadOnlyList<RouteDto>>> Routes(CancellationToken token) =>
        Ok((await structure.GetRoutesAsync(null, token)).Where(r => r.IsActive).ToList());

    [HttpGet("sheet"), RequirePermission("waterworks:Reading:View")]
    public async Task<ActionResult<ReadingSheet>> Sheet([FromQuery] Guid periodId, [FromQuery] Guid routeId, CancellationToken token) =>
        Ok(await readings.GetSheetAsync(periodId, routeId, token));

    /// <summary>Finds consumers to read on any route, by account number, name or meter number.</summary>
    [HttpGet("find"), RequirePermission("waterworks:Reading:View")]
    public async Task<ActionResult<ReadingFind>> Find([FromQuery] Guid periodId, [FromQuery] string? search, CancellationToken token) =>
        Ok(await readings.FindAsync(periodId, search, token));

    [HttpPost("capture"), RequirePermission("waterworks:Reading:Capture")]
    public async Task<ActionResult<IReadOnlyList<CaptureOutcome>>> Capture(CaptureRequest request, CancellationToken token) =>
        Ok(await readings.CaptureAsync(request, token));

    [HttpGet, RequirePermission("waterworks:Reading:View")]
    public async Task<ActionResult<PagedResult<ReadingListItem>>> Search([FromQuery] ReadingQuery query, CancellationToken token) =>
        Ok(await readings.SearchAsync(query, token));

    [HttpPost("approve"), RequirePermission("waterworks:Reading:Approve")]
    public async Task<ActionResult<IReadOnlyList<ReviewOutcome>>> Approve(ReviewRequest request, CancellationToken token) =>
        Ok(await readings.ApproveAsync(request.ReadingIds, token));

    [HttpPost("reject"), RequirePermission("waterworks:Reading:Approve")]
    public async Task<ActionResult<IReadOnlyList<ReviewOutcome>>> Reject(ReviewRequest request, CancellationToken token) =>
        Ok(await readings.RejectAsync(request.ReadingIds, request.Reason, token));
}
