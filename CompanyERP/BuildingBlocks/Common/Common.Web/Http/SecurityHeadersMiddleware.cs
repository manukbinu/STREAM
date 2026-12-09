using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Web.Http;

public sealed class SecurityHeadersOptions
{
    public const string SectionName = "SecurityHeaders";

    /// <summary>Policy for API responses. The gateway overrides it for the Angular app's static files.</summary>
    public string ContentSecurityPolicy { get; set; } = "default-src 'none'; frame-ancestors 'none'";
}

/// <summary>
/// Adds baseline browser-hardening headers to every response, errors included. Headers a later component already set
/// are left alone. API responses are never cached, since they carry personal and authorization data.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IOptions<SecurityHeadersOptions> options)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.TryAdd("X-Content-Type-Options", "nosniff");
            headers.TryAdd("X-Frame-Options", "DENY");
            headers.TryAdd("Referrer-Policy", "no-referrer");
            headers.TryAdd("Cross-Origin-Resource-Policy", "same-origin");
            headers.TryAdd("Permissions-Policy", "camera=(), microphone=(), geolocation=()");

            if (context.Request.Path.StartsWithSegments("/api"))
            {
                headers.TryAdd("Cache-Control", "no-store");
            }

            // The Swagger UI page (Development and Testing only) needs inline scripts, so it is exempt.
            if (!context.Request.Path.StartsWithSegments("/swagger"))
            {
                headers.TryAdd("Content-Security-Policy", options.Value.ContentSecurityPolicy);
            }

            return Task.CompletedTask;
        });

        return next(context);
    }
}
