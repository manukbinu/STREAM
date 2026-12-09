using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Organization;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Users;

/// <summary>
/// The rules that no permission can talk its way past, for anything done to another person. Each is a refusal with a stable code:
/// <list type="bullet">
/// <item><c>user.system_immutable</c>: the platform's own identity cannot be changed (the entity says so);</item>
/// <item><c>user.cannot_change_self</c>: nobody switches off, deletes or resets the password of the account they are using;</item>
/// <item><c>user.last_administrator</c>: the last active holder of the System Administrator role cannot be switched off, deleted or lose the role;</item>
/// <item><c>user.outside_your_scope</c>: somebody who does not have every company cannot manage a person who has access to something the caller has not.</item>
/// </list>
/// </summary>
internal sealed class UserSafeguards(IIdentityDb db, ICallerSecurity caller, ICurrentUser currentUser)
{
    /// <summary>The caller's own scope. Nothing at all when nobody is signed in: unknown is not allowed.</summary>
    public OrgScope CallerScope => caller.Snapshot?.Scope ?? OrgScope.None;

    /// <summary>
    /// The person a change is about, tracked, if the caller may change them: there is such a person (a deleted one only when <paramref name="includeDeleted"/>), they are not
    /// the platform's own identity, and everything they may use is inside the caller's own scope. Each refusal is the stable error of its rule.
    /// </summary>
    public async Task<Result<User>> LoadForChangeAsync(long id, bool includeDeleted, CancellationToken cancellationToken)
    {
        var users = includeDeleted ? db.Users.IncludeDeleted() : db.Users.AsQueryable();
        var user = await users.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (user is null)
        {
            return UserErrors.NotFound;
        }

        if (user.IsSystem)
        {
            return UserErrors.SystemImmutable;
        }

        if (await CheckScopeAsync(user, cancellationToken) is { } outside)
        {
            return outside;
        }

        return user;
    }

    /// <summary>
    /// A caller without every company may manage only a person whose whole access (every company and branch) is inside their own, and never someone who has every company.
    /// </summary>
    public async Task<Error?> CheckScopeAsync(User target, CancellationToken cancellationToken)
    {
        var scope = CallerScope;
        if (scope.AllCompanies)
        {
            return null;
        }

        var access = await db.UserOrgAccess.AsNoTracking()
            .Where(row => row.UserId == target.Id)
            .Select(row => new ScopeAccess(row.OrgCompanyId, row.OrgBranchId))
            .ToListAsync(cancellationToken);

        return ScopeRules.Covers(scope, target.HasAllCompaniesAccess, access) ? null : UserErrors.OutsideYourScope;
    }

    /// <summary>Whether the person is the one making the request.</summary>
    public bool IsCaller(long userId) => currentUser.UserId == userId;

    public Error? CheckNotSelf(long userId) => IsCaller(userId) ? UserErrors.CannotChangeSelf : null;

    /// <summary>
    /// Whether this person holds the System Administrator role and nobody else who is active does: switching them off, deleting them or taking the role away would
    /// leave nobody who can do everything. A person who is already switched off does not count as a holder, so losing the role costs nothing.
    /// </summary>
    public async Task<bool> IsLastActiveAdministratorAsync(long userId, CancellationToken cancellationToken)
    {
        var holders = await (
            from assignment in db.UserRoles
            join role in db.Roles on assignment.RoleId equals role.Id
            join user in db.Users on assignment.UserId equals user.Id
            where role.Code == SystemRoles.SystemAdministrator && user.IsActive && !user.IsSystem
            select user.Id).Distinct().ToListAsync(cancellationToken);

        return holders.Count == 1 && holders[0] == userId;
    }

    /// <summary>Ends every session of the person that is still running, so their access tokens stop working within seconds (the revocation travels in the security snapshot).</summary>
    public async Task EndSessionsAsync(long userId, DateTimeOffset now, string reason, CancellationToken cancellationToken)
    {
        var sessions = await db.UserSessions.Where(session => session.UserId == userId && session.RevokedAt == null && session.ExpiresAt > now).ToListAsync(cancellationToken);
        if (sessions.Count == 0)
        {
            return;
        }

        sessions.ForEach(session => session.Revoke(now, reason));

        var ids = sessions.Select(session => session.Id).ToList();
        var tokens = await db.RefreshTokens.Where(token => ids.Contains(token.SessionId) && token.RevokedAt == null).ToListAsync(cancellationToken);
        tokens.ForEach(token => token.Revoke(now));
    }

    /// <summary>
    /// Lets go of the sessions and refresh tokens this unit of work has read, once their ending has been saved. A person who is deleted cannot be deleted while rows that
    /// belong to them are still being tracked (the database restricts it, and so does the context), so the deletion starts from a context that is not holding them.
    /// </summary>
    public void ForgetSessions()
    {
        foreach (var entry in db.ChangeTracker.Entries().Where(entry => entry.Entity is UserSession or RefreshToken).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    /// <summary>
    /// Whether another live person already has this name or address, in either role: a username is typed in the same box as an email address to sign in, so one
    /// person's username must never be another's email (it would be unclear whose password the box asks for).
    /// </summary>
    public Task<bool> IsSignInNameTakenAsync(string normalizedName, long? exceptUserId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(user => user.Id != exceptUserId && (user.NormalizedUsername == normalizedName || user.NormalizedEmail == normalizedName), cancellationToken);
}
