using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Surcharges;

namespace WaterWorks.Api.Controllers;

/// <summary>The fixed add-on charges put on every bill. They belong to the price list, so they follow the rates permissions.</summary>
[Route("api/v1/surcharges")]
[ApiController]
public class SurchargesController(ISurchargeService surcharges) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Rates:View")]
    public async Task<ActionResult<IReadOnlyList<SurchargeDto>>> List(CancellationToken token) => Ok(await surcharges.ListAsync(token));

    [HttpPost, RequirePermission("waterworks:Rates:Create")]
    public async Task<ActionResult<SurchargeDto>> Create(SurchargeRequest request, CancellationToken token) => Ok(await surcharges.SaveAsync(null, request, token));

    [HttpPut("{id:guid}"), RequirePermission("waterworks:Rates:Edit")]
    public async Task<ActionResult<SurchargeDto>> Update(Guid id, SurchargeRequest request, CancellationToken token) => Ok(await surcharges.SaveAsync(id, request, token));

    [HttpPost("{id:guid}/clone"), RequirePermission("waterworks:Rates:Create")]
    public async Task<ActionResult<SurchargeDto>> Clone(Guid id, CancellationToken token) => Ok(await surcharges.CloneAsync(id, token));
}
