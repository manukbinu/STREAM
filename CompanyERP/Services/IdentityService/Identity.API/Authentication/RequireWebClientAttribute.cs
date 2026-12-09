using CompanyERP.Common.Web.Errors;
using CompanyERP.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.API.Authentication;

/// <summary>
/// Protects the endpoints that act on the refresh cookie (sign-in, refresh, sign-out) from requests another site makes in the browser's name.
/// SameSite=Strict already keeps the cookie from cross-site requests; this adds two independent checks: the request must carry the application's
/// own header (a page on another origin cannot add it without the server's permission), and a request from a page must come from an allowed origin.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class RequireWebClientAttribute() : TypeFilterAttribute(typeof(RequireWebClientFilter));

internal sealed class RequireWebClientFilter(IOptions<WebClientOptions> options) : IAsyncActionFilter
{
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;

        if (!string.Equals(request.Headers[ErpHeaders.Client], ErpHeaders.ClientWeb, StringComparison.Ordinal))
        {
            Refuse(context, "auth.client_header_missing");
            return Task.CompletedTask;
        }

        var origin = request.Headers.Origin.ToString();
        if (origin.Length > 0 && !options.Value.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            Refuse(context, "auth.origin_not_allowed");
            return Task.CompletedTask;
        }

        return next();
    }

    private static void Refuse(ActionExecutingContext context, string code)
    {
        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateProblemDetails(context.HttpContext, StatusCodes.Status403Forbidden, "The request was refused.");
        problem.Extensions[ErpProblemKeys.Code] = code;

        context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status403Forbidden, ContentTypes = { "application/problem+json" } };
    }
}
