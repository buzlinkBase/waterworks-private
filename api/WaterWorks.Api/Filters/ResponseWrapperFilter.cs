using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Onepunch.Common.Lib;

namespace WaterWorks.Api.Filters;

/// <summary>
/// Wraps every result in the platform's envelope <c>{ message, status, data }</c>, which the shared
/// web client (<c>@onepunch/core/http</c>) unwraps. Same behaviour as hrms-api.
/// </summary>
public class ResponseWrapperFilter : IResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        var path = context.HttpContext.Request.Path;
        if (path.StartsWithSegments("/swagger") || path.StartsWithSegments("/health")) return;

        var status = context.HttpContext.Response.StatusCode;
        if (context.Result is ObjectResult { StatusCode: { } code }) status = code;
        var message = status < 400 ? "Success" : "Error";

        switch (context.Result)
        {
            case ObjectResult obj when obj.Value is not null && IsWrapped(obj.Value.GetType()):
                return;
            case ObjectResult obj:
                context.Result = new ObjectResult(new ResponseModel<object> { Status = status, Message = message, Data = obj.Value }) { StatusCode = status };
                break;
            case EmptyResult:
                context.Result = new ObjectResult(new ResponseModel<object> { Status = status, Message = message, Data = null }) { StatusCode = status };
                break;
        }
    }

    public void OnResultExecuted(ResultExecutedContext context) { }

    private static bool IsWrapped(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ResponseModel<>);
}
