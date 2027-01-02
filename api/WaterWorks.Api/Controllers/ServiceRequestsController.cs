using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Maintenance;

namespace WaterWorks.Api.Controllers;

/// <summary>Problems people report. Anyone at a counter or on a route may record one; Resolve decides what is done about it.</summary>
[Route("api/v1/service-requests")]
[ApiController]
public class ServiceRequestsController(IServiceRequestService requests) : ControllerBase
{
    private const string View = "waterworks:Service Request:View", Create = "waterworks:Service Request:Create", Resolve = "waterworks:Service Request:Resolve";

    [HttpGet, RequirePermission(View)]
    public async Task<ActionResult<PagedResult<ServiceRequestDto>>> Search([FromQuery] ServiceRequestQuery query, CancellationToken token) => Ok(await requests.SearchAsync(query, token));

    /// <summary>Unfinished reports and jobs that may be about the same problem.</summary>
    [HttpGet("similar"), RequirePermission(View)]
    public async Task<ActionResult<IReadOnlyList<SimilarProblem>>> Similar([FromQuery] SimilarQuery query, CancellationToken token) => Ok(await requests.SimilarAsync(query, token));

    [HttpGet("{id:guid}"), RequirePermission(View)]
    public async Task<ActionResult<ServiceRequestDto>> Get(Guid id, CancellationToken token) => Ok(await requests.GetAsync(id, token));

    [HttpPost, RequirePermission(Create)]
    public async Task<ActionResult<ServiceRequestDto>> Report(ReportProblemRequest request, CancellationToken token) => Ok(await requests.ReportAsync(request, token));

    [HttpPut("{id:guid}"), RequirePermission(Create)]
    public async Task<ActionResult<ServiceRequestDto>> Update(Guid id, ReportProblemRequest request, CancellationToken token) => Ok(await requests.UpdateAsync(id, request, token));

    [HttpPost("{id:guid}/acknowledge"), RequirePermission(Resolve)]
    public async Task<ActionResult<ServiceRequestDto>> Acknowledge(Guid id, CancellationToken token) => Ok(await requests.AcknowledgeAsync(id, token));

    [HttpPost("{id:guid}/attach"), RequirePermission(Resolve)]
    public async Task<ActionResult<ServiceRequestDto>> Attach(Guid id, AttachRequest request, CancellationToken token) => Ok(await requests.AttachAsync(id, request, token));

    [HttpPost("{id:guid}/duplicate"), RequirePermission(Resolve)]
    public async Task<ActionResult<ServiceRequestDto>> Duplicate(Guid id, DuplicateRequest request, CancellationToken token) => Ok(await requests.DuplicateAsync(id, request, token));

    [HttpPost("{id:guid}/no-action"), RequirePermission(Resolve)]
    public async Task<ActionResult<ServiceRequestDto>> NoAction(Guid id, DecisionRequest request, CancellationToken token) => Ok(await requests.NoActionAsync(id, request, token));
}
