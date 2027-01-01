using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Documents;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Common;
using WaterWorks.Core.Setup;
using WaterWorks.Core.Disconnections;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// Disconnection and reconnection work orders. Listing, approving and doing the field work are separate permissions,
/// and an order is never approved by the person who listed it.
/// </summary>
[Route("api/v1/disconnections")]
[ApiController]
public class DisconnectionsController(IDisconnectionService disconnections, IBillSettingsService settings) : ControllerBase
{
    /// <summary>Consumers with a bill past its due date, who can be given a notice.</summary>
    [HttpGet("notices"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<IReadOnlyList<NoticeDto>>> Notices(CancellationToken token) => Ok(await disconnections.GetNoticesAsync(null, token));

    /// <summary>The notices of the chosen consumers, one page each.</summary>
    [HttpPost("notices/print"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<IActionResult> PrintNotices(NoticesRequest request, CancellationToken token)
    {
        if (request.ConsumerIds is not { Count: > 0 } ids) throw new RuleException("Choose at least one consumer.");
        var notices = await disconnections.GetNoticesAsync(ids, token);
        if (notices.Count == 0) throw new RuleException("Nobody you chose has an overdue bill any more. Refresh the list.");
        var rules = await disconnections.GetRulesAsync(token);
        return File(DisconnectionNoticePdf.Render(notices, rules.ReconnectionFee, LocalClock.Today(TimeProvider.System), await OptionsAsync(token)), "application/pdf", "disconnection-notices.pdf");
    }

    /// <summary>The approved orders for the field crew, by route.</summary>
    [HttpGet("crew-sheet"), RequirePermission("waterworks:Disconnection:View")]
    public async Task<IActionResult> CrewSheet(CancellationToken token)
    {
        var stops = await disconnections.GetCrewSheetAsync(token);
        if (stops.Count == 0) throw new RuleException("There are no approved orders to carry out.");
        return File(CrewSheetPdf.Render(stops, LocalClock.Today(TimeProvider.System), await OptionsAsync(token)), "application/pdf", "crew-sheet.pdf");
    }

    /// <summary>A blank application for a consumer to complete by hand.</summary>
    [HttpGet("application-form"), RequirePermission("waterworks:Disconnection:View")]
    public Task<IActionResult> BlankApplication(CancellationToken token) => ApplicationAsync(null, token);

    /// <summary>The application of an order the consumer asked for, to sign.</summary>
    [HttpGet("orders/{id:guid}/application-form"), RequirePermission("waterworks:Disconnection:View")]
    public async Task<IActionResult> Application(Guid id, CancellationToken token) => await ApplicationAsync(await disconnections.GetApplicationFormAsync(id, token), token);

    private async Task<IActionResult> ApplicationAsync(ApplicationForm? form, CancellationToken token)
    {
        var rules = await disconnections.GetRulesAsync(token);
        return File(DisconnectionApplicationPdf.Render(form, rules.ReconnectionFee, LocalClock.Today(TimeProvider.System), await OptionsAsync(token)), "application/pdf", "disconnection-application.pdf");
    }

    private async Task<BillDocumentOptions> OptionsAsync(CancellationToken token)
    {
        var name = User.FindFirst("tenantName")?.Value;
        var text = await settings.GetAsync(token);
        return new BillDocumentOptions(string.IsNullOrWhiteSpace(name) ? "Water Works" : name, text.Header, text.Footer);
    }

    [HttpGet("rules"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<DisconnectionRulesDto>> Rules(CancellationToken token) => Ok(await disconnections.GetRulesAsync(token));

    [HttpPut("rules"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<DisconnectionRulesDto>> SaveRules(DisconnectionRulesDto request, CancellationToken token) => Ok(await disconnections.SaveRulesAsync(request, token));

    /// <summary>Consumers past a bill's disconnection date with it still unpaid.</summary>
    [HttpGet("candidates"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<IReadOnlyList<CandidateDto>>> Candidates(CancellationToken token) => Ok(await disconnections.GetCandidatesAsync(token));

    /// <summary>The same list as a spreadsheet.</summary>
    [HttpGet("candidates/export"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<IActionResult> ExportCandidates(CancellationToken token)
    {
        var rows = (await disconnections.GetCandidatesAsync(token)).Select(c => (IReadOnlyList<object?>)[c.AccountNo, c.Name, c.Address, c.RouteName, c.OverdueBills, c.AmountDue, c.Balance, c.OldestDisconnectionDate, c.DaysPast, c.BrokenPromise]);
        var title = $"Consumers for disconnection as of {LocalClock.Today(TimeProvider.System):yyyy-MM-dd}";
        return File(ListWorkbook.Create("For disconnection", title, ["Account no.", "Consumer", "Address", "Route", "Overdue bills", "Overdue", "Total balance", "Disconnection date", "Days past", "Broken promise"], rows),
            WaterWorks.Core.Exports.ExportFile.ContentType, "for-disconnection.xlsx");
    }

    [HttpPost("orders"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> Create(CreateOrdersRequest request, CancellationToken token) => Ok(await disconnections.CreateOrdersAsync(request, token));

    /// <summary>One consumer, for any reason: unpaid bills, their own request, or a violation.</summary>
    [HttpPost("consumers/{consumerId:guid}/orders"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<OrderDto>> CreateForConsumer(Guid consumerId, ConsumerOrderRequest request, CancellationToken token) => Ok(await disconnections.CreateForConsumerAsync(consumerId, request, token));

    /// <summary>For a consumer cut before the location used Water Works.</summary>
    [HttpPost("consumers/{consumerId:guid}/request-reconnection"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<OrderDto>> RequestReconnectionForConsumer(Guid consumerId, CancellationToken token) => Ok(await disconnections.RequestReconnectionForConsumerAsync(consumerId, token));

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

    /// <summary>What cutting the service would charge for the water used since the last bill.</summary>
    [HttpGet("orders/{id:guid}/final-charge"), RequirePermission("waterworks:Disconnection:Execute")]
    public async Task<ActionResult<FinalChargePreview>> PreviewFinalCharge(Guid id, [FromQuery] DateOnly? on, [FromQuery] decimal? reading, CancellationToken token) => Ok(await disconnections.PreviewFinalChargeAsync(id, on, reading, token));

    /// <summary>A visit that did not end in a cut.</summary>
    [HttpPost("orders/{id:guid}/visits"), RequirePermission("waterworks:Disconnection:Execute")]
    public async Task<ActionResult<OrderDto>> RecordVisit(Guid id, VisitRequest request, CancellationToken token) => Ok(await disconnections.RecordVisitAsync(id, request, token));

    [HttpPost("orders/{id:guid}/undo-reconnection"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<OrderDto>> UndoReconnection(Guid id, CancellationToken token) => Ok(await disconnections.UndoReconnectionRequestAsync(id, token));

    [HttpPost("orders/{id:guid}/disconnect"), RequirePermission("waterworks:Disconnection:Execute")]
    public async Task<ActionResult<OrderDto>> Disconnect(Guid id, DisconnectRequest request, CancellationToken token) => Ok(await disconnections.DisconnectAsync(id, request, token));

    [HttpPost("orders/{id:guid}/request-reconnection"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<OrderDto>> RequestReconnection(Guid id, CancellationToken token) => Ok(await disconnections.RequestReconnectionAsync(id, token));

    [HttpPost("orders/{id:guid}/reconnect"), RequirePermission("waterworks:Disconnection:Execute")]
    public async Task<ActionResult<OrderDto>> Reconnect(Guid id, ReconnectRequest request, CancellationToken token) => Ok(await disconnections.ReconnectAsync(id, request, token));
}
