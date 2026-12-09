using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Common.Web.Errors;

/// <summary>
/// Turns any exception that escapes a request into a problem response and logs it once. Internal details are never
/// returned outside Development: the client gets a generic message plus the correlation id to quote.
/// </summary>
internal sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    private const int ClientClosedRequest = 499;

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = ClientClosedRequest;
            return true;
        }

        var (status, code, title, detail) = Map(exception);

        if (status >= StatusCodes.Status500InternalServerError)
        {
            LogUnhandled(logger, exception, code, httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            LogRejected(logger, exception.GetType().Name, code, httpContext.Request.Method, httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = status;

        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions[ErpProblemKeys.Code] = code;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private (int Status, string Code, string Title, string? Detail) Map(Exception exception) => exception switch
    {
        DomainException domain => (StatusCodes.Status422UnprocessableEntity, domain.Code, "The operation is not allowed.", domain.Message),
        ConcurrencyConflictException => (StatusCodes.Status409Conflict, "conflict.stale_record", "The record was changed by someone else. Reload it and try again.", null),
        OrgScopeViolationException => (StatusCodes.Status403Forbidden, "org.scope_violation", "You cannot access data outside your company or branch.", null),
        OrgContextNotSetException => (StatusCodes.Status400BadRequest, "org.context_required", "Select the company, branch and financial period you are working in to continue.", null),
        BadHttpRequestException bad => (bad.StatusCode, "bad_request", "The request is malformed.", null),
        _ => (
            StatusCodes.Status500InternalServerError,
            "internal_error",
            "An unexpected error occurred.",
            environment.IsDevelopment() ? exception.Message : null),
    };

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception ({Code}) for {Method} {Path}")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string code, string method, PathString path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request rejected by {ExceptionType} ({Code}) for {Method} {Path}")]
    private static partial void LogRejected(ILogger logger, string exceptionType, string code, string method, PathString path);
}
