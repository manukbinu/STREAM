using System.Collections.Concurrent;
using CompanyERP.Contracts.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Web.Security;

/// <summary>
/// Requires the caller to hold a permission, by its flat code: <c>[HasPermission(PermissionCodes.Administration.Basic.Companies.Company.Create)]</c>.
/// The answer comes from the caller's security snapshot, so it reflects changes within seconds. Several on one endpoint all have to be satisfied.
/// Every endpoint must declare its access rule: this, <c>[Authorize]</c> (any signed-in user), <c>[AllowAnonymous]</c> or <c>[InternalEndpoint]</c>.
/// An endpoint that declares nothing is refused, and a test fails.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute(string permission) : AuthorizeAttribute(PolicyPrefix + permission)
{
    internal const string PolicyPrefix = "erp:permission:";

    public string Permission { get; } = permission;
}

/// <summary>
/// Lets an endpoint be used by someone who must change their password first: the endpoint to change it, to see who they are, and to sign out.
/// Every other endpoint refuses such a person, whatever they would otherwise be allowed.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowWhenPasswordChangeRequiredAttribute : Attribute;

/// <summary>Passes only for an account that may act, whose session has not been ended, and who is not obliged to change their password first.</summary>
internal sealed class SecurityGateRequirement : IAuthorizationRequirement;

internal sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}

internal sealed class SecurityGateHandler(IHttpContextAccessor accessor) : AuthorizationHandler<SecurityGateRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, SecurityGateRequirement requirement)
    {
        var http = accessor.HttpContext;
        if (http?.Items[SecurityKeys.SnapshotItem] is not SecuritySnapshot snapshot)
        {
            // Authenticated by something that did not load a snapshot: not a way in.
            context.Fail(new AuthorizationFailureReason(this, AuthProblemCodes.Unauthenticated));
            return Task.CompletedTask;
        }

        if (snapshot.MustChangePassword && http.GetEndpoint()?.Metadata.GetMetadata<AllowWhenPasswordChangeRequiredAttribute>() is null)
        {
            context.Fail(new AuthorizationFailureReason(this, AuthProblemCodes.PasswordChangeRequired));
            return Task.CompletedTask;
        }

        context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

internal sealed class PermissionHandler(IHttpContextAccessor accessor) : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (accessor.HttpContext?.Items[SecurityKeys.SnapshotItem] is SecuritySnapshot snapshot && snapshot.Allows(requirement.Permission))
        {
            context.Succeed(requirement);
        }
        else
        {
            context.Fail(new AuthorizationFailureReason(this, AuthProblemCodes.PermissionDenied));
        }

        return Task.CompletedTask;
    }
}

/// <summary>Builds the policy behind <see cref="HasPermissionAttribute"/> on demand, one per permission code.</summary>
internal sealed class ErpAuthorizationPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    private readonly ConcurrentDictionary<string, AuthorizationPolicy> _policies = new(StringComparer.Ordinal);

    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(HasPermissionAttribute.PolicyPrefix, StringComparison.Ordinal))
        {
            return base.GetPolicyAsync(policyName);
        }

        var policy = _policies.GetOrAdd(policyName, name => new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new SecurityGateRequirement(), new PermissionRequirement(name[HasPermissionAttribute.PolicyPrefix.Length..]))
            .Build());

        return Task.FromResult<AuthorizationPolicy?>(policy);
    }
}

/// <summary>Turns a refused request into the platform's problem document, with a code the Angular app can act on, instead of an empty 401 or 403.</summary>
internal sealed class ErpAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private static readonly HashSet<string> KnownCodes =
    [
        AuthProblemCodes.Unauthenticated,
        AuthProblemCodes.TokenExpired,
        AuthProblemCodes.InvalidToken,
        AuthProblemCodes.SessionRevoked,
        AuthProblemCodes.AccountInactive,
        AuthProblemCodes.PermissionDenied,
        AuthProblemCodes.PasswordChangeRequired,
        AuthProblemCodes.AuthorizationUnavailable,
    ];

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        // A request that matched no endpoint has nothing to protect and nothing to run: it falls through to the standard 404 (and to the
        // development-only Swagger UI). The fallback policy exists for endpoints that forgot to declare an access rule, and those have an endpoint.
        if (authorizeResult.Succeeded || context.GetEndpoint() is null)
        {
            await next(context);
            return;
        }

        string code;
        int status;
        string title;

        if (authorizeResult.Challenged)
        {
            code = context.Items[SecurityKeys.FailureCodeItem] as string ?? AuthProblemCodes.Unauthenticated;
            if (code == AuthProblemCodes.AuthorizationUnavailable)
            {
                status = StatusCodes.Status503ServiceUnavailable;
                title = "Permissions cannot be confirmed right now.";
            }
            else
            {
                status = StatusCodes.Status401Unauthorized;
                title = "Authentication is required.";
                context.Response.Headers.WWWAuthenticate = code == AuthProblemCodes.Unauthenticated
                    ? "Bearer"
                    : $"Bearer error=\"invalid_token\", error_description=\"{code}\"";
            }
        }
        else
        {
            var reason = authorizeResult.AuthorizationFailure?.FailureReasons.Select(r => r.Message).FirstOrDefault(KnownCodes.Contains);
            code = reason ?? AuthProblemCodes.PermissionDenied;
            status = StatusCodes.Status403Forbidden;
            title = code == AuthProblemCodes.PasswordChangeRequired ? "You must change your password first." : "You do not have permission to do this.";
        }

        context.Response.StatusCode = status;

        var problem = new Microsoft.AspNetCore.Mvc.ProblemDetails { Status = status, Title = title };
        problem.Extensions[Errors.ErpProblemKeys.Code] = code;

        await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
        });
    }
}

public static class AuthorizationSetup
{
    /// <summary>
    /// Authorization with no way in by accident: signed-in is the default for <c>[Authorize]</c>, an endpoint that declares no access rule at
    /// all is refused for everyone, and refusals use the platform's problem contract.
    /// </summary>
    internal static IServiceCollection AddErpAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new SecurityGateRequirement()).Build();

            // Deny by default: reached only by endpoints with no [Authorize], [HasPermission], [AllowAnonymous] or [InternalEndpoint] at all.
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireAssertion(_ => false).Build();
        });

        services.AddSingleton<IAuthorizationPolicyProvider, ErpAuthorizationPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, SecurityGateHandler>();
        services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ErpAuthorizationResultHandler>();
        return services;
    }
}

/// <summary>Tells the browser the version of the caller's permissions with every response, so it re-reads its menus and buttons when it changes.</summary>
internal sealed class AuthzVersionMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(static state =>
        {
            var http = (HttpContext)state;
            if (http.Items[SecurityKeys.SnapshotItem] is SecuritySnapshot snapshot)
            {
                http.Response.Headers[CompanyERP.Contracts.ErpHeaders.AuthzVersion] = snapshot.Version.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return Task.CompletedTask;
        }, context);

        return next(context);
    }
}
