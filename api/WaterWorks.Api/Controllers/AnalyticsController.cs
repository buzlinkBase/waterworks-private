using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Analytics;

namespace WaterWorks.Api.Controllers;

/// <summary>Figures behind the dashboard and the analytics page: view with <c>Water Reports:View</c>.</summary>
[Route("api/v1/analytics")]
[ApiController]
public class AnalyticsController(IAnalyticsService analytics) : ControllerBase
{
    [HttpGet("dashboard"), RequirePermission("waterworks:Water Reports:View")]
    public async Task<ActionResult<DashboardDto>> Dashboard(CancellationToken token) => Ok(await analytics.DashboardAsync(token));

    [HttpGet, RequirePermission("waterworks:Water Reports:View")]
    public async Task<ActionResult<AnalyticsDto>> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken token) => Ok(await analytics.AnalyticsAsync(from, to, token));

    /// <summary>Who pays on time, how the zones compare, how the readings go, and connections cut and made.</summary>
    [HttpGet("details"), RequirePermission("waterworks:Water Reports:View")]
    public async Task<ActionResult<AnalyticsDetailsDto>> Details([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken token) => Ok(await analytics.DetailsAsync(from, to, token));
}
