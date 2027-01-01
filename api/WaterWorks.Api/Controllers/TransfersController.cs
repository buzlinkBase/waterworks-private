using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Common;
using WaterWorks.Core.Transfers;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// Moving a connection to another place. The same people do it as a new connection, so it takes the service application
/// permissions: Create asks, Inspect visits, Approve decides, Install carries it out. The rules follow the location settings'.
/// </summary>
[Route("api/v1/transfers")]
[ApiController]
public class TransfersController(ITransferService transfers) : ControllerBase
{
    // Whoever works on a transfer needs to know the rules it follows.
    [HttpGet("rules"), RequirePermission("waterworks:Location Settings:View", "waterworks:Service Application:View")]
    public async Task<ActionResult<TransferRulesDto>> Rules(CancellationToken token) => Ok(await transfers.GetRulesAsync(token));

    [HttpPut("rules"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<TransferRulesDto>> SaveRules(TransferRulesDto request, CancellationToken token) => Ok(await transfers.SaveRulesAsync(request, token));

    /// <summary>What a consumer owes under the rules, and what stops a transfer from being asked for.</summary>
    [HttpGet("check/{consumerId:guid}"), RequirePermission("waterworks:Service Application:Create")]
    public async Task<ActionResult<TransferCheck>> Check(Guid consumerId, CancellationToken token) => Ok(await transfers.CheckAsync(consumerId, token));

    [HttpGet, RequirePermission("waterworks:Service Application:View")]
    public async Task<ActionResult<PagedResult<TransferDto>>> Search([FromQuery] TransferQuery query, CancellationToken token) => Ok(await transfers.SearchAsync(query, token));

    [HttpGet("{id:guid}"), RequirePermission("waterworks:Service Application:View")]
    public async Task<ActionResult<TransferDto>> Get(Guid id, CancellationToken token) => Ok(await transfers.GetAsync(id, token));

    [HttpPost, RequirePermission("waterworks:Service Application:Create")]
    public async Task<ActionResult<TransferDto>> Ask(TransferRequest request, CancellationToken token) => Ok(await transfers.RequestAsync(request, token));

    [HttpPut("{id:guid}/documents"), RequirePermission("waterworks:Service Application:Create")]
    public async Task<ActionResult<TransferDto>> SaveDocuments(Guid id, TransferDocumentsRequest request, CancellationToken token) => Ok(await transfers.SaveDocumentsAsync(id, request, token));

    [HttpPost("{id:guid}/inspect"), RequirePermission("waterworks:Service Application:Inspect")]
    public async Task<ActionResult<TransferDto>> Inspect(Guid id, TransferInspectRequest request, CancellationToken token) => Ok(await transfers.InspectAsync(id, request, token));

    [HttpPost("{id:guid}/approve"), RequirePermission("waterworks:Service Application:Approve")]
    public async Task<ActionResult<TransferDto>> Approve(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ApprovalNote? body, CancellationToken token) => Ok(await transfers.ApproveAsync(id, token, body?.Note));

    [HttpPost("{id:guid}/reject"), RequirePermission("waterworks:Service Application:Approve")]
    public async Task<ActionResult<TransferDto>> Reject(Guid id, DecisionRequest request, CancellationToken token) => Ok(await transfers.RejectAsync(id, request, token));

    [HttpPost("{id:guid}/cancel"), RequirePermission("waterworks:Service Application:Create")]
    public async Task<ActionResult<TransferDto>> Cancel(Guid id, CancellationToken token) => Ok(await transfers.CancelAsync(id, token));

    /// <summary>What a reading would charge, and what still stops the move.</summary>
    [HttpGet("{id:guid}/move-preview"), RequirePermission("waterworks:Service Application:Install")]
    public async Task<ActionResult<MovePreview>> PreviewMove(Guid id, [FromQuery] DateOnly? on, [FromQuery] decimal? reading, [FromQuery] bool otherMeter, CancellationToken token) =>
        Ok(await transfers.PreviewMoveAsync(id, on, reading, otherMeter, token));

    [HttpPost("{id:guid}/move"), RequirePermission("waterworks:Service Application:Install")]
    public async Task<ActionResult<TransferDto>> Move(Guid id, MoveRequest request, CancellationToken token) => Ok(await transfers.MoveAsync(id, request, token));
}
