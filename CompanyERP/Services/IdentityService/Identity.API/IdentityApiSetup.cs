using System.Threading.RateLimiting;
using CompanyERP.Common.Web.Errors;
using CompanyERP.Common.Web.Security;
using CompanyERP.Identity.API.Authentication;
using CompanyERP.Identity.API.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.API;

public static class IdentityApiSetup
{
    public const string LoginLimiter = "login";
    public const string RefreshLimiter = "refresh";
    public const string PasswordResetLimiter = "password-reset";

    /// <summary>Identity's own web pieces: security with local keys and snapshots, the refresh cookie, the origin check, and rate limits on sign-in and refresh.</summary>
    public static IServiceCollection AddIdentityApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddErpLocalSecurity(configuration);
        services.AddSingleton<ITokenVerificationKeys, IdentityVerificationKeys>();
        services.AddScoped<ISecuritySnapshotSource, LocalSecuritySnapshotSource>();

        services.Configure<RefreshCookieOptions>(configuration.GetSection(RefreshCookieOptions.SectionName));
        services.Configure<WebClientOptions>(configuration.GetSection(WebClientOptions.SectionName));
        services.Configure<RateLimitOptions>(configuration.GetSection(RateLimitOptions.SectionName));
        services.AddScoped<RefreshCookie>();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;
        });

        // The limits are read when the limiter is first used, so tests and deployments can set them through configuration.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>((limiter, limits) =>
        {
            limiter.AddPolicy(LoginLimiter, context => PerClient(context, limits.Value.Login));
            limiter.AddPolicy(RefreshLimiter, context => PerClient(context, limits.Value.Refresh));
            limiter.AddPolicy(PasswordResetLimiter, context => PerClient(context, limits.Value.PasswordReset));
        });

        return services;
    }

    /// <summary>One window per client address (the real one, restored from the gateway's forwarded headers).</summary>
    private static RateLimitPartition<string> PerClient(HttpContext context, RateLimitRule rule) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = rule.PermitLimit,
                Window = TimeSpan.FromSeconds(rule.WindowSeconds),
                QueueLimit = 0,
            });

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var problem = new ProblemDetails { Status = StatusCodes.Status429TooManyRequests, Title = "Too many attempts. Wait a moment and try again." };
        problem.Extensions[ErpProblemKeys.Code] = "rate_limited";

        await http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem });
    }
}
