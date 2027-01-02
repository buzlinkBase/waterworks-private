using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Periods;

namespace WaterWorks.Api.Controllers;

/// <param name="CopySchedules">Also give every zone its previous schedule, moved to this month.</param>
public sealed record PeriodRequest(int Year, int Month, bool CopySchedules = false);

/// <summary>Billing periods (months) and the per-zone calendar of each: reading, bill, due, penalty and disconnection dates.</summary>
[Route("api/v1/periods")]
[ApiController]
public class PeriodsController(IPeriodService periods) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Billing Schedule:View")]
    public async Task<ActionResult<IReadOnlyList<PeriodListItem>>> List(CancellationToken token) => Ok(await periods.ListAsync(token));

    [HttpGet("{id:guid}"), RequirePermission("waterworks:Billing Schedule:View")]
    public async Task<ActionResult<PeriodDetail>> Get(Guid id, CancellationToken token) => Ok(await periods.GetAsync(id, token));

    [HttpPost, RequirePermission("waterworks:Billing Schedule:Create")]
    public async Task<ActionResult<PeriodDetail>> Create(PeriodRequest request, CancellationToken token) => Ok(await periods.CreateAsync(request.Year, request.Month, token, request.CopySchedules));

    /// <summary>Only a month nothing was recorded in.</summary>
    [HttpDelete("{id:guid}"), RequirePermission("waterworks:Billing Schedule:Delete")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken token)
    {
        await periods.DeleteAsync(id, token);
        return NoContent();
    }

    [HttpPut("{id:guid}/schedules"), RequirePermission("waterworks:Billing Schedule:Edit")]
    public async Task<ActionResult<ScheduleDto>> SaveSchedule(Guid id, ScheduleRequest request, CancellationToken token) => Ok(await periods.SaveScheduleAsync(id, request, token));

    [HttpPost("{id:guid}/schedules/copy-forward"), RequirePermission("waterworks:Billing Schedule:Edit")]
    public async Task<ActionResult<CopyForwardResult>> CopyForward(Guid id, CancellationToken token) => Ok(await periods.CopyForwardAsync(id, token));

    [HttpPost("{id:guid}/lock"), RequirePermission("waterworks:Billing Schedule:Lock")]
    public async Task<ActionResult<PeriodDetail>> Lock(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] LockRequest? request, CancellationToken token) =>
        Ok(await periods.SetLockedAsync(id, true, token, request?.Reason, request?.CarryUnbilled ?? true));

    /// <summary>Who has no bill for the month, and why. Shown before it is locked.</summary>
    [HttpGet("{id:guid}/unbilled"), RequirePermission("waterworks:Billing Schedule:View")]
    public async Task<ActionResult<UnbilledResult>> Unbilled(Guid id, CancellationToken token) => Ok(await periods.GetUnbilledAsync(id, token));

    [HttpPost("{id:guid}/unlock"), RequirePermission("waterworks:Billing Schedule:Lock")]
    public async Task<ActionResult<PeriodDetail>> Unlock(Guid id, UnlockRequest request, CancellationToken token) => Ok(await periods.SetLockedAsync(id, false, token, request.Reason));
}
