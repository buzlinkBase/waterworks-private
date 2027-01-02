using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Maintenance;
using WaterWorks.Core.Setup;

namespace WaterWorks.Api.Controllers;

/// <summary>What repairs work with: the rules and lists, the assets, the schedules and the water interruptions.</summary>
[Route("api/v1/maintenance")]
[ApiController]
public class MaintenanceController(IMaintenanceListService lists, IAssetService assets, IMaintenancePlanService plans, IInterruptionService interruptions, IInterruptionEmailService interruptionEmails, IBillSettingsService settings, TimeProvider clock) : ControllerBase
{
    private const string View = "waterworks:Maintenance:View", Manage = "waterworks:Maintenance:Manage", Requests = "waterworks:Service Request:View", Jobs = "waterworks:Job Order:View", Assign = "waterworks:Job Order:Assign";
    private string? LocationName => User.FindFirst("tenantName")?.Value;

    // Whoever reports or repairs something has to choose from these.
    [HttpGet("rules"), RequirePermission(View, Requests, Jobs, "waterworks:Location Settings:View")]
    public async Task<ActionResult<MaintenanceRulesDto>> Rules(CancellationToken token) => Ok(await lists.GetRulesAsync(token));

    [HttpPut("rules"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<MaintenanceRulesDto>> SaveRules(MaintenanceRulesDto request, CancellationToken token) => Ok(await lists.SaveRulesAsync(request, token));

    [HttpGet("problem-types"), RequirePermission(View, Requests, Jobs)]
    public async Task<ActionResult<IReadOnlyList<ProblemTypeDto>>> ProblemTypes(CancellationToken token) => Ok(await lists.GetProblemTypesAsync(token));

    [HttpPost("problem-types"), RequirePermission(Manage)]
    public async Task<ActionResult<ProblemTypeDto>> AddProblemType(ProblemTypeRequest request, CancellationToken token) => Ok(await lists.SaveProblemTypeAsync(null, request, token));

    [HttpPut("problem-types/{id:guid}"), RequirePermission(Manage)]
    public async Task<ActionResult<ProblemTypeDto>> SaveProblemType(Guid id, ProblemTypeRequest request, CancellationToken token) => Ok(await lists.SaveProblemTypeAsync(id, request, token));

    [HttpGet("materials"), RequirePermission(View, Jobs)]
    public async Task<ActionResult<IReadOnlyList<MaterialDto>>> Materials(CancellationToken token) => Ok(await lists.GetMaterialsAsync(token));

    [HttpPost("materials"), RequirePermission(Manage)]
    public async Task<ActionResult<MaterialDto>> AddMaterial(MaterialRequest request, CancellationToken token) => Ok(await lists.SaveMaterialAsync(null, request, token));

    [HttpPut("materials/{id:guid}"), RequirePermission(Manage)]
    public async Task<ActionResult<MaterialDto>> SaveMaterial(Guid id, MaterialRequest request, CancellationToken token) => Ok(await lists.SaveMaterialAsync(id, request, token));

    [HttpGet("units"), RequirePermission(View, Jobs)]
    public async Task<ActionResult<IReadOnlyList<MaterialGroupDto>>> Units(CancellationToken token) => Ok(await lists.GetUnitsAsync(token));

    [HttpPost("units"), RequirePermission(Manage)]
    public async Task<ActionResult<MaterialGroupDto>> AddUnit(MaterialGroupRequest request, CancellationToken token) => Ok(await lists.AddUnitAsync(request, token));

    [HttpGet("material-categories"), RequirePermission(View, Jobs)]
    public async Task<ActionResult<IReadOnlyList<MaterialGroupDto>>> Categories(CancellationToken token) => Ok(await lists.GetCategoriesAsync(token));

    [HttpPost("material-categories"), RequirePermission(Manage)]
    public async Task<ActionResult<MaterialGroupDto>> AddCategory(MaterialGroupRequest request, CancellationToken token) => Ok(await lists.AddCategoryAsync(request, token));

    [HttpGet("crews"), RequirePermission(View, Jobs)]
    public async Task<ActionResult<IReadOnlyList<CrewDto>>> Crews(CancellationToken token) => Ok(await lists.GetCrewsAsync(token));

    [HttpPost("crews"), RequirePermission(Manage)]
    public async Task<ActionResult<CrewDto>> AddCrew(CrewRequest request, CancellationToken token) => Ok(await lists.SaveCrewAsync(null, request, token));

    [HttpPut("crews/{id:guid}"), RequirePermission(Manage)]
    public async Task<ActionResult<CrewDto>> SaveCrew(Guid id, CrewRequest request, CancellationToken token) => Ok(await lists.SaveCrewAsync(id, request, token));

    /// <summary>The company's employees in Admin, and the members who do field work, to put in a crew or give a job to.</summary>
    [HttpGet("crew-candidates"), RequirePermission(Manage, Assign)]
    public async Task<ActionResult<CrewCandidates>> Candidates([FromQuery] string? search, CancellationToken token) => Ok(await lists.SearchCandidatesAsync(search, token));

    // ── Assets ─────────────────────────────────────────────────────────────────────────────────────

    [HttpGet("assets"), RequirePermission(View, Requests, Jobs)]
    public async Task<ActionResult<IReadOnlyList<AssetDto>>> Assets([FromQuery] AssetQuery query, CancellationToken token) => Ok(await assets.SearchAsync(query, token));

    [HttpGet("assets/{id:guid}"), RequirePermission(View, Requests, Jobs)]
    public async Task<ActionResult<AssetDto>> Asset(Guid id, CancellationToken token) => Ok(await assets.GetAsync(id, token));

    [HttpPost("assets"), RequirePermission(Manage)]
    public async Task<ActionResult<AssetDto>> AddAsset(AssetRequest request, CancellationToken token) => Ok(await assets.SaveAsync(null, request, token));

    [HttpPut("assets/{id:guid}"), RequirePermission(Manage)]
    public async Task<ActionResult<AssetDto>> SaveAsset(Guid id, AssetRequest request, CancellationToken token) => Ok(await assets.SaveAsync(id, request, token));

    // ── Schedules ──────────────────────────────────────────────────────────────────────────────────

    [HttpGet("plans"), RequirePermission(View)]
    public async Task<ActionResult<IReadOnlyList<MaintenancePlanDto>>> Plans(CancellationToken token) => Ok(await plans.ListAsync(token));

    [HttpPost("plans"), RequirePermission(Manage)]
    public async Task<ActionResult<MaintenancePlanDto>> AddPlan(MaintenancePlanRequest request, CancellationToken token) => Ok(await plans.SaveAsync(null, request, token));

    [HttpPut("plans/{id:guid}"), RequirePermission(Manage)]
    public async Task<ActionResult<MaintenancePlanDto>> SavePlan(Guid id, MaintenancePlanRequest request, CancellationToken token) => Ok(await plans.SaveAsync(id, request, token));

    /// <summary>Makes the jobs that are due now, without waiting for the hourly round. Answers how many.</summary>
    [HttpPost("plans/run"), RequirePermission(Manage)]
    public async Task<ActionResult<int>> RunPlans(CancellationToken token) => Ok(await plans.RunDueAsync(token));

    // ── Water interruptions ────────────────────────────────────────────────────────────────────────

    [HttpGet("interruptions"), RequirePermission(View, Requests)]
    public async Task<ActionResult<PagedResult<InterruptionDto>>> Interruptions([FromQuery] InterruptionQuery query, CancellationToken token) => Ok(await interruptions.SearchAsync(query, token));

    /// <summary>How many consumers of the zones an email would reach.</summary>
    [HttpGet("interruptions/email-reach"), RequirePermission(Manage)]
    public async Task<ActionResult<InterruptionReach>> Reach([FromQuery] Guid[] zoneIds, CancellationToken token) => Ok(await interruptionEmails.ReachAsync(zoneIds, token));

    [HttpPost("interruptions"), RequirePermission(Manage)]
    public async Task<ActionResult<InterruptionDto>> AddInterruption(InterruptionRequest request, CancellationToken token) => Ok(await interruptions.SaveAsync(null, request, token, LocationName));

    [HttpPut("interruptions/{id:guid}"), RequirePermission(Manage)]
    public async Task<ActionResult<InterruptionDto>> SaveInterruption(Guid id, InterruptionRequest request, CancellationToken token) => Ok(await interruptions.SaveAsync(id, request, token, LocationName));

    [HttpPost("interruptions/{id:guid}/restore"), RequirePermission(Manage)]
    public async Task<ActionResult<InterruptionDto>> Restore(Guid id, StepRequest request, CancellationToken token) => Ok(await interruptions.RestoreAsync(id, request, token));

    [HttpPost("interruptions/{id:guid}/cancel"), RequirePermission(Manage)]
    public async Task<ActionResult<InterruptionDto>> CancelInterruption(Guid id, DecisionRequest request, CancellationToken token) => Ok(await interruptions.CancelAsync(id, request, token));

    /// <summary>The notice to post and hand out.</summary>
    [HttpGet("interruptions/{id:guid}/print"), RequirePermission(View, Requests)]
    public async Task<IActionResult> PrintInterruption(Guid id, CancellationToken token)
    {
        var row = await interruptions.GetAsync(id, token);
        var name = LocationName;
        var text = await settings.GetAsync(token);
        return File(InterruptionPdf.Render(row, LocalClock.Today(clock), new BillDocumentOptions(string.IsNullOrWhiteSpace(name) ? "Water Works" : name, text.Header, text.Footer)), "application/pdf", $"{row.InterruptionNumber}.pdf");
    }
}
