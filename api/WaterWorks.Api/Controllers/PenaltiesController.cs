using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Penalties;

namespace WaterWorks.Api.Controllers;

/// <summary>The location's late-payment penalty rule. It is a location setting, so it follows the settings permissions.</summary>
[Route("api/v1/penalties")]
[ApiController]
public class PenaltiesController(IPenaltyService penalties) : ControllerBase
{
    [HttpGet("rule"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<PenaltyRuleDto>> Get(CancellationToken token) => Ok(await penalties.GetAsync(token));

    [HttpPut("rule"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<PenaltyRuleDto>> Save(PenaltyRuleDto request, CancellationToken token) => Ok(await penalties.SaveAsync(request, token));
}
