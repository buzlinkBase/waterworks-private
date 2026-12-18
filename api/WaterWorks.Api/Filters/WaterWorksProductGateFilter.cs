using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Filters;
using Onepunch.Common.Lib.Security;
using Onepunch.Common.Web.Subscriptions;

namespace WaterWorks.Api.Filters;

/// <summary>
/// Global gate: every Water Works endpoint needs the account's plan to include the Water Works
/// system (<c>waterworks.core</c>). The Owner passes every permission check but still cannot use a
/// system the plan does not include. Anonymous endpoints are left alone. Refuses with 403 "plan-required".
/// </summary>
public class WaterWorksProductGateFilter : IAsyncActionFilter
{
    private static readonly RequireProductAttribute Gate = new(PermissionProducts.WaterWorks);

    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next) =>
        context.ActionDescriptor.EndpointMetadata.Any(m => m is IAllowAnonymous)
            ? next()
            : Gate.OnActionExecutionAsync(context, next);
}
