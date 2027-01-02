using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Analytics;

namespace WaterWorks.Api.Controllers;

/// <summary>Figures behind the dashboard and the analytics pages: view with <c>Water Reports:View</c>.</summary>
[Route("api/v1/analytics")]
[ApiController]
public class AnalyticsController(IAnalyticsService analytics) : ControllerBase
{
    [HttpGet("dashboard"), RequirePermission("waterworks:Water Reports:View")]
    public async Task<ActionResult<DashboardDto>> Dashboard(CancellationToken token) => Ok(await analytics.DashboardAsync(token));

    /// <summary>One page of charts: billing, collections, receivables, water, service, corrections, approvals or classifications.</summary>
    [HttpGet("{area}"), RequirePermission("waterworks:Water Reports:View")]
    public async Task<ActionResult<AnalyticsResult>> Get(AnalyticsArea area, [FromQuery] AnalyticsQuery query, CancellationToken token) => Ok(await analytics.GetAsync(area, query, token));

    /// <summary>What one figure is made of.</summary>
    [HttpGet("{area}/records"), RequirePermission("waterworks:Water Reports:View")]
    public async Task<ActionResult<AnalyticsRecords>> Records(AnalyticsArea area, [FromQuery] AnalyticsQuery query, [FromQuery] AnalyticsDrill drill, CancellationToken token) =>
        Ok(await analytics.RecordsAsync(area, query, drill, token));
}
