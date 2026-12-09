using System.Security.Cryptography;
using System.Text;
using CompanyERP.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Web.Http.InternalApi;

/// <summary>
/// Keeps the internal surface off the public one. A service listens on two ports: a public one (reached only through
/// the gateway) and a loopback-only internal one. This middleware enforces the split by the port the request arrived on:
/// <list type="bullet">
/// <item><c>/internal/**</c> and <c>/health/**</c> exist only on the internal port;</item>
/// <item>the internal port serves nothing else;</item>
/// <item><c>/internal/**</c> additionally requires a valid <c>X-Internal-Api-Key</c>.</item>
/// </list>
/// A failure of any of these answers 404 or 401, so the internal surface cannot be probed from outside.
/// </summary>
public sealed class InternalApiGuardMiddleware(RequestDelegate next, IOptions<InternalApiOptions> options)
{
    public Task InvokeAsync(HttpContext context)
    {
        var settings = options.Value;
        var path = context.Request.Path;

        var isInternalPath = path.StartsWithSegments(InternalPaths.InternalPrefix) || path.StartsWithSegments(InternalPaths.HealthPrefix);
        var arrivedOnInternalPort = context.Connection.LocalPort == settings.Port;

        if (isInternalPath != arrivedOnInternalPort)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        if (path.StartsWithSegments(InternalPaths.InternalPrefix) && !HasValidKey(context, settings))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        return next(context);
    }

    internal static bool HasValidKey(HttpContext context, InternalApiOptions settings)
    {
        var presented = context.Request.Headers[ErpHeaders.InternalApiKey].ToString();
        if (presented.Length == 0)
        {
            return false;
        }

        var presentedBytes = Encoding.UTF8.GetBytes(presented);

        // Compare against every key without short-circuiting, so timing does not reveal which key matched.
        var valid = false;
        foreach (var key in settings.ApiKeys)
        {
            valid |= CryptographicOperations.FixedTimeEquals(presentedBytes, Encoding.UTF8.GetBytes(key));
        }

        return valid;
    }
}
