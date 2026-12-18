using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Approvals;

namespace WaterWorks.Api.Controllers;

/// <summary>What is waiting for the caller to decide, and the location's approval rules.</summary>
[Route("api/v1/approvals")]
[ApiController]
public class ApprovalsController(IApprovalService approvals) : ControllerBase
{
    [HttpGet("inbox"), RequirePermission("waterworks:Adjustment:Approve", "waterworks:Discount:Approve")]
    public async Task<ActionResult<ApprovalInbox>> Inbox(CancellationToken token) =>
        Ok(await approvals.GetInboxAsync(new ApprovalCaller(
            User.HasAnyPermission("waterworks:Adjustment:Approve"), User.HasAnyPermission("waterworks:Adjustment:ApproveLarge"), User.HasAnyPermission("waterworks:Discount:Approve")), token));

    [HttpGet("rules"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<ApprovalRulesDto>> Rules(CancellationToken token) => Ok(await approvals.GetRulesAsync(token));

    [HttpPut("rules"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<ApprovalRulesDto>> SaveRules(ApprovalRulesDto request, CancellationToken token) => Ok(await approvals.SaveRulesAsync(request, token));
}
