using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Exports;
using WaterWorks.Core.Import;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// Bulk loads: download the file, check it, load it. Checking changes nothing. Send the same <c>key</c> again
/// to retry a load safely: nothing is loaded twice.
/// </summary>
[Route("api/v1/import")]
[ApiController]
public class ImportController(IConsumerImportService consumers, IMasterImportService masters, IBillerPaymentService billers) : ControllerBase
{
    private const string ReceivePayments = "waterworks:Cashiering:Receive";
    private const string RunImport = "waterworks:Data Import:Run";
    private const string ConsumerKinds = "{kind:regex(^(consumers|consumer-meters|consumer-balances)$)}";

    /// <summary>
    /// Loading a list takes the permission that adding to it by hand does. Discounts already given come in approved,
    /// past any approval workflow, so they take the permission to approve and the one to run imports. Deposits are money
    /// to give back one day; like opening balances, only an import brings them in.
    /// </summary>
    private static readonly Dictionary<string, string[]> MasterPermissions = new()
    {
        [ImportKinds.Structure] = ["waterworks:Structure:Create"],
        [ImportKinds.Classifications] = ["waterworks:Master Data:Create"],
        [ImportKinds.MeterBrands] = ["waterworks:Master Data:Create"],
        [ImportKinds.Meters] = ["waterworks:Meter:Create"],
        [ImportKinds.Surcharges] = ["waterworks:Rates:Create"],
        [ImportKinds.Penalties] = ["waterworks:Location Settings:Edit"],
        [ImportKinds.Discounts] = ["waterworks:Discount:Manage"],
        [ImportKinds.ConsumerDiscounts] = ["waterworks:Discount:Approve", RunImport],
        [ImportKinds.ConsumerInstallments] = ["waterworks:Consumer:Edit"],
        [ImportKinds.ConsumerDeposits] = [RunImport],
        [ImportKinds.Rates] = ["waterworks:Rates:Create"],
    };

    // ── Consumers: their details, their meters with last readings, their unpaid balances ────────────

    [HttpGet(ConsumerKinds + "/template"), RequirePermission(RunImport)]
    public async Task<IActionResult> ConsumerTemplate(string kind, CancellationToken token) => Template(kind, await consumers.TemplateAsync(ModeOf(kind), token));

    [HttpPost(ConsumerKinds + "/preview"), RequirePermission(RunImport)]
    public async Task<ActionResult<ImportPreview>> PreviewConsumers(string kind, ConsumerImportRequest request, CancellationToken token) =>
        Ok(await consumers.PreviewAsync(request with { Mode = ModeOf(kind) }, token));

    [HttpPost(ConsumerKinds + "/commit"), RequirePermission(RunImport)]
    public async Task<ActionResult<ImportResult>> CommitConsumers(string kind, ConsumerImportRequest request, CancellationToken token) =>
        Ok(await consumers.CommitAsync(request with { Mode = ModeOf(kind) }, token));

    // ── The lists a location sets up, and what its consumers already have ────────────────────────────────────────────────────────────────

    [HttpGet("masters/{kind}/template")]
    public async Task<IActionResult> MasterTemplate(string kind, CancellationToken token) =>
        MayLoad(kind) ? Template(kind, await masters.TemplateAsync(kind, token)) : Forbid();

    [HttpPost("masters/{kind}/preview")]
    public async Task<ActionResult<MasterImportPreview>> PreviewMaster(string kind, MasterImportRequest request, CancellationToken token) =>
        MayLoad(kind) ? Ok(await masters.PreviewAsync(kind, request, token)) : Forbid();

    [HttpPost("masters/{kind}/commit")]
    public async Task<ActionResult<MasterImportResult>> CommitMaster(string kind, MasterImportRequest request, CancellationToken token) =>
        MayLoad(kind) ? Ok(await masters.CommitAsync(kind, request, token)) : Forbid();

    // ── Payments made through payment apps ──────────────────────────────────────────────────────────

    [HttpGet(ImportKinds.BillerPayments + "/template"), RequirePermission(ReceivePayments)]
    public async Task<IActionResult> BillerTemplate(CancellationToken token) => Template(ImportKinds.BillerPayments, await billers.TemplateAsync(token));

    [HttpPost(ImportKinds.BillerPayments + "/preview"), RequirePermission(ReceivePayments)]
    public async Task<ActionResult<BillerPaymentPreview>> PreviewBiller(MasterImportRequest request, CancellationToken token) => Ok(await billers.PreviewAsync(request, token));

    [HttpPost(ImportKinds.BillerPayments + "/commit"), RequirePermission(ReceivePayments)]
    public async Task<ActionResult<BillerPaymentResult>> CommitBiller(MasterImportRequest request, CancellationToken token) => Ok(await billers.CommitAsync(request, token));

    private bool MayLoad(string kind) => MasterPermissions.TryGetValue(kind, out var permissions) && permissions.All(p => User.HasAnyPermission(p));

    private static ConsumerImportMode ModeOf(string kind) => kind switch
    {
        ImportKinds.ConsumerMeters => ConsumerImportMode.Meters,
        ImportKinds.ConsumerBalances => ConsumerImportMode.Balances,
        _ => ConsumerImportMode.Details,
    };

    private FileContentResult Template(string kind, byte[] content) => File(content, ExportFile.ContentType, $"water-works-{kind}-template.xlsx");
}
