using System.Globalization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Authentication;

/// <summary>Ends the session the refresh token belongs to. Identified by the cookie, not the access token, so it works after the access token has expired.</summary>
public sealed record LogoutCommand(string? RefreshToken) : IRequest<Unit>;

/// <summary>
/// Ending a session is idempotent: an unknown, expired or already-revoked token is not an error, the person is simply signed out. The
/// revocation reaches every service within seconds through the security snapshot, which is what kills the access tokens the session issued.
/// </summary>
internal sealed class LogoutHandler(IIdentityDb db, TimeProvider time, IActingUserScope acting, IActivityRecorder activity)
    : IHandler<LogoutCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            return Unit.Value;
        }

        var now = time.GetUtcNow();
        var hash = RefreshTokenSecret.Hash(command.RefreshToken);

        var stored = await db.RefreshTokens.FirstOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);
        if (stored is null)
        {
            return Unit.Value;
        }

        var session = await db.UserSessions.FirstAsync(candidate => candidate.Id == stored.SessionId, cancellationToken);
        if (session.RevokedAt is not null)
        {
            return Unit.Value;
        }

        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == session.UserId, cancellationToken);
        if (user is not null)
        {
            acting.ActAs(user.Id, user.Username);
        }

        session.Revoke(now, SessionRevocationReasons.Logout);
        stored.Revoke(now);

        activity.Stage(new ActivityRecord(
            ActivityTypes.Logout,
            $"'{user?.Username ?? "unknown"}' signed out",
            ModuleName: "Authentication",
            EntityName: nameof(UserSession),
            RecordId: session.Id.ToString(CultureInfo.InvariantCulture),
            Label: user?.Username));

        await db.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
