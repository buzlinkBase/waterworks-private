using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.EarlyPayments;

namespace WaterWorks.Api.Controllers;

/// <summary>The location's early payment incentives. They are location settings, so they follow the settings permissions.</summary>
[Route("api/v1/early-payments")]
[ApiController]
public class EarlyPaymentsController(IEarlyPaymentService incentives) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<IReadOnlyList<EarlyPaymentDto>>> List(CancellationToken token) => Ok(await incentives.ListAsync(token));

    [HttpPost, RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<EarlyPaymentDto>> Create(EarlyPaymentRequest request, CancellationToken token) => Ok(await incentives.SaveAsync(null, request, token));

    [HttpPut("{id:guid}"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<EarlyPaymentDto>> Update(Guid id, EarlyPaymentRequest request, CancellationToken token) => Ok(await incentives.SaveAsync(id, request, token));
}
