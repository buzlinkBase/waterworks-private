using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Registry;

namespace WaterWorks.Api.Controllers;

/// <summary>The consumers of the current location and their coordinates, for the map.</summary>
[Route("api/v1/consumer-map")]
[ApiController]
public class ConsumerMapController(IConsumerMapService map) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Consumer:View")]
    public async Task<ActionResult<ConsumerMap>> Get(CancellationToken token) => Ok(await map.GetAsync(token));

    [HttpPut("{consumerId:guid}"), RequirePermission("waterworks:Consumer:Edit")]
    public async Task<IActionResult> Place(Guid consumerId, PlaceConsumerRequest request, CancellationToken token)
    {
        await map.PlaceAsync(consumerId, request, token);
        return NoContent();
    }
}
