using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CompanyERP.Identity.API.Authentication;

/// <summary>What signing in and renewing return: the access token and who it is for. The refresh token is in a cookie, not here.</summary>
public sealed record SessionResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt, int ExpiresInSeconds, SignedInUser User);

public sealed record LoginRequest(string UsernameOrEmail, string Password, bool RememberMe = false);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record ForgotPasswordRequest(string UsernameOrEmail);

public sealed record ResetPasswordRequest(string Token, string NewPassword);

[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth")]
public sealed class AuthController(
    IHandler<LoginCommand, AuthenticationResult> login,
    IHandler<RefreshCommand, AuthenticationResult> refresh,
    IHandler<LogoutCommand, Unit> logout,
    IHandler<ChangePasswordCommand, Unit> changePassword,
    IHandler<ForgotPasswordCommand, Unit> forgotPassword,
    IHandler<ResetPasswordWithLinkCommand, Unit> resetPassword,
    RefreshCookie cookie,
    TimeProvider time) : ErpControllerBase
{
    /// <summary>Signs in with a username or email and a password. Answers with an access token and sets the refresh cookie.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [RequireWebClient]
    [EnableRateLimiting(IdentityApiSetup.LoginLimiter)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken) =>
        Session(await login.HandleAsync(new LoginCommand(request.UsernameOrEmail, request.Password, request.RememberMe), cancellationToken));

    /// <summary>Renews the session from the refresh cookie: a new access token, and a new refresh cookie in place of the one just used.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [RequireWebClient]
    [EnableRateLimiting(IdentityApiSetup.RefreshLimiter)]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        var result = await refresh.HandleAsync(new RefreshCommand(cookie.Read(Request)), cancellationToken);

        if (result.IsFailure)
        {
            // A refresh token that is no good must not be kept: the browser should stop sending it.
            if (result.Error.Code != AuthErrors.RefreshTokenMissing.Code)
            {
                cookie.Clear(Response);
            }

            return ProblemFor(result.Error);
        }

        return Session(result);
    }

    /// <summary>Ends the session. Works from the cookie, so it works after the access token has expired. Always succeeds.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [RequireWebClient]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await logout.HandleAsync(new LogoutCommand(cookie.Read(Request)), cancellationToken);
        cookie.Clear(Response);
        return NoContent();
    }

    /// <summary>Changes the signed-in user's own password. Allowed while a change is still required: it is the way out of that state.</summary>
    [HttpPost("change-password")]
    [Authorize]
    [AllowWhenPasswordChangeRequired]
    [IgnoreOrgContext]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken) =>
        FromResult(await changePassword.HandleAsync(new ChangePasswordCommand(request.CurrentPassword, request.NewPassword), cancellationToken), _ => NoContent());

    /// <summary>Emails a password-reset link, if the name or address is somebody's. Answers the same either way.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [RequireWebClient]
    [EnableRateLimiting(IdentityApiSetup.PasswordResetLimiter)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken) =>
        FromResult(await forgotPassword.HandleAsync(new ForgotPasswordCommand(request.UsernameOrEmail), cancellationToken), _ => NoContent());

    /// <summary>Sets a new password using the token from an emailed link.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [RequireWebClient]
    [EnableRateLimiting(IdentityApiSetup.PasswordResetLimiter)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken) =>
        FromResult(await resetPassword.HandleAsync(new ResetPasswordWithLinkCommand(request.Token, request.NewPassword), cancellationToken), _ => NoContent());

    private IActionResult Session(Result<AuthenticationResult> result)
    {
        if (result.IsFailure)
        {
            return ProblemFor(result.Error);
        }

        var value = result.Value;
        if (value.RefreshToken is not null)
        {
            cookie.Write(Response, value.RefreshToken);
        }

        // Anything that carries a credential must never be stored by a browser or a proxy.
        Response.Headers.CacheControl = "no-store";

        return Ok(new SessionResponse(
            value.AccessToken,
            "Bearer",
            value.AccessTokenExpiresAt,
            Math.Max(0, (int)(value.AccessTokenExpiresAt - time.GetUtcNow()).TotalSeconds),
            value.User));
    }
}
