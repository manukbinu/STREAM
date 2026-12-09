using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Infrastructure.Persistence;

/// <summary>
/// Reads the change feed. A reader must never skip a change, and "the changes with a higher number than I saw" does not guarantee it: two
/// transactions can commit in the opposite order to the one they started in. So the cursor is not the last number seen but PostgreSQL's own
/// answer to "which transactions have all finished?" (<c>pg_snapshot_xmin</c>): everything below it is settled and visible, everything at or above it
/// is read next time. Nothing is skipped and nothing is read twice.
/// </summary>
internal sealed class AuthzChangeFeed(IdentityDbContext db) : IAuthzChangeFeed
{
    /// <summary>If more changes than this settled since the cursor, listing them is pointless: everyone's cache is dropped.</summary>
    private const int MaxListedChanges = 2_000;

    public async Task<AuthzChanges> ReadAsync(long? after, CancellationToken cancellationToken)
    {
        var settled = await db.Database
            .SqlQuery<long>($"SELECT (pg_snapshot_xmin(pg_current_snapshot())::text)::bigint AS \"Value\"")
            .SingleAsync(cancellationToken);

        if (after is null)
        {
            return new AuthzChanges(settled, Everyone: false, []);
        }

        if (after > settled)
        {
            // A cursor from the future can only be a different database's: start again from here, trusting nothing held.
            return new AuthzChanges(settled, Everyone: true, []);
        }

        var rows = await db.Database
            .SqlQuery<ChangeRow>($"""
                SELECT kind, subject_id
                FROM identity.authz_changes
                WHERE is_deleted = false AND transaction_id >= {after} AND transaction_id < {settled}
                LIMIT {MaxListedChanges + 1}
                """)
            .ToListAsync(cancellationToken);

        if (rows.Count > MaxListedChanges || rows.Any(row => row.Kind == nameof(AuthzSubjectKind.Everyone)))
        {
            return new AuthzChanges(settled, Everyone: true, []);
        }

        var users = rows.Where(row => row.Kind == nameof(AuthzSubjectKind.User) && row.SubjectId is not null).Select(row => row.SubjectId!.Value).ToHashSet();
        var roles = rows.Where(row => row.Kind == nameof(AuthzSubjectKind.Role) && row.SubjectId is not null).Select(row => row.SubjectId!.Value).ToList();

        if (roles.Count > 0)
        {
            // A role changed: everyone who holds it now is affected. (Someone who lost it has a change of their own.)
            var holders = await db.UserRoles.AsNoTracking().Where(assignment => roles.Contains(assignment.RoleId)).Select(assignment => assignment.UserId).Distinct().ToListAsync(cancellationToken);
            users.UnionWith(holders);
        }

        return new AuthzChanges(settled, Everyone: false, [.. users.Order()]);
    }

    public Task<long> VersionAsync(long userId, IReadOnlyCollection<long> roleIds, CancellationToken cancellationToken)
    {
        var roles = roleIds.ToArray();

        return db.Database
            .SqlQuery<long>($"""
                SELECT COALESCE(MAX(transaction_id), 0) AS "Value"
                FROM identity.authz_changes
                WHERE is_deleted = false
                  AND (kind = 'Everyone'
                       OR (kind = 'User' AND subject_id = {userId})
                       OR (kind = 'Role' AND subject_id = ANY({roles})))
                """)
            .SingleAsync(cancellationToken);
    }

    /// <summary>
    /// What the query returns. EF Core maps its properties to columns with the same snake_case naming convention as the tables, so the query
    /// selects <c>kind</c> and <c>subject_id</c> as they are (only a single scalar is read from a column named <c>Value</c>).
    /// </summary>
    private sealed class ChangeRow
    {
        public string Kind { get; set; } = string.Empty;

        public long? SubjectId { get; set; }
    }
}
