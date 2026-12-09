using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Roles;

/// <summary>A role, as a row of the list. What it grants is Stage 6's screen; here it is named, described, switched on or off and counted.</summary>
/// <param name="IsSystem">A role the platform itself relies on: it cannot be changed, switched off or deleted.</param>
/// <param name="UserCount">How many people hold it now.</param>
/// <param name="Version">The row version. A change sends it back, and is refused if the record has changed since.</param>
public sealed record RoleSummary(
    long Id,
    string Code,
    string Name,
    string? Description,
    bool IsActive,
    bool IsSystem,
    bool IsDeleted,
    int UserCount,
    long Version);

public sealed record RoleDetail(
    long Id,
    string Code,
    string Name,
    string? Description,
    bool IsActive,
    bool IsSystem,
    bool IsDeleted,
    int UserCount,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt);

internal sealed record RoleRow(
    long Id,
    string Code,
    string Name,
    string? Description,
    bool IsActive,
    bool IsSystem,
    bool IsDeleted,
    int UserCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt,
    uint Version);

internal static class RoleReads
{
    /// <summary>
    /// The roles with the number of people who hold each, in one query. People who were deleted do not count. (The count says so itself: when a query lifts the soft-delete
    /// filter to read a deleted role, the filter is lifted for everything in that query, the people included.)
    /// </summary>
    public static IQueryable<RoleRow> Rows(IIdentityDb db, IQueryable<Role> roles) =>
        roles.Select(role => new RoleRow(
            role.Id,
            role.Code,
            role.Name,
            role.Description,
            role.IsActive,
            role.IsSystem,
            role.IsDeleted,
            (from assignment in db.UserRoles join user in db.Users on assignment.UserId equals user.Id where assignment.RoleId == role.Id && !assignment.IsDeleted && !user.IsDeleted select assignment.Id).Count(),
            role.CreatedAt,
            role.ModifiedAt,
            EF.Property<uint>(role, RowVersion.Property)));

    public static RoleSummary Summary(RoleRow row) =>
        new(row.Id, row.Code, row.Name, row.Description, row.IsActive, row.IsSystem, row.IsDeleted, row.UserCount, row.Version);

    public static RoleDetail Detail(RoleRow row) =>
        new(row.Id, row.Code, row.Name, row.Description, row.IsActive, row.IsSystem, row.IsDeleted, row.UserCount, row.Version, row.CreatedAt, row.ModifiedAt);

    /// <summary>One role, deleted or not; null if there is no such role.</summary>
    public static async Task<RoleDetail?> DetailAsync(IIdentityDb db, long id, CancellationToken cancellationToken)
    {
        var row = await Rows(db, db.Roles.IncludeDeleted().AsNoTracking().Where(role => role.Id == id)).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : Detail(row);
    }
}

internal static class RoleErrors
{
    public static Error NotFound { get; } = Error.NotFound("role.not_found", "There is no such role.");

    public static Error SystemImmutable { get; } = Error.Conflict("role.system_immutable", "A system role cannot be changed.");

    public static Error CodeTaken { get; } = FieldErrors.Conflict("role.code_taken", "Another role already has that code.", "code");

    public static Error InUse(int people) => Error.Conflict(
        "role.in_use",
        people == 1
            ? "One person still has this role. Take it away from them first."
            : $"{people} people still have this role. Take it away from them first.");
}
