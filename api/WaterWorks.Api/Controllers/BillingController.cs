using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Setup;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// The bill run: generate drafts and the proof list, post to the ledger, release, print. A run is one
/// billing period for one scope. Posting and releasing are separate permissions, so the person who
/// prepares the bills need not be the one who makes them final.
/// </summary>
[Route("api/v1/billing")]
[ApiController]
public class BillingController(IBillRunService runs, IBillSettingsService settings, TimeProvider clock) : ControllerBase
{
    private const string PdfType = "application/pdf";
    private const string ExcelType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Each zone's progress through a month: schedule, readings, review, bills.</summary>
    [HttpGet("board"), RequirePermission("waterworks:Bill Run:View")]
    public async Task<ActionResult<IReadOnlyList<BoardZoneRow>>> Board([FromQuery] Guid periodId, CancellationToken token) =>
        Ok(await runs.GetBoardAsync(periodId, token));

    /// <summary>Bills issued per month, which is what the per-bill charge counts.</summary>
    [HttpGet("usage"), RequirePermission("waterworks:Bill Run:View")]
    public async Task<ActionResult<IReadOnlyList<UsageRow>>> Usage(CancellationToken token) => Ok(await runs.GetUsageAsync(token));

    [HttpGet("runs"), RequirePermission("waterworks:Bill Run:View")]
    public async Task<ActionResult<IReadOnlyList<RunSummary>>> Runs([FromQuery] Guid? periodId, CancellationToken token) =>
        Ok(await runs.ListRunsAsync(periodId, token));

    [HttpPost("runs"), RequirePermission("waterworks:Bill Run:Run")]
    public async Task<ActionResult<RunSummary>> Generate(GenerateRequest request, CancellationToken token) =>
        Ok(await runs.GenerateAsync(request, token));

    [HttpGet("runs/{id:guid}"), RequirePermission("waterworks:Bill Run:View")]
    public async Task<ActionResult<RunSummary>> Run(Guid id, CancellationToken token) => Ok(await runs.GetRunAsync(id, token));

    [HttpGet("runs/{id:guid}/bills"), RequirePermission("waterworks:Bill:View")]
    public async Task<ActionResult<PagedResult<BillListItem>>> Bills(Guid id, [FromQuery] BillQuery query, CancellationToken token) =>
        Ok(await runs.GetBillsAsync(id, query, token));

    [HttpGet("runs/{id:guid}/exceptions"), RequirePermission("waterworks:Bill Run:View")]
    public async Task<ActionResult<IReadOnlyList<ExceptionDto>>> Exceptions(Guid id, CancellationToken token) =>
        Ok(await runs.GetExceptionsAsync(id, token));

    [HttpPost("runs/{id:guid}/post"), RequirePermission("waterworks:Bill Run:Post")]
    public async Task<ActionResult<PostResult>> Post(Guid id, CancellationToken token) => Ok(await runs.PostAsync(id, token));

    [HttpPost("runs/{id:guid}/release"), RequirePermission("waterworks:Bill Run:Release")]
    public async Task<ActionResult<ReleaseResult>> Release(Guid id, CancellationToken token) => Ok(await runs.ReleaseAsync(id, token));

    /// <summary>Takes a run back, posted bills included, so the period can be billed again. Whoever may post may undo it.</summary>
    [HttpPost("runs/{id:guid}/remove"), RequirePermission("waterworks:Bill Run:Post")]
    public async Task<ActionResult<RemoveRunResult>> Remove(Guid id, RemoveRunRequest request, CancellationToken token) => Ok(await runs.RemoveAsync(id, request, token));

    [HttpGet("bills/{id:guid}"), RequirePermission("waterworks:Bill:View")]
    public async Task<ActionResult<BillDetail>> Bill(Guid id, CancellationToken token) => Ok(await runs.GetBillAsync(id, token));

