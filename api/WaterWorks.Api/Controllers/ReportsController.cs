using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Exports;
using WaterWorks.Core.Registry;
using WaterWorks.Core.Reports;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Api.Controllers;

/// <summary>Operational reports: view with <c>Water Reports:View</c>, take away as a spreadsheet, a PDF or CSV with <c>Water Reports:Export</c>.</summary>
[Route("api/v1/reports")]
[ApiController]
public class ReportsController(IReportService reports, IReportFiles files, IStructureService structure) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Water Reports:View")]
    public ActionResult<IReadOnlyList<ReportInfo>> Catalog() => Ok(reports.Catalog);

    /// <summary>The routes, with their zones, to narrow a report to. Here because someone who sees reports may not see the setup.</summary>
    [HttpGet("routes"), RequirePermission("waterworks:Water Reports:View")]
    public async Task<ActionResult<IReadOnlyList<RouteDto>>> Routes(CancellationToken token) => Ok(await structure.GetRoutesAsync(null, token));

    [HttpGet("{key}"), RequirePermission("waterworks:Water Reports:View")]
    public async Task<ActionResult<ReportResult>> Run(string key, [FromQuery] ReportQuery query, CancellationToken token) => Ok(await reports.RunAsync(key, query, token));

    [HttpGet("{key}/xlsx"), RequirePermission("waterworks:Water Reports:Export")]
    public async Task<IActionResult> Export(string key, [FromQuery] ReportQuery query, CancellationToken token)
    {
        var file = await reports.ExportAsync(key, query, token);
        return File(file.Content, ExportFile.ContentType, file.FileName);
    }

    [HttpGet("{key}/pdf"), RequirePermission("waterworks:Water Reports:Export")]
    public Task<IActionResult> Pdf(string key, [FromQuery] ReportQuery query, CancellationToken token) => FileAsync(key, ReportFormat.Pdf, query, token);

    [HttpGet("{key}/csv"), RequirePermission("waterworks:Water Reports:Export")]
    public Task<IActionResult> Csv(string key, [FromQuery] ReportQuery query, CancellationToken token) => FileAsync(key, ReportFormat.Csv, query, token);

    private async Task<IActionResult> FileAsync(string key, ReportFormat format, ReportQuery query, CancellationToken token)
    {
        var file = await files.CreateAsync(key, format, query, User.FindFirst("tenantName")?.Value, token);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
