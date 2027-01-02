using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Setup;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// The cashier's counter: a cash session, payments with official receipts, reversals and the day's collections.
/// A cashier works on their own session and payments; <c>Cashiering:Export</c> (a manager) sees everyone's.
/// </summary>
[Route("api/v1/cashiering")]
[ApiController]
public class CashieringController(ICashieringService cashiering, IBillSettingsService settings) : ControllerBase
{
    private const string SeeAll = "waterworks:Cashiering:Export";

    [HttpGet("channels"), RequirePermission("waterworks:Cashiering:View")]
    public async Task<ActionResult<IReadOnlyList<ChannelDto>>> Channels(CancellationToken token) => Ok(await cashiering.GetChannelsAsync(token));

    /// <summary>The caller's open session, or nothing when they have not opened one.</summary>
    [HttpGet("session"), RequirePermission("waterworks:Cashiering:View")]
    public async Task<ActionResult<SessionDto?>> MySession(CancellationToken token) => Ok(await cashiering.GetMySessionAsync(token));

    [HttpPost("session/open"), RequirePermission("waterworks:Cashiering:Receive")]
    public async Task<ActionResult<SessionDto>> Open(OpenSessionRequest request, CancellationToken token) => Ok(await cashiering.OpenSessionAsync(request, token));

    [HttpPost("session/close"), RequirePermission("waterworks:Cashiering:Close")]
    public async Task<ActionResult<SessionDto>> Close(CloseSessionRequest request, CancellationToken token) => Ok(await cashiering.CloseSessionAsync(request, token));

    [HttpGet("sessions"), RequirePermission("waterworks:Cashiering:View")]
    public async Task<ActionResult<IReadOnlyList<SessionDto>>> Sessions([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken token) =>
        Ok(await cashiering.ListSessionsAsync(User.HasAnyPermission(SeeAll), from, to, token));

    [HttpGet("lookup"), RequirePermission("waterworks:Cashiering:Receive")]
    public async Task<ActionResult<IReadOnlyList<ConsumerHit>>> Lookup([FromQuery] string? search, CancellationToken token) =>
        Ok(await cashiering.LookupAsync(search, token));

    /// <summary>"Show all" at the counter: every consumer, a page at a time.</summary>
    [HttpGet("consumers"), RequirePermission("waterworks:Cashiering:Receive")]
    public async Task<ActionResult<PagedResult<ConsumerHit>>> Consumers([FromQuery] string? search, CancellationToken token, [FromQuery] int page = 1) =>
        Ok(await cashiering.BrowseAsync(search, page, token));

    [HttpGet("consumers/{id:guid}/due"), RequirePermission("waterworks:Cashiering:Receive")]
    public async Task<ActionResult<DueDto>> Due(Guid id, CancellationToken token) => Ok(await cashiering.GetDueAsync(id, token));

    [HttpPost("payments"), RequirePermission("waterworks:Cashiering:Receive")]
    public async Task<ActionResult<PaymentDto>> Receive(ReceivePaymentRequest request, CancellationToken token) => Ok(await cashiering.ReceiveAsync(request, token, User.HasAnyPermission("waterworks:Cashiering:Backdate")));

    [HttpGet("payments"), RequirePermission("waterworks:Cashiering:View")]
    public async Task<ActionResult<PagedResult<PaymentDto>>> Payments([FromQuery] PaymentQuery query, CancellationToken token) =>
        Ok(await cashiering.SearchPaymentsAsync(query, User.HasAnyPermission(SeeAll), token));

    [HttpGet("payments/{id:guid}"), RequirePermission("waterworks:Cashiering:View")]
    public async Task<ActionResult<PaymentDto>> Payment(Guid id, CancellationToken token) => Ok(await cashiering.GetPaymentAsync(id, token));

    [HttpPost("payments/{id:guid}/reverse"), RequirePermission("waterworks:Cashiering:Reverse")]
    public async Task<ActionResult<PaymentDto>> Reverse(Guid id, ReversePaymentRequest request, CancellationToken token) =>
        Ok(await cashiering.ReverseAsync(id, request, token));

    /// <summary>Takes back a reversal made by mistake. Who may reverse may also undo it.</summary>
    [HttpPost("payments/{id:guid}/undo-reversal"), RequirePermission("waterworks:Cashiering:Reverse")]
    public async Task<ActionResult<PaymentDto>> UndoReversal(Guid id, UndoReversalRequest request, CancellationToken token) =>
        Ok(await cashiering.UndoReversalAsync(id, request, token));

    /// <summary>The official receipt as a PDF (a reversed payment's copy is marked cancelled).</summary>
    [HttpGet("payments/{id:guid}/receipt"), RequirePermission("waterworks:Cashiering:View")]
    public async Task<IActionResult> Receipt(Guid id, CancellationToken token)
    {
        var payment = await cashiering.GetPaymentAsync(id, token);
        var name = User.FindFirst("tenantName")?.Value;
        var text = await settings.GetAsync(token);
        var options = new BillDocumentOptions(string.IsNullOrWhiteSpace(name) ? "Water Works" : name, text.Header, text.Footer);
        return File(ReceiptPdf.Render(payment, options), "application/pdf", $"{(payment.IsBiller ? "" : "or-")}{payment.ReceiptNumber}.pdf");
    }

    [HttpGet("collections"), RequirePermission("waterworks:Cashiering:Export")]
    public async Task<ActionResult<CollectionReport>> Collections([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken token) =>
        Ok(await cashiering.GetCollectionsAsync(from, to, token));
}
