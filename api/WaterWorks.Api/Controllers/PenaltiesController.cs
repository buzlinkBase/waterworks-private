using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Penalties;

namespace WaterWorks.Api.Controllers;

/// <summary>The location's late-payment penalty types. They are location settings, so they follow the settings permissions.</summary>
[Route("api/v1/penalties")]
[ApiController]
public class PenaltiesController(IPenaltyService penalties) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<IReadOnlyList<PenaltyDto>>> List(CancellationToken token) => Ok(await penalties.ListAsync(token));

    [HttpPost, RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<PenaltyDto>> Create(PenaltyRequest request, CancellationToken token) => Ok(await penalties.SaveAsync(null, request, token));

    [HttpPut("{id:guid}"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<PenaltyDto>> Update(Guid id, PenaltyRequest request, CancellationToken token) => Ok(await penalties.SaveAsync(id, request, token));

    [HttpPost("{id:guid}/clone"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<PenaltyDto>> Clone(Guid id, CancellationToken token) => Ok(await penalties.CloneAsync(id, token));
}
