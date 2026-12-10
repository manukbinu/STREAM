using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Requests;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Authentication;

/// <summary>
/// Signs someone in. Deliberately an <see cref="IRequest{TResponse}"/> and not an <see cref="ICommand{TResponse}"/>: a command is rolled back
/// when it fails, and a failed sign-in must still be remembered (the wrong-password count, the lockout, the activity event). The handler
/// saves explicitly, once per outcome, and each save is atomic on its own.
/// </summary>
public sealed record LoginCommand(string UsernameOrEmail, string Password, bool RememberMe) : IRequest<AuthenticationResult>;

internal sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(command => command.UsernameOrEmail).NotEmpty().MaximumLength(256);

        // Not the password policy (that applies to choosing one), only a ceiling, so a huge input cannot be used to make the server hash for long.
        RuleFor(command => command.Password).NotEmpty().MaximumLength(256);
    }
}

internal sealed partial class LoginHandler(
    IIdentityDb db,
    IPasswordService passwords,
    IAccessTokenIssuer tokens,
    AuthSettings settings,
    TimeProvider time,
    IRequestInfo request,
    IActingUserScope acting,
    IActivityRecorder activity)
    : IHandler<LoginCommand, AuthenticationResult>
{
    public async Task<Result<AuthenticationResult>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var key = User.Normalize(command.UsernameOrEmail);
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.NormalizedUsername == key || candidate.NormalizedEmail == key, cancellationToken);

        if (user is null)
        {
            passwords.SimulateVerification(command.Password);
            await RecordFailureAsync(command.UsernameOrEmail, user: null, "unknown_account", cancellationToken);
            return AuthErrors.InvalidCredentials;
        }

        if (!user.CanSignIn)
        {
            passwords.SimulateVerification(command.Password);
            await RecordFailureAsync(user.Username, user, "account_unavailable", cancellationToken);
            return AuthErrors.InvalidCredentials;
        }

        if (user.IsLockedOut(now))
        {
            // Not even checked: while locked, a right password must fare no better than a wrong one.
            passwords.SimulateVerification(command.Password);
            await RecordFailureAsync(user.Username, user, "locked_out", cancellationToken);
            return AuthErrors.InvalidCredentials;
        }

        var check = passwords.Verify(user.PasswordHash!, command.Password);
        if (check == PasswordCheck.Failed)
        {
            var locked = user.RegisterFailedLogin(now, settings.MaxFailedLogins, settings.LockoutDuration);

            activity.Stage(FailedLoginRecord(user.Username, user, "wrong_password"));
            if (locked)
            {
                activity.Stage(new ActivityRecord(
                    ActivityTypes.SecurityAlert,
                    $"'{user.Username}' was locked for {settings.LockoutDuration.TotalMinutes.ToString("0.##", CultureInfo.InvariantCulture)} minutes after {settings.MaxFailedLogins} wrong passwords",
                    ModuleName: "Authentication",
                    EntityName: nameof(User),
                    RecordId: user.Id.ToString(CultureInfo.InvariantCulture),
                    UserId: user.Id,
                    Username: user.Username,
                    Label: user.Username));
            }

            await db.SaveChangesAsync(cancellationToken);
            return AuthErrors.InvalidCredentials;
        }

        // The right password. From here on everything written is the user's own doing.
        acting.ActAs(user.Id, user.Username);

        if (check == PasswordCheck.VerifiedRehashNeeded)
        {
            user.RehashPassword(passwords.Hash(command.Password));
        }

        user.RegisterSuccessfulLogin(now);

        var session = UserSession.Start(user.Id, command.RememberMe, request.IpAddress, request.UserAgent, now, SessionLifetimes.Absolute(settings, command.RememberMe));
        db.UserSessions.Add(session);

        var refreshToken = RefreshTokenSecret.Generate();
        var refreshExpiry = SessionLifetimes.TokenExpiry(settings, command.RememberMe, session.ExpiresAt, now);
        db.RefreshTokens.Add(RefreshToken.Issue(session.Id, RefreshTokenSecret.Hash(refreshToken), parentId: null, refreshExpiry));

        activity.Stage(new ActivityRecord(
            ActivityTypes.Login,
            $"'{user.Username}' signed in",
            ModuleName: "Authentication",
            EntityName: nameof(UserSession),
            RecordId: session.Id.ToString(CultureInfo.InvariantCulture),
            AdditionalMetadata: JsonSerializer.SerializeToElement(new { persistent = command.RememberMe }),
            Label: user.Username));

        await db.SaveChangesAsync(cancellationToken);

        var access = tokens.Issue(user.Id, session.Id, now);
        return new AuthenticationResult(
            access.Token,
            access.ExpiresAt,
            new SignedInUser(user.Id, user.Username, user.DisplayName, user.Email, user.MustChangePassword),
            new IssuedRefreshToken(refreshToken, refreshExpiry, command.RememberMe));
    }

    /// <summary>A failure with nothing else to save: recorded in its own transaction, so it survives whatever happens next.</summary>
    private Task RecordFailureAsync(string attempted, User? user, string reason, CancellationToken cancellationToken) =>
        activity.RecordAsync(FailedLoginRecord(attempted, user, reason), cancellationToken);

    private static ActivityRecord FailedLoginRecord(string attempted, User? user, string reason) => new(
        ActivityTypes.FailedLogin,
        user is null
            ? $"Failed sign-in for an unknown account{NameFingerprint(attempted)}"
            : $"Failed sign-in for '{user.Username}'",
        ModuleName: "Authentication",
        EntityName: nameof(User),
        RecordId: user?.Id.ToString(CultureInfo.InvariantCulture),
        AdditionalMetadata: JsonSerializer.SerializeToElement(new { reason }),
        UserId: user?.Id,
        Username: user?.Username,
        Label: user?.Username);

    /// <summary>
    /// What the log says of a name that belongs to no account: a short fingerprint, never the name. People sometimes put their password in the username
    /// box, and a log must never hold what could be one. The same name always gives the same fingerprint, so repeated attempts at one name can still be
    /// told from attempts at many, which is what somebody looking for a guessing attack needs.
    /// </summary>
    private static string NameFingerprint(string attempted) =>
        $" (name fingerprint {Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(attempted.Trim().ToLowerInvariant())).AsSpan(0, 4))})";
}
