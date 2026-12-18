using WaterWorks.Core.Readings;

namespace WaterWorks.Api.Providers;

/// <summary>The signed-in user (the token's <c>sub</c>), for "approved by".</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public string? Name => httpContextAccessor.HttpContext?.User.FindFirst("email")?.Value;

    public Guid? UserId => Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirst("sub")?.Value, out var id) ? id : null;
}
