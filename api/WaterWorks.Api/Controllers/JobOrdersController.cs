using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Maintenance;
using WaterWorks.Core.Setup;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// Repairs and scheduled care. Each part of the work has its own permission: Create plans it, Approve decides on its cost,
/// Assign gives it out, Execute is the crew's, Verify checks it, Charge bills the consumer who caused it.
/// </summary>
[Route("api/v1/job-orders")]
[ApiController]
public class JobOrdersController(IJobOrderService jobs, IBillSettingsService settings, TimeProvider clock) : ControllerBase
{
    private const string View = "waterworks:Job Order:View", Create = "waterworks:Job Order:Create", Assign = "waterworks:Job Order:Assign", Execute = "waterworks:Job Order:Execute",
        Approve = "waterworks:Job Order:Approve", Verify = "waterworks:Job Order:Verify", Charge = "waterworks:Job Order:Charge";

    [HttpGet, RequirePermission(View)]
    public async Task<ActionResult<PagedResult<JobOrderDto>>> Search([FromQuery] JobOrderQuery query, CancellationToken token) => Ok(await jobs.SearchAsync(query, token));

    [HttpGet("counts"), RequirePermission(View)]
    public async Task<ActionResult<MaintenanceCounts>> Counts(CancellationToken token) => Ok(await jobs.CountAsync(token));

    /// <summary>The unfinished jobs of one day, for the crew to take along.</summary>
    [HttpGet("day-sheet"), RequirePermission(View)]
    public async Task<IActionResult> DaySheet([FromQuery] DateOnly? on, [FromQuery] Guid? crewId, CancellationToken token)
    {
        var day = on ?? LocalClock.Today(clock);
        var found = await jobs.SearchAsync(new JobOrderQuery(Status: "Open", CrewId: crewId, ScheduledOn: day, PageSize: 200), token);
        var rows = found.Items.Where(j => j.Status != Domain.Entities.JobOrderStatus.Done && j.Status != Domain.Entities.JobOrderStatus.ForApproval).ToList();
        if (rows.Count == 0) throw new RuleException("No jobs are set for that day.");
        return File(JobDaySheetPdf.Render(rows, day, await OptionsAsync(token)), "application/pdf", $"jobs-{day:yyyy-MM-dd}.pdf");
    }

    [HttpGet("{id:guid}"), RequirePermission(View)]
    public async Task<ActionResult<JobOrderDetail>> Get(Guid id, CancellationToken token) => Ok(await jobs.GetAsync(id, token));

    /// <summary>The form the crew takes along; once the work is done, the report of it.</summary>
    [HttpGet("{id:guid}/print"), RequirePermission(View)]
    public async Task<IActionResult> Print(Guid id, CancellationToken token)
    {
        var job = await jobs.GetAsync(id, token);
        return File(JobOrderPdf.Render(job, LocalClock.Today(clock), await OptionsAsync(token)), "application/pdf", $"{job.Job.JobNumber}.pdf");
    }

    private async Task<BillDocumentOptions> OptionsAsync(CancellationToken token)
    {
        var name = User.FindFirst("tenantName")?.Value;
        var text = await settings.GetAsync(token);
        return new BillDocumentOptions(string.IsNullOrWhiteSpace(name) ? "Water Works" : name, text.Header, text.Footer);
    }

    [HttpPost, RequirePermission(Create)]
    public async Task<ActionResult<JobOrderDetail>> Make(JobOrderRequest request, CancellationToken token) => Ok(await jobs.CreateAsync(request, token));

    [HttpPut("{id:guid}"), RequirePermission(Create)]
    public async Task<ActionResult<JobOrderDetail>> Update(Guid id, JobOrderRequest request, CancellationToken token) => Ok(await jobs.UpdateAsync(id, request, token));

    /// <summary>The plan is the office's, what was used is the crew's: the service checks which one it is.</summary>
    [HttpPut("{id:guid}/lines"), RequirePermission(Create, Execute)]
    public async Task<ActionResult<JobOrderDetail>> SaveLines(Guid id, JobLinesRequest request, CancellationToken token) => Ok(await jobs.SaveLinesAsync(id, request, token));

    [HttpPost("{id:guid}/approve"), RequirePermission(Approve)]
    public async Task<ActionResult<JobOrderDetail>> ApproveJob(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ApprovalNote? body, CancellationToken token) => Ok(await jobs.ApproveAsync(id, token, body?.Note));

    [HttpPost("{id:guid}/reject"), RequirePermission(Approve)]
    public async Task<ActionResult<JobOrderDetail>> Reject(Guid id, DecisionRequest request, CancellationToken token) => Ok(await jobs.RejectAsync(id, request, token));

    [HttpPost("{id:guid}/cancel"), RequirePermission(Create)]
    public async Task<ActionResult<JobOrderDetail>> Cancel(Guid id, DecisionRequest request, CancellationToken token) => Ok(await jobs.CancelAsync(id, request, token));

    [HttpPost("{id:guid}/assign"), RequirePermission(Assign)]
    public async Task<ActionResult<JobOrderDetail>> AssignJob(Guid id, AssignRequest request, CancellationToken token) => Ok(await jobs.AssignAsync(id, request, token));

    [HttpPost("{id:guid}/start"), RequirePermission(Execute)]
    public async Task<ActionResult<JobOrderDetail>> Start(Guid id, StepRequest request, CancellationToken token) => Ok(await jobs.StartAsync(id, request, token));

    [HttpPost("{id:guid}/hold"), RequirePermission(Execute)]
    public async Task<ActionResult<JobOrderDetail>> Hold(Guid id, HoldRequest request, CancellationToken token) => Ok(await jobs.HoldAsync(id, request, token));

    [HttpPost("{id:guid}/resume"), RequirePermission(Execute)]
    public async Task<ActionResult<JobOrderDetail>> Resume(Guid id, StepRequest request, CancellationToken token) => Ok(await jobs.ResumeAsync(id, request, token));

    [HttpPost("{id:guid}/notes"), RequirePermission(Create, Assign, Execute, Verify)]
    public async Task<ActionResult<JobOrderDetail>> Note(Guid id, StepRequest request, CancellationToken token) => Ok(await jobs.NoteAsync(id, request, token));

    [HttpPut("{id:guid}/tasks/{taskId:guid}"), RequirePermission(Execute)]
    public async Task<ActionResult<JobOrderDetail>> SetTask(Guid id, Guid taskId, [FromQuery] bool done, CancellationToken token) => Ok(await jobs.SetTaskAsync(id, taskId, done, token));

    [HttpPost("{id:guid}/finish"), RequirePermission(Execute)]
    public async Task<ActionResult<JobOrderDetail>> Finish(Guid id, FinishRequest request, CancellationToken token) => Ok(await jobs.FinishAsync(id, request, token));

    [HttpPost("{id:guid}/verify"), RequirePermission(Verify)]
    public async Task<ActionResult<JobOrderDetail>> VerifyJob(Guid id, VerifyRequest request, CancellationToken token) => Ok(await jobs.VerifyAsync(id, request, token));

    [HttpPost("{id:guid}/charge"), RequirePermission(Charge)]
    public async Task<ActionResult<JobOrderDetail>> ChargeConsumer(Guid id, ChargeRequest request, CancellationToken token) => Ok(await jobs.ChargeAsync(id, request, token));

    [HttpPost("{id:guid}/charge/cancel"), RequirePermission(Charge)]
    public async Task<ActionResult<JobOrderDetail>> CancelCharge(Guid id, DecisionRequest request, CancellationToken token) => Ok(await jobs.CancelChargeAsync(id, request, token));
}
