using Microsoft.AspNetCore.Mvc;
using Onepunch.Common.Web.Authorization;
using WaterWorks.Core.Charges;

namespace WaterWorks.Api.Controllers;

/// <summary>
/// What the Charges setup page needs besides each kind's own list: the words the location uses, its starting
/// points (presets), and a try-out bill. They are location settings, so they follow the settings permissions.
/// </summary>
[Route("api/v1/charges")]
[ApiController]
public class ChargesController(IChargesService charges, IChargePresetService presets) : ControllerBase
{
    [HttpGet("terminology"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<Terminology>> GetTerminology(CancellationToken token) => Ok(await charges.GetTerminologyAsync(token));

    [HttpPut("terminology"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<Terminology>> SaveTerminology(Terminology request, CancellationToken token) => Ok(await charges.SaveTerminologyAsync(request, token));

    [HttpGet("presets"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<ChargePresets>> Presets(CancellationToken token) => Ok(await presets.ListAsync(token));

    [HttpPost("presets"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<ChargePresets>> AddPreset(ChargePresetRequest request, CancellationToken token) => Ok(await presets.SaveAsync(null, request, token));

    [HttpPut("presets/{id:guid}"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<ChargePresets>> ChangePreset(Guid id, ChargePresetRequest request, CancellationToken token) => Ok(await presets.SaveAsync(id, request, token));

    [HttpDelete("presets/{id:guid}"), RequirePermission("waterworks:Location Settings:Edit")]
    public async Task<ActionResult<ChargePresets>> RemovePreset(Guid id, CancellationToken token) => Ok(await presets.DeleteAsync(id, token));

    [HttpPost("preview"), RequirePermission("waterworks:Location Settings:View")]
    public async Task<ActionResult<ChargePreview>> Preview(ChargePreviewRequest request, CancellationToken token) => Ok(await charges.PreviewAsync(request, token));
}
