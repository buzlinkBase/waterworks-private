using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Registry;

namespace WaterWorks.Api.Controllers;

/// <summary>Barangays, zones and routes of the current location. Never deleted, only made inactive.</summary>
[Route("api/v1/structure")]
[ApiController]
public class StructureController(IStructureService structure) : ControllerBase
{
    [HttpGet("barangays"), RequirePermission("waterworks:Structure:View")]
    public async Task<ActionResult<IReadOnlyList<BarangayDto>>> Barangays(CancellationToken token) => Ok(await structure.GetBarangaysAsync(token));

    [HttpPost("barangays"), RequirePermission("waterworks:Structure:Create")]
    public async Task<ActionResult<BarangayDto>> CreateBarangay(BarangayRequest request, CancellationToken token) => Ok(await structure.SaveBarangayAsync(null, request, token));

    [HttpPut("barangays/{id:guid}"), RequirePermission("waterworks:Structure:Edit")]
    public async Task<ActionResult<BarangayDto>> UpdateBarangay(Guid id, BarangayRequest request, CancellationToken token) => Ok(await structure.SaveBarangayAsync(id, request, token));

    [HttpGet("zones"), RequirePermission("waterworks:Structure:View")]
    public async Task<ActionResult<IReadOnlyList<ZoneDto>>> Zones([FromQuery] Guid? barangayId, CancellationToken token) => Ok(await structure.GetZonesAsync(barangayId, token));

    [HttpPost("zones"), RequirePermission("waterworks:Structure:Create")]
    public async Task<ActionResult<ZoneDto>> CreateZone(ZoneRequest request, CancellationToken token) => Ok(await structure.SaveZoneAsync(null, request, token));

    [HttpPut("zones/{id:guid}"), RequirePermission("waterworks:Structure:Edit")]
    public async Task<ActionResult<ZoneDto>> UpdateZone(Guid id, ZoneRequest request, CancellationToken token) => Ok(await structure.SaveZoneAsync(id, request, token));

    [HttpGet("routes"), RequirePermission("waterworks:Structure:View")]
    public async Task<ActionResult<IReadOnlyList<RouteDto>>> Routes([FromQuery] Guid? zoneId, CancellationToken token) => Ok(await structure.GetRoutesAsync(zoneId, token));

    [HttpPost("routes"), RequirePermission("waterworks:Structure:Create")]
    public async Task<ActionResult<RouteDto>> CreateRoute(RouteRequest request, CancellationToken token) => Ok(await structure.SaveRouteAsync(null, request, token));

    [HttpPut("routes/{id:guid}"), RequirePermission("waterworks:Structure:Edit")]
    public async Task<ActionResult<RouteDto>> UpdateRoute(Guid id, RouteRequest request, CancellationToken token) => Ok(await structure.SaveRouteAsync(id, request, token));

    /// <summary>The route's consumers in walking order, to arrange them.</summary>
    [HttpGet("routes/{id:guid}/walk"), RequirePermission("waterworks:Consumer:View")]
    public async Task<ActionResult<RouteWalk>> Walk(Guid id, CancellationToken token) => Ok(await structure.GetRouteWalkAsync(id, token));

    [HttpPut("routes/{id:guid}/walk"), RequirePermission("waterworks:Consumer:Edit")]
    public async Task<ActionResult<RouteWalk>> Arrange(Guid id, ArrangeRouteRequest request, CancellationToken token) => Ok(await structure.ArrangeRouteAsync(id, request, token));
}
