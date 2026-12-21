using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Onepunch.Common.Lib;
using Onepunch.Common.Lib.Exceptions;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Core.Common;

namespace WaterWorks.Api.Exceptions;

/// <summary>
/// Turns an exception into the platform's error envelope (a ProblemDetails inside ResponseModel), so
/// the shared web client shows it and, for a plan refusal, offers the upgrade prompt.
/// </summary>
public sealed class GlobalExceptionHandler(IHostEnvironment env, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // The caller went away (page reload, superseded request): nothing to answer.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            if (!httpContext.Response.HasStarted) httpContext.Response.StatusCode = 499;
            return true;
        }

        var status = exception switch
        {
            GuardException or RuleException => StatusCodes.Status400BadRequest,
            UnauthorizedAccessException or UnauthorizedException => StatusCodes.Status401Unauthorized,
            ForbiddenException => StatusCodes.Status403Forbidden,
            KeyNotFoundException or NotFoundException => StatusCodes.Status404NotFound,
            DbUpdateConcurrencyException => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError,
        };

        if (status >= 500) logger.LogError(exception, "Unhandled exception on {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        var problem = new ProblemDetails
        {
            Type = $"https://httpstatuses.com/{status}",
            Title = TitleFor(status),
            Status = status,
            Detail = exception is DbUpdateConcurrencyException ? "Someone else just changed this. Refresh and try again." : status >= 500 && !(env.IsDevelopment() || env.EnvironmentName == "Testing") ? "Something went wrong. Please try again." : exception.Message,
            Instance = $"{httpContext.Request.Method} {httpContext.Request.Path}",
        };

        // A subscription refusal: the web switches on Type to show an upgrade prompt.
        if (exception is PlanRestrictionException restriction)
        {
            problem.Type = restriction.ProblemType;
            problem.Title = "Not included in your plan";
            foreach (var (key, value) in restriction.Extensions) problem.Extensions[key] = value;
        }

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(
            new ResponseModel<ProblemDetails> { Status = status, Message = "Error", Data = problem }, cancellationToken);
        return true;
    }

    private static string TitleFor(int status) => status switch
    {
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        409 => "Conflict",
        _ => "Server Error",
    };
}
