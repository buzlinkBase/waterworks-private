using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using WaterWorks.Core.Approvals;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Applications;
using WaterWorks.Core.Common;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// New connection applications and the fee schedule. Taking, inspecting, approving and installing are separate
/// permissions, and approval is refused for the person who took the application.
/// </summary>
[Route("api/v1/applications")]
[ApiController]
public class ApplicationsController(IApplicationService applications) : ControllerBase
{
    [HttpGet("fees"), RequirePermission("waterworks:Service Application:View")]
    public async Task<ActionResult<IReadOnlyList<FeeDto>>> Fees(CancellationToken token) => Ok(await applications.GetFeesAsync(token));

    [HttpPost("fees"), RequirePermission("waterworks:Service Application:Manage")]
    public async Task<ActionResult<FeeDto>> CreateFee(FeeRequest request, CancellationToken token) => Ok(await applications.SaveFeeAsync(null, request, token));

    [HttpPut("fees/{id:guid}"), RequirePermission("waterworks:Service Application:Manage")]
    public async Task<ActionResult<FeeDto>> UpdateFee(Guid id, FeeRequest request, CancellationToken token) => Ok(await applications.SaveFeeAsync(id, request, token));

    [HttpGet, RequirePermission("waterworks:Service Application:View")]
    public async Task<ActionResult<PagedResult<ApplicationDto>>> Search([FromQuery] ApplicationQuery query, CancellationToken token) => Ok(await applications.SearchAsync(query, token));

    [HttpGet("{id:guid}"), RequirePermission("waterworks:Service Application:View")]
    public async Task<ActionResult<ApplicationDto>> Get(Guid id, CancellationToken token) => Ok(await applications.GetAsync(id, token));

    [HttpPost, RequirePermission("waterworks:Service Application:Create")]
    public async Task<ActionResult<ApplicationDto>> Apply(ApplyRequest request, CancellationToken token) => Ok(await applications.ApplyAsync(request, token));

    [HttpPost("{id:guid}/cancel"), RequirePermission("waterworks:Service Application:Create")]
    public async Task<ActionResult<ApplicationDto>> Cancel(Guid id, CancellationToken token) => Ok(await applications.CancelAsync(id, token));

    [HttpPost("{id:guid}/inspect"), RequirePermission("waterworks:Service Application:Inspect")]
    public async Task<ActionResult<ApplicationDto>> Inspect(Guid id, InspectRequest request, CancellationToken token) => Ok(await applications.InspectAsync(id, request, token));

    [HttpPost("{id:guid}/approve"), RequirePermission("waterworks:Service Application:Approve")]
    public async Task<ActionResult<ApplicationDto>> Approve(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ApprovalNote? body, CancellationToken token) => Ok(await applications.ApproveAsync(id, token, body?.Note));

    [HttpPost("{id:guid}/reject"), RequirePermission("waterworks:Service Application:Approve")]
    public async Task<ActionResult<ApplicationDto>> Reject(Guid id, DecisionRequest request, CancellationToken token) => Ok(await applications.RejectAsync(id, request, token));

    /// <summary>Asks to waive fees: a credit memo, so it takes the memo permission and goes through the memo approval.</summary>
    [HttpPost("{id:guid}/fee-waiver"), RequirePermission("waterworks:Adjustment:Request")]
    public async Task<ActionResult<ApplicationDto>> RequestFeeWaiver(Guid id, FeeWaiverRequest request, CancellationToken token) => Ok(await applications.RequestFeeWaiverAsync(id, request, token));

    [HttpPost("{id:guid}/install"), RequirePermission("waterworks:Service Application:Install")]
    public async Task<ActionResult<ApplicationDto>> Install(Guid id, InstallRequest request, CancellationToken token) => Ok(await applications.InstallAsync(id, request, token));

    [HttpPost("{id:guid}/activate"), RequirePermission("waterworks:Service Application:Install")]
    public async Task<ActionResult<ApplicationDto>> Activate(Guid id, CancellationToken token) => Ok(await applications.ActivateAsync(id, token));
}
