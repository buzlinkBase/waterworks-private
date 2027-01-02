using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Approvals;

namespace WaterWorks.Api.Controllers;

/// <summary>What is waiting to be decided, and how the location approves things: workflows, delegations, settings.</summary>
[Route("api/v1/approvals")]
[ApiController]
public class ApprovalsController(IApprovalService approvals, IApprovalWorkflowService workflows, IApprovalDelegationService delegations) : ControllerBase
{
    private const string Adjustment = "waterworks:Adjustment:Approve";
    private const string Discount = "waterworks:Discount:Approve";
    private const string Connection = "waterworks:Service Application:Approve";
    private const string Disconnection = "waterworks:Disconnection:Approve";
    private const string JobOrder = "waterworks:Job Order:Approve";
    private const string SettingsView = "waterworks:Location Settings:View";
    private const string SettingsEdit = "waterworks:Location Settings:Edit";

    private bool ManagesAll => User.HasAnyPermission(SettingsEdit);

    [HttpGet("inbox"), RequirePermission(Adjustment, Discount, Connection, Disconnection, JobOrder)]
    public async Task<ActionResult<ApprovalInbox>> Inbox([FromQuery] bool all, CancellationToken token) => Ok(await approvals.GetInboxAsync(all, token));

    [HttpPost("{type}/{requestId:guid}/reassign"), RequirePermission(Adjustment, Discount, Connection, Disconnection, JobOrder)]
    public async Task<IActionResult> Reassign(string type, Guid requestId, ReassignRequest request, CancellationToken token)
    {
        await approvals.ReassignAsync(type, requestId, request, token);
        return NoContent();
    }

    [HttpGet("rules"), RequirePermission(SettingsView)]
    public async Task<ActionResult<ApprovalRulesDto>> Rules(CancellationToken token) => Ok(await approvals.GetRulesAsync(token));

    [HttpPut("rules"), RequirePermission(SettingsEdit)]
    public async Task<ActionResult<ApprovalRulesDto>> SaveRules(ApprovalRulesDto request, CancellationToken token) => Ok(await approvals.SaveRulesAsync(request, token));

    /// <summary>Members and roles a workflow or a delegation can name.</summary>
    [HttpGet("options"), RequirePermission(SettingsView, Adjustment, Discount, Connection, Disconnection, JobOrder)]
    public async Task<ActionResult<ApprovalOptions>> Options(CancellationToken token) => Ok(await workflows.GetOptionsAsync(token));

    [HttpGet("workflows"), RequirePermission(SettingsView)]
    public async Task<ActionResult<IReadOnlyList<WorkflowDto>>> Workflows(CancellationToken token) => Ok(await workflows.GetAsync(token));

    [HttpPost("workflows"), RequirePermission(SettingsEdit)]
    public async Task<ActionResult<WorkflowDto>> Create(WorkflowRequest request, CancellationToken token) => Ok(await workflows.SaveAsync(null, request, token));

    [HttpPut("workflows/{id:guid}"), RequirePermission(SettingsEdit)]
    public async Task<ActionResult<WorkflowDto>> Update(Guid id, WorkflowRequest request, CancellationToken token) => Ok(await workflows.SaveAsync(id, request, token));

    [HttpPut("workflows/{id:guid}/active"), RequirePermission(SettingsEdit)]
    public async Task<ActionResult<WorkflowDto>> SetActive(Guid id, SetActiveRequest request, CancellationToken token) => Ok(await workflows.SetActiveAsync(id, request.IsActive, token));

    [HttpDelete("workflows/{id:guid}"), RequirePermission(SettingsEdit)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken token)
    {
        await workflows.DeleteAsync(id, token);
        return NoContent();
    }

    [HttpGet("delegations"), RequirePermission(SettingsView, Adjustment, Discount, Connection, Disconnection)]
    public async Task<ActionResult<IReadOnlyList<DelegationDto>>> Delegations(CancellationToken token) => Ok(await delegations.GetAsync(ManagesAll, token));

    [HttpPost("delegations"), RequirePermission(SettingsEdit, Adjustment, Discount, Connection, Disconnection)]
    public async Task<ActionResult<DelegationDto>> Delegate(DelegationRequest request, CancellationToken token) => Ok(await delegations.CreateAsync(request, ManagesAll, token));

    [HttpDelete("delegations/{id:guid}"), RequirePermission(SettingsEdit, Adjustment, Discount, Connection, Disconnection)]
    public async Task<IActionResult> RemoveDelegation(Guid id, CancellationToken token)
    {
        await delegations.DeleteAsync(id, ManagesAll, token);
        return NoContent();
    }
}
