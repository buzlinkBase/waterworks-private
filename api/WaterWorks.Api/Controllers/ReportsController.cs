using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Exports;
using WaterWorks.Core.Reports;

namespace WaterWorks.Api.Controllers;

/// <summary>Operational reports: view with <c>Water Reports:View</c>, download as a spreadsheet with <c>Water Reports:Export</c>.</summary>
[Route("api/v1/reports")]
[ApiController]
public class ReportsController(IReportService reports) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Water Reports:View")]
    public ActionResult<IReadOnlyList<ReportInfo>> Catalog() => Ok(reports.Catalog);

    [HttpGet("{key}"), RequirePermission("waterworks:Water Reports:View")]
    public async Task<ActionResult<ReportResult>> Run(string key, [FromQuery] ReportQuery query, CancellationToken token) => Ok(await reports.RunAsync(key, query, token));

    [HttpGet("{key}/xlsx"), RequirePermission("waterworks:Water Reports:Export")]
    public async Task<IActionResult> Export(string key, [FromQuery] ReportQuery query, CancellationToken token)
    {
        var file = await reports.ExportAsync(key, query, token);
        return File(file.Content, ExportFile.ContentType, file.FileName);
    }
}
