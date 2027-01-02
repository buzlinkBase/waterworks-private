using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Exports;
using WaterWorks.Core.Registry;

namespace WaterWorks.Api.Controllers;

/// <summary>Spreadsheet exports of lists. Each needs the Export permission of what it exports; money columns need the ledger permission.</summary>
[Route("api/v1/exports")]
[ApiController]
public class ExportsController(IExportService exports) : ControllerBase
{
    [HttpGet("consumers"), RequirePermission("waterworks:Consumer:Export")]
    public async Task<IActionResult> Consumers([FromQuery] ConsumerQuery query, CancellationToken token) =>
        Send(await exports.ConsumersAsync(query, User.HasAnyPermission("waterworks:Ledger:View"), token));

    [HttpGet("ledger/{consumerId:guid}"), RequirePermission("waterworks:Ledger:Export")]
    public async Task<IActionResult> Ledger(Guid consumerId, [FromQuery] LedgerQuery query, CancellationToken token) =>
        Send(await exports.LedgerAsync(consumerId, query, token));

    [HttpGet("aging"), RequirePermission("waterworks:Ledger:Export")]
    public async Task<IActionResult> Aging([FromQuery] DateOnly? asOf, CancellationToken token) => Send(await exports.AgingAsync(asOf, token));

    [HttpGet("payments"), RequirePermission("waterworks:Cashiering:Export")]
    public async Task<IActionResult> Payments([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken token) =>
        Send(await exports.PaymentsAsync(from, to, token));

    private FileContentResult Send(ExportFile file) => File(file.Content, ExportFile.ContentType, file.FileName);
}
