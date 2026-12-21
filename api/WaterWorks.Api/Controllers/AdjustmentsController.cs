using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using WaterWorks.Core.Approvals;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Adjustments;
using WaterWorks.Core.Common;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// Credit and debit memos. Asking and deciding are separate permissions, and the service refuses a decision
/// by the person who asked.
/// </summary>
[Route("api/v1/adjustments")]
[ApiController]
public class AdjustmentsController(IAdjustmentService adjustments) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Adjustment:View")]
    public async Task<ActionResult<PagedResult<AdjustmentDto>>> Search([FromQuery] AdjustmentQuery query, CancellationToken token) => Ok(await adjustments.SearchAsync(query, token));

    [HttpGet("{id:guid}"), RequirePermission("waterworks:Adjustment:View")]
    public async Task<ActionResult<AdjustmentDto>> Get(Guid id, CancellationToken token) => Ok(await adjustments.GetAsync(id, token));

    /// <summary>The consumer's posted bills, to link a memo to.</summary>
    [HttpGet("bills"), RequirePermission("waterworks:Adjustment:Request")]
    public async Task<ActionResult<IReadOnlyList<BillOption>>> Bills([FromQuery] Guid consumerId, CancellationToken token) => Ok(await adjustments.GetBillsAsync(consumerId, token));

    [HttpPost, RequirePermission("waterworks:Adjustment:Request")]
    public async Task<ActionResult<AdjustmentDto>> Request(AdjustmentRequest request, CancellationToken token) => Ok(await adjustments.RequestAsync(request, token));

    [HttpPost("{id:guid}/cancel"), RequirePermission("waterworks:Adjustment:Request")]
    public async Task<ActionResult<AdjustmentDto>> Cancel(Guid id, CancellationToken token) => Ok(await adjustments.CancelAsync(id, token));

    [HttpPost("{id:guid}/approve"), RequirePermission("waterworks:Adjustment:Approve")]
    public async Task<ActionResult<AdjustmentDto>> Approve(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ApprovalNote? body, CancellationToken token) => Ok(await adjustments.ApproveAsync(id, token, body?.Note));

    [HttpPost("{id:guid}/reject"), RequirePermission("waterworks:Adjustment:Approve")]
    public async Task<ActionResult<AdjustmentDto>> Reject(Guid id, AdjustmentDecision request, CancellationToken token) => Ok(await adjustments.RejectAsync(id, request, token));
}
