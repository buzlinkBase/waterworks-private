using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Reports;

namespace WaterWorks.Api.Controllers;

/// <summary>Reports that email themselves. Whoever may export reports may schedule one, and only such members can receive one.</summary>
[Route("api/v1/report-schedules")]
[ApiController]
public class ReportSchedulesController(IReportScheduleService schedules) : ControllerBase
{
    private string? LocationName => User.FindFirst("tenantName")?.Value;

    [HttpGet, RequirePermission(ReportScheduleService.Permission)]
    public async Task<ActionResult<IReadOnlyList<ReportScheduleDto>>> Get(CancellationToken token) => Ok(await schedules.GetAsync(token));

    [HttpGet("recipients"), RequirePermission(ReportScheduleService.Permission)]
    public async Task<ActionResult<IReadOnlyList<ReportRecipient>>> Recipients(CancellationToken token) => Ok(await schedules.GetRecipientsAsync(token));

    [HttpPost, RequirePermission(ReportScheduleService.Permission)]
    public async Task<ActionResult<ReportScheduleDto>> Create(ReportScheduleRequest request, CancellationToken token) => Ok(await schedules.SaveAsync(null, request, LocationName, token));

    [HttpPut("{id:guid}"), RequirePermission(ReportScheduleService.Permission)]
    public async Task<ActionResult<ReportScheduleDto>> Update(Guid id, ReportScheduleRequest request, CancellationToken token) => Ok(await schedules.SaveAsync(id, request, LocationName, token));

    [HttpDelete("{id:guid}"), RequirePermission(ReportScheduleService.Permission)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken token) { await schedules.DeleteAsync(id, token); return Ok(); }

    /// <summary>Sends it at once to the people on its list. Returns how many.</summary>
    [HttpPost("{id:guid}/send"), RequirePermission(ReportScheduleService.Permission)]
    public async Task<ActionResult<int>> SendNow(Guid id, CancellationToken token) => Ok(await schedules.SendNowAsync(id, token));
}
