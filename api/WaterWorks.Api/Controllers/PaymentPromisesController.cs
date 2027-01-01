using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Disconnections;

namespace WaterWorks.Api.Controllers;

/// <summary>Promises to pay. Whoever may list consumers for disconnection may record or cancel one.</summary>
[Route("api/v1/payment-promises")]
[ApiController]
public class PaymentPromisesController(IPaymentPromiseService promises) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Disconnection:View")]
    public async Task<ActionResult<IReadOnlyList<PromiseDto>>> Get([FromQuery] Guid? consumerId, CancellationToken token) => Ok(await promises.GetAsync(consumerId, token));

    /// <summary>How many days ahead a promise can be.</summary>
    [HttpGet("limit"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<PromiseLimit>> Limit(CancellationToken token) => Ok(await promises.GetLimitAsync(token));

    [HttpPost("consumers/{consumerId:guid}"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<PromiseDto>> Record(Guid consumerId, PromiseRequest request, CancellationToken token) => Ok(await promises.RecordAsync(consumerId, request, token));

    [HttpPost("{id:guid}/cancel"), RequirePermission("waterworks:Disconnection:Request")]
    public async Task<ActionResult<PromiseDto>> Cancel(Guid id, CancellationToken token) => Ok(await promises.CancelAsync(id, token));
}
