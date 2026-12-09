using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Users;

/// <summary>A role a person holds, as the list and the record show it.</summary>
public sealed record RoleRef(long Id, string Name);

/// <summary>A person, as a row of the list. Never carries a password or a hash.</summary>
/// <param name="IsLockedOut">Too many wrong passwords: they cannot sign in until the lockout ends (or an administrator resets the password).</param>
/// <param name="Version">The row version. A change sends it back, and is refused if the record has changed since.</param>
public sealed record UserSummary(
    long Id,
    string Username,
    string DisplayName,
    string? Email,
    bool IsActive,
    bool IsDeleted,
    bool IsLockedOut,
    bool MustChangePassword,
    DateTimeOffset? LastLoginAt,
    IReadOnlyList<RoleRef> Roles,
    long Version);

/// <summary>A person, as the record shows them.</summary>
/// <param name="HasAllCompaniesAccess">The person may use every company (the bootstrap administrator). It is never set through the API.</param>
public sealed record UserDetail(
    long Id,
    string Username,
    string DisplayName,
    string? Email,
    bool IsActive,
    bool IsDeleted,
    bool IsLockedOut,
    bool MustChangePassword,
    DateTimeOffset? LastLoginAt,
    IReadOnlyList<RoleRef> Roles,
    long Version,
    bool HasAllCompaniesAccess,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);

/// <summary>What a query reads of a person in one go.</summary>
internal sealed record UserRow(
    long Id,
    string Username,
    string DisplayName,
    string? Email,
    bool IsActive,
    bool IsDeleted,
    bool IsLockedOut,
    bool MustChangePassword,
    DateTimeOffset? LastLoginAt,
    bool HasAllCompaniesAccess,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt,
    uint Version);

/// <summary>How people are read: one projection for the list and the record, and the roles of many people in one query.</summary>
internal static class UserReads
{
    public static IQueryable<UserRow> Rows(IQueryable<User> users, DateTimeOffset now) =>
        users.Select(user => new UserRow(
            user.Id,
            user.Username,
            user.DisplayName,
            user.Email,
            user.IsActive,
            user.IsDeleted,
            user.LockoutEndAt != null && user.LockoutEndAt > now,
            user.MustChangePassword,
            user.LastLoginAt,
            user.HasAllCompaniesAccess,
            user.CreatedAt,
            user.ModifiedAt,
            EF.Property<uint>(user, RowVersion.Property)));

    /// <summary>The roles each of the people holds (live roles only), by person, in one query however many people there are.</summary>
    public static async Task<ILookup<long, RoleRef>> RolesAsync(IIdentityDb db, IReadOnlyCollection<long> userIds, CancellationToken cancellationToken)
    {
        var rows = await (
            from assignment in db.UserRoles.AsNoTracking()
            join role in db.Roles.AsNoTracking() on assignment.RoleId equals role.Id
            where userIds.Contains(assignment.UserId)
            orderby role.Name, role.Id
            select new { assignment.UserId, role.Id, role.Name }).ToListAsync(cancellationToken);

        return rows.ToLookup(row => row.UserId, row => new RoleRef(row.Id, row.Name));
    }

    public static UserSummary Summary(UserRow row, IEnumerable<RoleRef> roles) => new(
        row.Id,
        row.Username,
        row.DisplayName,
        row.Email,
        row.IsActive,
        row.IsDeleted,
        row.IsLockedOut,
        row.MustChangePassword,
        row.LastLoginAt,
        [.. roles],
        row.Version);

    public static UserDetail Detail(UserRow row, IEnumerable<RoleRef> roles) => new(
        row.Id,
        row.Username,
        row.DisplayName,
        row.Email,
        row.IsActive,
        row.IsDeleted,
        row.IsLockedOut,
        row.MustChangePassword,
        row.LastLoginAt,
        [.. roles],
        row.Version,
        row.HasAllCompaniesAccess,
        row.CreatedAt,
        row.ModifiedAt);

    /// <summary>One person as the record shows them, deleted or not; null if there is no such person.</summary>
    public static async Task<UserDetail?> DetailAsync(IIdentityDb db, TimeProvider time, long id, CancellationToken cancellationToken)
    {
        var row = await Rows(db.Users.IncludeDeleted().AsNoTracking().Where(user => user.Id == id), time.GetUtcNow()).FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var roles = await RolesAsync(db, [id], cancellationToken);
        return Detail(row, roles[id]);
    }
}

internal static class UserErrors
{
    public static Error NotFound { get; } = Error.NotFound("user.not_found", "There is no such user.");

    public static Error SystemImmutable { get; } = Error.Conflict("user.system_immutable", "The system identity cannot be changed.");

    public static Error CannotChangeSelf { get; } = Error.Conflict("user.cannot_change_self", "You cannot do this to yourself.");

    public static Error LastAdministrator { get; } = Error.Conflict(
        "user.last_administrator",
        "This is the last active System Administrator. Give the role to someone else first.");

    public static Error OutsideYourScope { get; } = Error.Forbidden(
        "user.outside_your_scope",
        "This person has access to companies or branches that are not yours, so you cannot change them.");

    public static Error UsernameTaken { get; } = FieldErrors.Conflict("user.username_taken", "That username is already taken.", "username");

    public static Error EmailInUse { get; } = FieldErrors.Conflict("user.email_in_use", "Another person already has that email address.", "email");
}
