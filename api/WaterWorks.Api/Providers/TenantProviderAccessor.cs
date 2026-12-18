using BuzlinkRepository;

namespace WaterWorks.Api.Providers;

/// <summary>
/// The location (tenant) of the current request: the <c>tenantId</c> claim of the signed-in user. A
/// caller with no JWT (an internal call with an API key) may name one in <c>X-Tenant-ID</c>; an
/// authenticated user without the claim must not be able to pick a location by header.
/// </summary>
public class TenantProviderAccessor(IHttpContextAccessor httpContextAccessor) : ITenantProvider
{
    private Guid _tenantId;

    public Guid TenantId
    {
        get
        {
            if (_tenantId != Guid.Empty) return _tenantId;

            var context = httpContextAccessor.HttpContext;
            if (context is null) return Guid.Empty;

            var claim = context.User?.Claims
                .FirstOrDefault(c => string.Equals(c.Type, "tenantId", StringComparison.OrdinalIgnoreCase))?.Value;
            if (Guid.TryParse(claim, out var fromClaim) && fromClaim != Guid.Empty)
                return _tenantId = fromClaim;

            if (context.User?.Identity?.IsAuthenticated == true) return Guid.Empty;

            if (Guid.TryParse(context.Request.Headers["X-Tenant-ID"].FirstOrDefault(), out var fromHeader) && fromHeader != Guid.Empty)
                return _tenantId = fromHeader;

            return Guid.Empty;
        }
    }

    public void SetTenantId(Guid tenantId) => _tenantId = tenantId;
}
