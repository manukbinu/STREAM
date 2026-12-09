using System.Globalization;
using System.Security.Claims;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Activity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CompanyERP.Common.Web.Security;

public static class AuthenticationSetup
{
    /// <summary>
    /// JWT bearer authentication for a service: ES256 access tokens of type <c>at+jwt</c> from our issuer for our audience, nothing else.
    /// Once the signature and lifetime are right, the user's security snapshot is loaded and the token is refused if the account is not
    /// active or the session has been ended, so signing out, a password change or a deactivation reach every service within seconds.
    /// </summary>
    internal static IServiceCollection AddErpAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ErpJwtBearerSetup>();
        return services;
    }

    /// <summary>
    /// Authentication, the response header that tells the browser its permissions changed, authorization, then the working context (company and branch
    /// headers checked against the person's scope). What a person may do is decided first, and where they may do it second. Call it after routing.
    /// </summary>
    public static WebApplication UseErpSecurity(this WebApplication app)
    {
        app.UseAuthentication();
        app.UseMiddleware<AuthzVersionMiddleware>();
        app.UseAuthorization();
        app.UseMiddleware<OrgContextMiddleware>();
        return app;
    }

    private sealed class ErpJwtBearerSetup(IOptions<JwtOptions> jwtOptions, IOptions<IdentityClientOptions> identityOptions, TimeProvider time, IServiceProvider services)
        : IConfigureNamedOptions<JwtBearerOptions>
    {
        public void Configure(JwtBearerOptions options) => Configure(Options.DefaultName, options);

        public void Configure(string? name, JwtBearerOptions options)
        {
            if (name != JwtBearerDefaults.AuthenticationScheme)
            {
                return;
            }

            var jwt = jwtOptions.Value;

            options.TimeProvider = time;
            options.MapInboundClaims = false; // keep "sub" and "sid" as they are written, not renamed to long URIs
            options.RequireHttpsMetadata = false; // the key set is read over the loopback internal port
            options.SaveToken = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwt.Issuer,
                ValidateAudience = true,
                ValidAudience = jwt.Audience,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                ValidTypes = ["at+jwt"],
                ClockSkew = TimeSpan.FromSeconds(jwt.ClockSkewSeconds),
                NameClaimType = JwtDefaults.SubjectClaim,
                LifetimeValidator = (notBefore, expires, _, parameters) => ValidateLifetime(notBefore, expires, parameters, time),
            };

            if (services.GetService<ITokenVerificationKeys>() is { } keys)
            {
                options.TokenValidationParameters.IssuerSigningKeys = keys.Keys;
            }
            else
            {
                var identity = identityOptions.Value;
                options.MetadataAddress = new Uri(new Uri(identity.BaseUrl), InternalRoutes.OpenIdConfiguration).ToString();

                // The same client, with the same key and the same address, that fetches snapshots: one place says how Identity is reached.
                options.BackchannelHttpHandler = services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(RemoteSecuritySnapshotSource.ClientName);
                options.BackchannelTimeout = identity.RequestTimeout;

                // If Identity was not up when the first token arrived, look again soon, not after the default five minutes.
                options.RefreshInterval = TimeSpan.FromSeconds(15);
                options.AutomaticRefreshInterval = TimeSpan.FromHours(1);
            }

            options.Events = new JwtBearerEvents
            {
                OnAuthenticationFailed = RememberWhyAuthenticationFailed,
                OnTokenValidated = CheckSessionAndLoadSnapshotAsync,
            };
        }

        /// <summary>
        /// The standard lifetime check, but against the injected clock, so expiry can be tested without waiting. It throws the standard exceptions,
        /// because "the token expired" (renew it) and "the token is bad" (sign in again) are different answers for the client.
        /// </summary>
        private static bool ValidateLifetime(DateTime? notBefore, DateTime? expires, TokenValidationParameters parameters, TimeProvider time)
        {
            var now = time.GetUtcNow().UtcDateTime;

            if (expires is null)
            {
                throw new SecurityTokenNoExpirationException("The token has no expiry.");
            }

            if (notBefore is { } start && start > now + parameters.ClockSkew)
            {
                throw new SecurityTokenNotYetValidException("The token is not valid yet.") { NotBefore = start };
            }

            if (expires.Value < now - parameters.ClockSkew)
            {
                throw new SecurityTokenExpiredException("The token has expired.") { Expires = expires.Value };
            }

            return true;
        }

        private static Task RememberWhyAuthenticationFailed(AuthenticationFailedContext context)
        {
            context.HttpContext.Items[SecurityKeys.FailureCodeItem] = context.Exception is SecurityTokenExpiredException
                ? AuthProblemCodes.TokenExpired
                : AuthProblemCodes.InvalidToken;
            return Task.CompletedTask;
        }

        private static async Task CheckSessionAndLoadSnapshotAsync(TokenValidatedContext context)
        {
            var principal = context.Principal!;
            if (!TryGetId(principal, JwtDefaults.SubjectClaim, out var userId) || !TryGetId(principal, JwtDefaults.SessionClaim, out var sessionId))
            {
                Refuse(context, AuthProblemCodes.InvalidToken);
                return;
            }

            var source = context.HttpContext.RequestServices.GetRequiredService<ISecuritySnapshotSource>();

            Contracts.Security.SecuritySnapshot? snapshot;
            try
            {
                snapshot = await source.GetAsync(userId, context.HttpContext.RequestAborted);
            }
            catch (SecurityUnavailableException)
            {
                Refuse(context, AuthProblemCodes.AuthorizationUnavailable);
                return;
            }

            if (snapshot is null || !snapshot.IsActive)
            {
                Refuse(context, AuthProblemCodes.AccountInactive);
                return;
            }

            if (snapshot.IsSessionRevoked(sessionId))
            {
                Refuse(context, AuthProblemCodes.SessionRevoked);
                return;
            }

            context.HttpContext.Items[SecurityKeys.SnapshotItem] = snapshot;
        }

        private static void Refuse(TokenValidatedContext context, string code)
        {
            context.HttpContext.Items[SecurityKeys.FailureCodeItem] = code;
            context.Fail(code);
        }

        private static bool TryGetId(ClaimsPrincipal principal, string claim, out long id) =>
            long.TryParse(principal.FindFirstValue(claim), NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }
}
