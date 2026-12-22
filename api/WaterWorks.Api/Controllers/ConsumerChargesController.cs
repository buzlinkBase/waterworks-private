using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.ConsumerCharges;

namespace WaterWorks.Api.Controllers;

/// <summary>Charges set for one consumer (installments, promissory notes): view with <c>Consumer:View</c>, change with <c>Consumer:Edit</c>.</summary>
[Route("api/v1/consumer-charges")]
[ApiController]
public class ConsumerChargesController(IConsumerChargeService charges) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Consumer:View")]
    public async Task<ActionResult<IReadOnlyList<ConsumerChargeDto>>> List([FromQuery] Guid consumerId, CancellationToken token) => Ok(await charges.ListAsync(consumerId, token));

    [HttpPost, RequirePermission("waterworks:Consumer:Edit")]
    public async Task<ActionResult<ConsumerChargeDto>> Create(ConsumerChargeRequest request, CancellationToken token) => Ok(await charges.SaveAsync(null, request, token));

    [HttpPut("{id:guid}"), RequirePermission("waterworks:Consumer:Edit")]
    public async Task<ActionResult<ConsumerChargeDto>> Update(Guid id, ConsumerChargeRequest request, CancellationToken token) => Ok(await charges.SaveAsync(id, request, token));

    [HttpPost("{id:guid}/active"), RequirePermission("waterworks:Consumer:Edit")]
    public async Task<ActionResult<ConsumerChargeDto>> SetActive(Guid id, [FromBody] ActiveRequest request, CancellationToken token) => Ok(await charges.SetActiveAsync(id, request.IsActive, token));

    public sealed record ActiveRequest(bool IsActive);
}
