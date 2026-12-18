using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Import;

namespace WaterWorks.Api.Controllers;

/// <summary>Bulk load of consumers, their meters and opening balances: check first, then load.</summary>
[Route("api/v1/import")]
[ApiController]
[RequirePermission("waterworks:Data Import:Run")]
public class ImportController(IConsumerImportService import) : ControllerBase
{
    /// <summary>What a load would do, row by row. Changes nothing.</summary>
    [HttpPost("consumers/preview")]
    public async Task<ActionResult<ImportPreview>> Preview(ConsumerImportRequest request, CancellationToken token) =>
        Ok(await import.PreviewAsync(request, token));

    /// <summary>Loads the file. Send the same <c>key</c> again to retry safely: nothing is loaded twice.</summary>
    [HttpPost("consumers/commit")]
    public async Task<ActionResult<ImportResult>> Commit(ConsumerImportRequest request, CancellationToken token) =>
        Ok(await import.CommitAsync(request, token));
}
