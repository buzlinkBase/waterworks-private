using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// Consumers of the current location. Balances and the ledger are money: they are for a
/// caller who holds <c>waterworks:Ledger:View</c>, so a meter reader sees a consumer without them.
/// </summary>
[Route("api/v1/consumers")]
[ApiController]
public class ConsumersController(IConsumerService consumers, IMeterService meters, IAccountClosureService closures, IConsumerActivityService activity) : ControllerBase
{
    private const string LedgerView = "waterworks:Ledger:View";

    [HttpGet, RequirePermission("waterworks:Consumer:View")]
    public async Task<ActionResult<PagedResult<ConsumerListItem>>> Search([FromQuery] ConsumerQuery query, CancellationToken token) =>
        Ok(await consumers.SearchAsync(query, User.HasAnyPermission(LedgerView), token));

    [HttpGet("{id:guid}"), RequirePermission("waterworks:Consumer:View")]
    public async Task<ActionResult<ConsumerDetail>> Get(Guid id, CancellationToken token) =>
        Ok(await consumers.GetAsync(id, User.HasAnyPermission(LedgerView), token));

    /// <summary>The consumer's ledger, newest first, narrowed by date, type or words.</summary>
    [HttpGet("{id:guid}/ledger"), RequirePermission(LedgerView)]
    public async Task<ActionResult<PagedResult<LedgerLine>>> Ledger(Guid id, [FromQuery] LedgerQuery query, CancellationToken token) =>
        Ok(await consumers.LedgerAsync(id, query, token));

    [HttpPost, RequirePermission("waterworks:Consumer:Create")]
    public async Task<ActionResult<ConsumerDetail>> Create(ConsumerRequest request, CancellationToken token)
    {
        // A beginning entry is the same two actions as on their own pages, so it takes the same permissions.
        if (request.Opening is { } o)
        {
            if (!string.IsNullOrWhiteSpace(o.MeterNo) && !User.HasAnyPermission("waterworks:Meter:Edit")) return Forbid();
            if (o.Balance is { } balance && balance != 0 && !User.HasAnyPermission("waterworks:Data Import:Run")) return Forbid();
        }
        return Ok(Scrub(await consumers.CreateAsync(request, token)));
    }

    [HttpPut("{id:guid}"), RequirePermission("waterworks:Consumer:Edit")]
    public async Task<ActionResult<ConsumerDetail>> Update(Guid id, ConsumerRequest request, CancellationToken token) =>
        Ok(Scrub(await consumers.UpdateAsync(id, request, token)));

    /// <summary>A single opening balance, entered by hand. The bulk load is the import.</summary>
    [HttpPost("{id:guid}/opening-balance"), RequirePermission("waterworks:Data Import:Run")]
    public async Task<ActionResult<ConsumerDetail>> OpeningBalance(Guid id, OpeningBalanceRequest request, CancellationToken token) =>
        Ok(Scrub(await consumers.AddOpeningBalanceAsync(id, request, token)));

    /// <summary>Links another account as a connection of the same owner. It changes no bill, balance or meter.</summary>
    [HttpPost("{id:guid}/connections"), RequirePermission("waterworks:Consumer:Edit")]
    public async Task<ActionResult<ConsumerDetail>> LinkConnection(Guid id, LinkConnectionRequest request, CancellationToken token) =>
        Ok(Scrub(await consumers.LinkConnectionAsync(id, request.ConsumerId, token)));

    /// <summary>Takes this account out of its owner's connections.</summary>
    [HttpDelete("{id:guid}/connections"), RequirePermission("waterworks:Consumer:Edit")]
    public async Task<ActionResult<ConsumerDetail>> UnlinkConnection(Guid id, CancellationToken token) =>
        Ok(Scrub(await consumers.UnlinkConnectionAsync(id, token)));

    [HttpPost("{id:guid}/meter"), RequirePermission("waterworks:Meter:Edit")]
    public async Task<ActionResult<ConsumerDetail>> AssignMeter(Guid id, AssignMeterRequest request, CancellationToken token)
    {
        await meters.AssignAsync(id, request, token);
        return Ok(Scrub(await consumers.GetAsync(id, true, token)));
    }

    /// <summary>Payments, memos, discounts, applications, disconnection orders, reported problems and repairs of the consumer; each list only for a caller who may see it.</summary>
    [HttpGet("{id:guid}/activity"), RequirePermission("waterworks:Consumer:View")]
    public async Task<ActionResult<ConsumerActivity>> Activity(Guid id, CancellationToken token) =>
        Ok(await activity.GetAsync(id, new ActivityAccess(
            User.HasAnyPermission("waterworks:Cashiering:View"), User.HasAnyPermission("waterworks:Adjustment:View"), User.HasAnyPermission("waterworks:Discount:View"),
            User.HasAnyPermission("waterworks:Service Application:View"), User.HasAnyPermission("waterworks:Disconnection:View"),
            User.HasAnyPermission("waterworks:Service Request:View"), User.HasAnyPermission("waterworks:Job Order:View")), token));

    /// <summary>What closing the account would do: the balance, the last usage up to the reading, the deposit held and applied, the refund, and what blocks it.</summary>
    [HttpGet("{id:guid}/closure-preview"), RequirePermission("waterworks:Consumer:Close")]
    public async Task<ActionResult<ClosurePreview>> ClosurePreview(Guid id, [FromQuery] DateOnly? on, [FromQuery] decimal? reading, CancellationToken token) =>
        Ok(await closures.PreviewAsync(id, token, on, reading));

    [HttpPost("{id:guid}/close"), RequirePermission("waterworks:Consumer:Close")]
    public async Task<ActionResult<ClosureDto>> Close(Guid id, CloseAccountRequest request, CancellationToken token) => Ok(await closures.CloseAsync(id, request, token));

    [HttpGet("{id:guid}/closure"), RequirePermission("waterworks:Consumer:View")]
    public async Task<ActionResult<ClosureDto?>> Closure(Guid id, CancellationToken token) => Ok(await closures.GetAsync(id, token));

    // Create and update return the full view; take the money out when the caller may not see it.
    private ConsumerDetail Scrub(ConsumerDetail detail) =>
        User.HasAnyPermission(LedgerView) ? detail : detail with
        {
            Balance = null, HasOpeningBalance = null, Connections = detail.Connections?.Select(c => c with { Balance = null }).ToList(),
        };
}
