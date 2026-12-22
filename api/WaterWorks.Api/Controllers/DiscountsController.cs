using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Common;
using WaterWorks.Core.Discounts;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// Discount types and consumer enrollments. Asking for a discount, deciding it and editing the types are
/// separate permissions, so the person who takes the application need not be the one who approves it.
/// </summary>
[Route("api/v1/discounts")]
[ApiController]
public class DiscountsController(IDiscountService discounts) : ControllerBase
{
    [HttpGet("types"), RequirePermission("waterworks:Discount:View")]
    public async Task<ActionResult<IReadOnlyList<DiscountTypeDto>>> Types(CancellationToken token) => Ok(await discounts.GetTypesAsync(token));

    [HttpPost("types"), RequirePermission("waterworks:Discount:Manage")]
    public async Task<ActionResult<DiscountTypeDto>> CreateType(DiscountTypeRequest request, CancellationToken token) => Ok(await discounts.SaveTypeAsync(null, request, token));

    [HttpPut("types/{id:guid}"), RequirePermission("waterworks:Discount:Manage")]
    public async Task<ActionResult<DiscountTypeDto>> UpdateType(Guid id, DiscountTypeRequest request, CancellationToken token) => Ok(await discounts.SaveTypeAsync(id, request, token));

    [HttpPost("types/{id:guid}/clone"), RequirePermission("waterworks:Discount:Manage")]
    public async Task<ActionResult<DiscountTypeDto>> CloneType(Guid id, CancellationToken token) => Ok(await discounts.CloneTypeAsync(id, token));

    [HttpGet("enrollments"), RequirePermission("waterworks:Discount:View")]
    public async Task<ActionResult<PagedResult<EnrollmentDto>>> Search([FromQuery] EnrollmentQuery query, CancellationToken token) => Ok(await discounts.SearchAsync(query, token));

    [HttpGet("enrollments/{id:guid}"), RequirePermission("waterworks:Discount:View")]
    public async Task<ActionResult<EnrollmentDto>> Get(Guid id, CancellationToken token) => Ok(await discounts.GetAsync(id, token));

    [HttpPost("enrollments"), RequirePermission("waterworks:Discount:Request")]
    public async Task<ActionResult<EnrollmentDto>> Enroll(EnrollRequest request, CancellationToken token) => Ok(await discounts.EnrollAsync(request, token));

    [HttpPut("enrollments/{id:guid}/documents"), RequirePermission("waterworks:Discount:Request")]
    public async Task<ActionResult<EnrollmentDto>> Documents(Guid id, DocumentsRequest request, CancellationToken token) => Ok(await discounts.SetDocumentsAsync(id, request, token));

    [HttpPut("enrollments/{id:guid}/details"), RequirePermission("waterworks:Discount:Request")]
    public async Task<ActionResult<EnrollmentDto>> Details(Guid id, DetailsRequest request, CancellationToken token) => Ok(await discounts.SetDetailsAsync(id, request, token));

    [HttpPost("enrollments/{id:guid}/approve"), RequirePermission("waterworks:Discount:Approve")]
    public async Task<ActionResult<EnrollmentDto>> Approve(Guid id, ApproveRequest request, CancellationToken token) => Ok(await discounts.ApproveAsync(id, request, token));

    [HttpPost("enrollments/{id:guid}/reject"), RequirePermission("waterworks:Discount:Approve")]
    public async Task<ActionResult<EnrollmentDto>> Reject(Guid id, DecisionRequest request, CancellationToken token) => Ok(await discounts.RejectAsync(id, request, token));

    [HttpPost("enrollments/{id:guid}/revoke"), RequirePermission("waterworks:Discount:Approve")]
    public async Task<ActionResult<EnrollmentDto>> Revoke(Guid id, DecisionRequest request, CancellationToken token) => Ok(await discounts.RevokeAsync(id, request, token));

    [HttpPost("enrollments/{id:guid}/renew"), RequirePermission("waterworks:Discount:Approve")]
    public async Task<ActionResult<EnrollmentDto>> Renew(Guid id, RenewRequest request, CancellationToken token) => Ok(await discounts.RenewAsync(id, request, token));
}
