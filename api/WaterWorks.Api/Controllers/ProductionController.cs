using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Production;

namespace WaterWorks.Api.Controllers;

/// <summary>Water produced: the sources and zone meters are master data, and what they measured each month is recorded like a reading.</summary>
[Route("api/v1/production")]
[ApiController]
public class ProductionController(IProductionService production) : ControllerBase
{
    [HttpGet("sources"), RequirePermission("waterworks:Reading:View", "waterworks:Reading:Capture", "waterworks:Master Data:View")]
    public async Task<ActionResult<IReadOnlyList<WaterSourceDto>>> Sources(CancellationToken token) => Ok(await production.GetSourcesAsync(token));

    [HttpPost("sources"), RequirePermission("waterworks:Master Data:Create")]
    public async Task<ActionResult<WaterSourceDto>> Create(WaterSourceRequest request, CancellationToken token) => Ok(await production.SaveSourceAsync(null, request, token));

    [HttpPut("sources/{id:guid}"), RequirePermission("waterworks:Master Data:Edit")]
    public async Task<ActionResult<WaterSourceDto>> Update(Guid id, WaterSourceRequest request, CancellationToken token) => Ok(await production.SaveSourceAsync(id, request, token));

    [HttpGet("periods/{periodId:guid}"), RequirePermission("waterworks:Reading:View", "waterworks:Reading:Capture")]
    public async Task<ActionResult<ProductionSheet>> Sheet(Guid periodId, CancellationToken token) => Ok(await production.GetSheetAsync(periodId, token));

    [HttpPut("periods/{periodId:guid}/sources/{sourceId:guid}"), RequirePermission("waterworks:Reading:Capture")]
    public async Task<ActionResult<ProductionSheet>> Record(Guid periodId, Guid sourceId, ProductionRequest request, CancellationToken token) => Ok(await production.RecordAsync(periodId, sourceId, request, token));

    [HttpDelete("periods/{periodId:guid}/sources/{sourceId:guid}"), RequirePermission("waterworks:Reading:Capture")]
    public async Task<ActionResult<ProductionSheet>> Clear(Guid periodId, Guid sourceId, CancellationToken token) => Ok(await production.ClearAsync(periodId, sourceId, token));
}