    /// <summary>Takes one bill back and leaves the rest of its run alone. Whoever may post may undo it.</summary>
    [HttpPost("bills/{id:guid}/remove"), RequirePermission("waterworks:Bill Run:Post")]
    public async Task<ActionResult<RunSummary>> RemoveBill(Guid id, RemoveRunRequest request, CancellationToken token) => Ok(await runs.RemoveBillAsync(id, request, token));

    /// <summary>One bill as a PDF.</summary>
    [HttpGet("bills/{id:guid}/pdf"), RequirePermission("waterworks:Bill:Print")]
    public async Task<IActionResult> BillPdfFile(Guid id, CancellationToken token)
    {
        var bill = await runs.GetBillAsync(id, token);
        return File(BillPdf.Render([bill], await OptionsAsync(token)), PdfType, $"bill-{bill.BillNumber ?? bill.AccountNo}.pdf");
    }

    /// <summary>All the bills of a run in delivery order, one page each (drafts carry a DRAFT mark).</summary>
    [HttpGet("runs/{id:guid}/bills/pdf"), RequirePermission("waterworks:Bill:Print")]
    public async Task<IActionResult> RunPdf(Guid id, CancellationToken token)
    {
        var bills = await runs.GetRunBillDetailsAsync(id, token);
        if (bills.Count == 0) throw new RuleException("This run has no bills to print.");
        return File(BillPdf.Render(bills, await OptionsAsync(token)), PdfType, $"bills-{bills[0].PeriodName.Replace(' ', '-').ToLowerInvariant()}.pdf");
    }

    /// <summary>The proof list as a spreadsheet: the bills with their warnings, and the exceptions.</summary>
    [HttpGet("runs/{id:guid}/proof/xlsx"), RequirePermission("waterworks:Bill Run:Export")]
    public async Task<IActionResult> ProofList(Guid id, CancellationToken token)
    {
        var run = await runs.GetRunAsync(id, token);
        var bills = await runs.GetBillsAsync(id, new BillQuery(PageSize: 100), token);
        var items = bills.Items.ToList();
        for (var page = 2; items.Count < bills.Total; page++)
            items.AddRange((await runs.GetBillsAsync(id, new BillQuery(Page: page, PageSize: 100), token)).Items);
        var exceptions = await runs.GetExceptionsAsync(id, token);
        return File(ProofListWorkbook.Create(run, items, exceptions), ExcelType, $"proof-list-{run.PeriodName.Replace(' ', '-').ToLowerInvariant()}.xlsx");
    }

    [HttpGet("bill-settings"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<BillSettings>> GetBillSettings(CancellationToken token) => Ok(await settings.GetAsync(token));

    [HttpPut("bill-settings"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<BillSettings>> SaveBillSettings(BillSettings request, CancellationToken token) => Ok(await settings.SaveAsync(request, token));

    /// <summary>A sample statement (a picture) with these lines on it, before they are saved.</summary>
    [HttpPost("bill-settings/preview"), RequirePermission("waterworks:Location Settings:View")]
    public IActionResult PreviewBillSettings(BillSettings request) => File(BillPdf.RenderPreview(Options(BillSettingsService.Clean(request)), LocalClock.Today(clock)), "image/png");

    [HttpGet("catch-up-rules"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<CatchUpRulesDto>> GetCatchUpRules(CancellationToken token) => Ok(await settings.GetCatchUpAsync(token));

    [HttpPut("catch-up-rules"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<CatchUpRulesDto>> SaveCatchUpRules(CatchUpRulesDto request, CancellationToken token) => Ok(await settings.SaveCatchUpAsync(request, token));

    // The location's name is the company's, carried in the token; its header and footer lines are Water Works settings.
    private async Task<BillDocumentOptions> OptionsAsync(CancellationToken token) => Options(await settings.GetAsync(token));

    private BillDocumentOptions Options(BillSettings text)
    {
        var name = User.FindFirst("tenantName")?.Value;
        return new BillDocumentOptions(string.IsNullOrWhiteSpace(name) ? "Water Works" : name, text.Header, text.Footer, Notice: text.Notice);
    }
}
