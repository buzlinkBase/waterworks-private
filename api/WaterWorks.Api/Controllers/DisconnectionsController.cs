using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using WaterWorks.Core.Approvals;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// Disconnection and reconnection work orders. Listing, approving and doing the field work are separate permissions,
/// and an order is never approved by the person who listed it.
/// </summary>
[Route("api/v1/disconnections")]
[ApiController]
public class DisconnectionsController(IDisconnectionService disconnections) : ControllerBase
{
    [HttpGet("rules"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<DisconnectionRulesDto>> Rules(CancellationToken token) => Ok(await disconnections.GetRulesAsync(token));

    [HttpPut("rules"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<DisconnectionRulesDto>> SaveRules(DisconnectionRulesDto request, CancellationToken token) => Ok(await disconnections.SaveRulesAsync(request, token));

    /// <summary>Consumers past a bill's disconnection date with it still unpaid.</summary>
    [HttpGet("candidates"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<IReadOnlyList<CandidateDto>>> Candidates(CancellationToken token) => Ok(await disconnections.GetCandidatesAsync(token));

    [HttpPost("orders"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> Create(CreateOrdersRequest request, CancellationToken token) => Ok(await disconnections.CreateOrdersAsync(request, token));

    [HttpGet("orders"), RequirePermission("waterworks:Disconnection:View")]
    public async Task<ActionResult<PagedResult<OrderDto>>> Search([FromQuery] OrderQuery query, CancellationToken token) => Ok(await disconnections.SearchAsync(query, token));

    [HttpGet("orders/{id:guid}"), RequirePermission("waterworks:Disconnection:View")]
    public async Task<ActionResult<OrderDto>> Get(Guid id, CancellationToken token) => Ok(await disconnections.GetAsync(id, token));

    [HttpPost("orders/{id:guid}/approve"), RequirePermission("waterworks:Disconnection:Approve")]
    public async Task<ActionResult<OrderDto>> Approve(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ApprovalNote? body, CancellationToken token) => Ok(await disconnections.ApproveAsync(id, token, body?.Note));

    [HttpPost("orders/{id:guid}/reject"), RequirePermission("waterworks:Disconnection:Approve")]
    public async Task<ActionResult<OrderDto>> Reject(Guid id, DecisionRequest request, CancellationToken token) => Ok(await disconnections.RejectAsync(id, request, token));

    [HttpPost("orders/{id:guid}/cancel"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<OrderDto>> Cancel(Guid id, CancellationToken token) => Ok(await disconnections.CancelAsync(id, token));

    [HttpPost("orders/{id:guid}/disconnect"), RequirePermission("waterworks:Disconnection:Execute")]
    public async Task<ActionResult<OrderDto>> Disconnect(Guid id, DisconnectRequest request, CancellationToken token) => Ok(await disconnections.DisconnectAsync(id, request, token));

    [HttpPost("orders/{id:guid}/request-reconnection"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<OrderDto>> RequestReconnection(Guid id, CancellationToken token) => Ok(await disconnections.RequestReconnectionAsync(id, token));

    [HttpPost("orders/{id:guid}/reconnect"), RequirePermission("waterworks:Disconnection:Execute")]
    public async Task<ActionResult<OrderDto>> Reconnect(Guid id, ReconnectRequest request, CancellationToken token) => Ok(await disconnections.ReconnectAsync(id, request, token));
}
