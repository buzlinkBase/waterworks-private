using System.Security.Claims;
using Onepunch.Common.Lib.Security;
using WaterWorks.Core.Readings;

namespace WaterWorks.Api.Providers;

/// <summary>The signed-in user (the token's <c>sub</c>), their roles and permissions.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public string? Name => httpContextAccessor.HttpContext?.User.FindFirst("email")?.Value;

    public Guid? UserId => Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirst("sub")?.Value, out var id) ? id : null;

    public IReadOnlyCollection<string> Roles => httpContextAccessor.HttpContext?.User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList() ?? [];

    public bool IsOwnerOrAdmin => httpContextAccessor.HttpContext?.User.IsOwnerOrAdmin() == true;

    public bool Can(string permission) => httpContextAccessor.HttpContext?.User.HasPermission(permission) == true;
}
