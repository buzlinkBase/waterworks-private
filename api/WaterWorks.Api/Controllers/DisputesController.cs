using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Aging;
using WaterWorks.Core.Disputes;

namespace WaterWorks.Api.Controllers;

/// <summary>Bill disputes and their rules (what an open dispute holds).</summary>
[Route("api/v1/disputes")]
[ApiController]
public class DisputesController(IDisputeService disputes) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Dispute:View")]
    public async Task<ActionResult<IReadOnlyList<DisputeDto>>> List([FromQuery] bool openOnly, CancellationToken token) => Ok(await disputes.ListAsync(openOnly, token));

    /// <summary>Find the bill to dispute by part of its number, or the consumer's account number or name.</summary>
    [HttpGet("bills"), RequirePermission("waterworks:Dispute:Raise")]
    public async Task<ActionResult<IReadOnlyList<DisputableBill>>> Bills([FromQuery] string? search, CancellationToken token) => Ok(await disputes.SearchBillsAsync(search, token));

    [HttpPost, RequirePermission("waterworks:Dispute:Raise")]
    public async Task<ActionResult<DisputeDto>> Raise(RaiseDisputeRequest request, CancellationToken token) => Ok(await disputes.RaiseAsync(request, token));

    [HttpPost("{id:guid}/close"), RequirePermission("waterworks:Dispute:Resolve")]
    public async Task<ActionResult<DisputeDto>> Close(Guid id, CloseDisputeRequest request, CancellationToken token) => Ok(await disputes.CloseAsync(id, request, token));

    /// <summary>Ask for the memo that corrects the bill. Also needs Adjustment:Request, checked by the service.</summary>
    [HttpPost("{id:guid}/correct"), RequirePermission("waterworks:Dispute:Resolve")]
    public async Task<ActionResult<DisputeDto>> Correct(Guid id, CorrectDisputeRequest request, CancellationToken token) => Ok(await disputes.CorrectAsync(id, request, token));

    [HttpGet("rules"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<DisputeRulesDto>> Rules(CancellationToken token) => Ok(await disputes.GetRulesAsync(token));

    [HttpPut("rules"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<DisputeRulesDto>> SaveRules(DisputeRulesDto request, CancellationToken token) => Ok(await disputes.SaveRulesAsync(request, token));
}

/// <summary>Who owes, by how long it has been open.</summary>
[Route("api/v1/aging")]
[ApiController]
public class AgingController(IAgingService aging) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Ledger:View")]
    public async Task<ActionResult<AgingReport>> Get([FromQuery] DateOnly? asOf, CancellationToken token) => Ok(await aging.GetAsync(asOf, token));

    [HttpGet("buckets"), RequirePermission("waterworks:Ledger:View", "waterworks:Location Settings:View")]
    public async Task<ActionResult<AgingBucketsDto>> Buckets(CancellationToken token) => Ok(await aging.GetBucketsAsync(token));

    [HttpPut("buckets"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<AgingBucketsDto>> SaveBuckets(AgingBucketsDto request, CancellationToken token) => Ok(await aging.SaveBucketsAsync(request, token));
}
