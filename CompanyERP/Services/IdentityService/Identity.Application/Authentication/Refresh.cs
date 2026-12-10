using System.Globalization;
using System.Text.Json;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Authentication;

/// <summary>Renews a session from its refresh token (the cookie). Not a command, for the same reason as sign-in: detecting theft must persist the revocation while failing.</summary>
public sealed record RefreshCommand(string? RefreshToken) : IRequest<AuthenticationResult>;

/// <summary>
/// Spends a refresh token and issues its successor (rotation). The rules, in order:
/// <list type="bullet">
/// <item>an unknown token is refused;</item>
/// <item>a token of an ended session, or of an account that may no longer sign in, is refused;</item>
/// <item>a token already spent <i>just now</i> is a duplicate request from the same browser (two tabs, a retry): it gets an access token but no
/// new cookie, because the first request's cookie is the right one;</item>
/// <item>a token spent <i>earlier</i> is a replay: the whole session is ended and a security event recorded, because the token may have been stolen;</item>
/// <item>otherwise it is spent and replaced. Two requests racing to spend the same token cannot both win: the second finds the first's work and is treated as a duplicate.</item>
/// </list>
/// </summary>
internal sealed class RefreshHandler(
    IIdentityDb db,
    IAccessTokenIssuer tokens,
    AuthSettings settings,
    TimeProvider time,
    IActingUserScope acting,
    IActivityRecorder activity)
    : IHandler<RefreshCommand, AuthenticationResult>
{
    private const int Attempts = 3;

    public async Task<Result<AuthenticationResult>> HandleAsync(RefreshCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            return AuthErrors.RefreshTokenMissing;
        }

        var hash = RefreshTokenSecret.Hash(command.RefreshToken);

        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            try
            {
                return await TryRefreshAsync(hash, cancellationToken);
            }
            catch (ConcurrencyConflictException) when (attempt < Attempts)
            {
                // Someone else changed the same token between our read and our write. Start again from what is now in the database.
                db.ChangeTracker.Clear();
            }
        }

        return AuthErrors.SessionEnded;
    }

    private async Task<Result<AuthenticationResult>> TryRefreshAsync(string hash, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();

        var stored = await db.RefreshTokens.FirstOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);
        if (stored is null)
        {
            return AuthErrors.RefreshTokenInvalid;
        }

        var session = await db.UserSessions.FirstAsync(candidate => candidate.Id == stored.SessionId, cancellationToken);
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == session.UserId, cancellationToken);

        if (user is null || !user.CanSignIn || !session.IsActive(now) || stored.RevokedAt is not null)
        {
            return AuthErrors.SessionEnded;
        }

        acting.ActAs(user.Id, user.Username);

        if (stored.UsedAt is { } usedAt)
        {
            if (now - usedAt <= settings.RefreshReuseLeeway)
            {
                return Issue(user, session, now, refreshToken: null);
            }

            await EndSessionForReuseAsync(user, session, now, cancellationToken);
            return AuthErrors.TokenReuseDetected;
        }

        if (stored.IsExpired(now))
        {
            return AuthErrors.SessionEnded;
        }

        stored.MarkUsed(now);
        session.Touch(now);

        var next = RefreshTokenSecret.Generate();
        var expiry = SessionLifetimes.TokenExpiry(settings, session.IsPersistent, session.ExpiresAt, now);
        db.RefreshTokens.Add(RefreshToken.Issue(session.Id, RefreshTokenSecret.Hash(next), stored.Id, expiry));

        await db.SaveChangesAsync(cancellationToken);

        return Issue(user, session, now, new IssuedRefreshToken(next, expiry, session.IsPersistent));
    }

    private async Task EndSessionForReuseAsync(User user, UserSession session, DateTimeOffset now, CancellationToken cancellationToken)
    {
        session.Revoke(now, SessionRevocationReasons.TokenReuse);

        var live = await db.RefreshTokens.Where(token => token.SessionId == session.Id && token.RevokedAt == null).ToListAsync(cancellationToken);
        live.ForEach(token => token.Revoke(now));

        activity.Stage(new ActivityRecord(
            ActivityTypes.SecurityAlert,
            $"A used refresh token of '{user.Username}' was presented again; the session was ended",
            ModuleName: "Authentication",
            EntityName: nameof(UserSession),
            RecordId: session.Id.ToString(CultureInfo.InvariantCulture),
            AdditionalMetadata: JsonSerializer.SerializeToElement(new { reason = SessionRevocationReasons.TokenReuse }),
            Label: user.Username));

        await db.SaveChangesAsync(cancellationToken);
    }

    private AuthenticationResult Issue(User user, UserSession session, DateTimeOffset now, IssuedRefreshToken? refreshToken)
    {
        var access = tokens.Issue(user.Id, session.Id, now);
        return new AuthenticationResult(
            access.Token,
            access.ExpiresAt,
            new SignedInUser(user.Id, user.Username, user.DisplayName, user.Email, user.MustChangePassword),
            refreshToken);
    }
}
