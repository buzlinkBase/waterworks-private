using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Registry;

namespace WaterWorks.Api.Controllers;

/// <summary>Consumer classifications, meter brands, payment apps and fee types of the current location.</summary>
[Route("api/v1/masterdata")]
[ApiController]
public class MasterDataController(IMasterDataService master) : ControllerBase
{
    [HttpGet("classifications"), RequirePermission("waterworks:Master Data:View")]
    public async Task<ActionResult<IReadOnlyList<ClassificationDto>>> Classifications(CancellationToken token) => Ok(await master.GetClassificationsAsync(token));

    [HttpPost("classifications"), RequirePermission("waterworks:Master Data:Create")]
    public async Task<ActionResult<ClassificationDto>> CreateClassification(ClassificationRequest request, CancellationToken token) => Ok(await master.SaveClassificationAsync(null, request, token));

    [HttpPut("classifications/{id:guid}"), RequirePermission("waterworks:Master Data:Edit")]
    public async Task<ActionResult<ClassificationDto>> UpdateClassification(Guid id, ClassificationRequest request, CancellationToken token) => Ok(await master.SaveClassificationAsync(id, request, token));

    [HttpGet("meter-brands"), RequirePermission("waterworks:Master Data:View")]
    public async Task<ActionResult<IReadOnlyList<MeterBrandDto>>> MeterBrands(CancellationToken token) => Ok(await master.GetMeterBrandsAsync(token));

    [HttpPost("meter-brands"), RequirePermission("waterworks:Master Data:Create")]
    public async Task<ActionResult<MeterBrandDto>> CreateMeterBrand(MeterBrandRequest request, CancellationToken token) => Ok(await master.SaveMeterBrandAsync(null, request, token));

    [HttpPut("meter-brands/{id:guid}"), RequirePermission("waterworks:Master Data:Edit")]
    public async Task<ActionResult<MeterBrandDto>> UpdateMeterBrand(Guid id, MeterBrandRequest request, CancellationToken token) => Ok(await master.SaveMeterBrandAsync(id, request, token));

    [HttpGet("payment-apps"), RequirePermission("waterworks:Master Data:View")]
    public async Task<ActionResult<IReadOnlyList<PaymentAppDto>>> PaymentApps(CancellationToken token) => Ok(await master.GetPaymentAppsAsync(token));

    [HttpPost("payment-apps"), RequirePermission("waterworks:Master Data:Create")]
    public async Task<ActionResult<PaymentAppDto>> CreatePaymentApp(PaymentAppRequest request, CancellationToken token) => Ok(await master.SavePaymentAppAsync(null, request, token));

    [HttpPut("payment-apps/{id:guid}"), RequirePermission("waterworks:Master Data:Edit")]
    public async Task<ActionResult<PaymentAppDto>> UpdatePaymentApp(Guid id, PaymentAppRequest request, CancellationToken token) => Ok(await master.SavePaymentAppAsync(id, request, token));

    [HttpGet("fee-types"), RequirePermission("waterworks:Master Data:View")]
    public async Task<ActionResult<IReadOnlyList<FeeTypeDto>>> FeeTypes(CancellationToken token) => Ok(await master.GetFeeTypesAsync(token));

    [HttpPost("fee-types"), RequirePermission("waterworks:Master Data:Create")]
    public async Task<ActionResult<FeeTypeDto>> CreateFeeType(FeeTypeRequest request, CancellationToken token) => Ok(await master.SaveFeeTypeAsync(null, request, token));

    [HttpPut("fee-types/{id:guid}"), RequirePermission("waterworks:Master Data:Edit")]
    public async Task<ActionResult<FeeTypeDto>> UpdateFeeType(Guid id, FeeTypeRequest request, CancellationToken token) => Ok(await master.SaveFeeTypeAsync(id, request, token));
}
