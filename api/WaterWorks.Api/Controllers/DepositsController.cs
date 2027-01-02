using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Deposits;
using WaterWorks.Core.Exports;

namespace WaterWorks.Api.Controllers;

/// <summary>The deposits of new connections, and those held from before Water Works: who paid one, what is held now, and what was given back. Also what consumers hold in advance.</summary>
[Route("api/v1/deposits")]
[ApiController]
public class DepositsController(IDepositService deposits) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Ledger:View")]
    public async Task<ActionResult<DepositReport>> Get(CancellationToken token) => Ok(await deposits.GetAsync(token));

    [HttpGet("export"), RequirePermission("waterworks:Ledger:Export")]
    public async Task<IActionResult> Export(CancellationToken token) => File(await deposits.ExportAsync(token), ExportFile.ContentType, "deposits.xlsx");

    [HttpGet("advances/export"), RequirePermission("waterworks:Ledger:Export")]
    public async Task<IActionResult> ExportAdvances(CancellationToken token) => File(await deposits.ExportAdvancesAsync(token), ExportFile.ContentType, "advance-payments.xlsx");

    /// <summary>Takes back a deposit that was loaded by mistake. It takes the permission that loads them.</summary>
    [HttpDelete("{id:guid}"), RequirePermission("waterworks:Data Import:Run")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken token)
    {
        await deposits.RemoveAsync(id, token);
        return NoContent();
    }
}
