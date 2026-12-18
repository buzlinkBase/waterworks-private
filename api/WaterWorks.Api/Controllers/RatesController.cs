using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Rates;

namespace WaterWorks.Api.Controllers;

/// <summary>Rate sets: the tariff of a scope for a span of dates. Which one applies to a consumer is resolved by the bill run.</summary>
[Route("api/v1/rates")]
[ApiController]
public class RatesController(IRateService rates) : ControllerBase
{
    [HttpGet, RequirePermission("waterworks:Rates:View")]
    public async Task<ActionResult<IReadOnlyList<RateSetListItem>>> List(CancellationToken token) => Ok(await rates.ListAsync(token));

    [HttpGet("{id:guid}"), RequirePermission("waterworks:Rates:View")]
    public async Task<ActionResult<RateSetDetail>> Get(Guid id, CancellationToken token) => Ok(await rates.GetAsync(id, token));

    [HttpPost, RequirePermission("waterworks:Rates:Create")]
    public async Task<ActionResult<RateSetDetail>> Create(RateSetRequest request, CancellationToken token) => Ok(await rates.SaveAsync(null, request, token));

    [HttpPut("{id:guid}"), RequirePermission("waterworks:Rates:Edit")]
    public async Task<ActionResult<RateSetDetail>> Update(Guid id, RateSetRequest request, CancellationToken token) => Ok(await rates.SaveAsync(id, request, token));

    /// <summary>What a consumption would cost under this rate set, line by line. Changes nothing.</summary>
    [HttpPost("{id:guid}/calculate"), RequirePermission("waterworks:Rates:View")]
    public async Task<ActionResult<TariffResult>> Calculate(Guid id, CalculationRequest request, CancellationToken token) =>
        Ok(await rates.CalculateAsync(id, request, token));
}
