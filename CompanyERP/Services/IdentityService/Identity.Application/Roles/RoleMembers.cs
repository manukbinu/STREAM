using System.Linq.Expressions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Application.Users;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Roles;

/// <summary>A person who holds a role, as the role's people are listed.</summary>
public sealed record RoleMember(long Id, string Username, string DisplayName, bool IsActive);

internal static class RoleMemberReads
{
    public static RoleMember Of(User user) => new(user.Id, user.Username, user.DisplayName, user.IsActive);

    /// <summary>The role, as long as it exists and is not deleted: the people of a role that was deleted are nobody's business until it is restored.</summary>
    public static Task<Role?> LiveRoleAsync(IIdentityDb db, long roleId, CancellationToken cancellationToken) =>
        db.Roles.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == roleId, cancellationToken);

    /// <summary>The refusal for a role the caller does not hold everything of: the one an access page gives for the same thing.</summary>
    public static Error RoleExceedsYourPermissions { get; } = Error.Forbidden(
        AccessPlanner.RoleExceedsYourPermissions,
        "You cannot give or take away a role that grants something you do not hold yourself.");

    /// <summary>Whether the caller holds every permission the role grants (see <see cref="RoleAssignability"/>).</summary>
    public static async Task<bool> CanGiveAsync(IIdentityDb db, ICallerSecurity caller, Role role, CancellationToken cancellationToken)
    {
        var catalog = await RoleGrantReader.CatalogAsync(db, cancellationToken);
        var grants = (await RoleGrantReader.ForRolesAsync(db, [role.Id], cancellationToken)).Single();
        return RoleAssignability.CanAssign(catalog, grants, caller.Snapshot);
    }
}

/// <summary>
/// The people who hold a role, a page at a time. Sort by <c>username</c>, <c>displayName</c> or <c>isActive</c> (the default is the display name); search looks for the
/// text in the username, the display name and the email address, whatever its case; <c>status</c> is all, active, inactive or deleted, as in the list of people.
/// </summary>
public sealed record ListRoleMembersQuery(long RoleId, PageRequest Page, string? Status = null) : IQuery<PagedResult<RoleMember>>;

internal sealed class ListRoleMembersQueryValidator : AbstractValidator<ListRoleMembersQuery>
{
    public ListRoleMembersQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}

internal sealed class ListRoleMembersHandler(IIdentityDb db) : IHandler<ListRoleMembersQuery, PagedResult<RoleMember>>
{
    private static readonly SortMap<User> Sorting = new SortMap<User>("displayName", user => user.Id)
        .Add("username", user => user.Username)
        .Add("displayName", user => user.DisplayName)
        .Add("isActive", user => user.IsActive);

    // The database lowers the column (lower()), not the runtime: no culture is involved, which is what the analyzers ask about.
#pragma warning disable CA1304, CA1311
    private static Expression<Func<User, bool>> Matches(string pattern) => user =>
        EF.Functions.Like(user.Username.ToLower(), pattern, ListSearch.LikeEscape)
        || EF.Functions.Like(user.DisplayName.ToLower(), pattern, ListSearch.LikeEscape)
        || (user.Email != null && EF.Functions.Like(user.Email.ToLower(), pattern, ListSearch.LikeEscape));
#pragma warning restore CA1304, CA1311

    public async Task<Result<PagedResult<RoleMember>>> HandleAsync(ListRoleMembersQuery request, CancellationToken cancellationToken)
    {
        // A role that was deleted can still be looked at, as its record can.
        if (!await db.Roles.IncludeDeleted().AnyAsync(role => role.Id == request.RoleId, cancellationToken))
        {
            return RoleErrors.NotFound;
        }

        var status = ListStatuses.Of(request.Status);
        var users = status == ListStatus.Deleted ? db.Users.OnlyDeleted() : db.Users.AsQueryable();
        users = users.AsNoTracking().Where(user => user.Id != SystemIdentity.SystemUserId);

        users = status switch
        {
            ListStatus.Active => users.Where(user => user.IsActive),
            ListStatus.Inactive => users.Where(user => !user.IsActive),
            _ => users,
        };

        var roleId = request.RoleId;
        users = users.Where(user => db.UserRoles.Any(assignment => assignment.UserId == user.Id && assignment.RoleId == roleId && !assignment.IsDeleted));

        if (ListSearch.Term(request.Page.Search) is { } term)
        {
            users = users.Where(Matches(ListSearch.ContainsPattern(term)));
        }

        var total = await users.LongCountAsync(cancellationToken);
        var rows = await Sorting.Apply(users, request.Page.SortBy, request.Page.SortDirection)
            .Skip(request.Page.Skip)
            .Take(request.Page.NormalizedPageSize)
            .Select(user => new RoleMember(user.Id, user.Username, user.DisplayName, user.IsActive))
            .ToListAsync(cancellationToken);

        return PagedResult.Create<RoleMember>(rows, request.Page, total);
    }
}

/// <summary>
/// Gives a person a role. The rules are those of the person's access page: the role must be one the caller holds everything of (403
/// <c>access.role_exceeds_your_permissions</c>), and the person must be inside the caller's scope (403 <c>user.outside_your_scope</c>). Giving a role the person already
/// has changes nothing and is not an error. A change moves the person's version, as it does on their access page, and is one <c>ChangeUserRole</c> entry against them.
/// </summary>
public sealed record AddRoleMemberCommand(long RoleId, long? UserId) : ICommand<RoleMember>;

internal sealed class AddRoleMemberCommandValidator : AbstractValidator<AddRoleMemberCommand>
{
    public AddRoleMemberCommandValidator() => RuleFor(command => command.UserId).NotNull().WithMessage("Choose the person.");
}

internal sealed class AddRoleMemberHandler(IIdentityDb db, UserSafeguards safeguards, ICallerSecurity caller) : IHandler<AddRoleMemberCommand, RoleMember>
{
    public async Task<Result<RoleMember>> HandleAsync(AddRoleMemberCommand command, CancellationToken cancellationToken)
    {
        var role = await RoleMemberReads.LiveRoleAsync(db, command.RoleId, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound;
        }

        var loaded = await safeguards.LoadForChangeAsync(command.UserId!.Value, includeDeleted: false, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var user = loaded.Value;
        if (!await RoleMemberReads.CanGiveAsync(db, caller, role, cancellationToken))
        {
            return RoleMemberReads.RoleExceedsYourPermissions;
        }

        var held = await db.UserRoles.Where(assignment => assignment.UserId == user.Id).ToListAsync(cancellationToken);
        if (held.Any(assignment => assignment.RoleId == role.Id))
        {
            return RoleMemberReads.Of(user);
        }

        var roles = await db.Roles.AsNoTracking().Select(other => new { other.Id, other.Code, other.Name }).ToDictionaryAsync(other => other.Id, other => (other.Code, other.Name), cancellationToken);
        var before = held.Select(assignment => assignment.RoleId).Where(roles.ContainsKey).ToList();

        db.UserRoles.Add(UserRole.Create(user.Id, role.Id));
        UserRoleRecords.Record(user, roles, [role.Id], [], before, [.. before, role.Id]);

        // The person's own record is written: that is what moves their version, so an access page read before this cannot be saved over it.
        db.Entry(user).Property(candidate => candidate.DefaultCompanyId).IsModified = true;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            // Somebody gave the same role at the same moment: the person has it, which is what was asked. (This save is not kept; theirs is.)
            return RoleMemberReads.Of(user);
        }

        return RoleMemberReads.Of(user);
    }
}

/// <summary>
/// Takes a role away from a person, under the same rules as giving it, and one more: the last active System Administrator cannot lose the role (409
/// <c>user.last_administrator</c>). Taking away a role the person does not have changes nothing and is not an error.
/// </summary>
public sealed record RemoveRoleMemberCommand(long RoleId, long UserId) : ICommand<Unit>;

internal sealed class RemoveRoleMemberHandler(IIdentityDb db, UserSafeguards safeguards, ICallerSecurity caller) : IHandler<RemoveRoleMemberCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RemoveRoleMemberCommand command, CancellationToken cancellationToken)
    {
        var role = await RoleMemberReads.LiveRoleAsync(db, command.RoleId, cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound;
        }

        var loaded = await safeguards.LoadForChangeAsync(command.UserId, includeDeleted: false, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var user = loaded.Value;
        if (!await RoleMemberReads.CanGiveAsync(db, caller, role, cancellationToken))
        {
            return RoleMemberReads.RoleExceedsYourPermissions;
        }

        var held = await db.UserRoles.Where(assignment => assignment.UserId == user.Id).ToListAsync(cancellationToken);
        var assignment = held.FirstOrDefault(candidate => candidate.RoleId == role.Id);
        if (assignment is null)
        {
            return Unit.Value;
        }

        if (role.Code == SystemRoles.SystemAdministrator && await safeguards.IsLastActiveAdministratorAsync(user.Id, cancellationToken))
        {
            return UserErrors.LastAdministrator;
        }

        var roles = await db.Roles.AsNoTracking().Select(other => new { other.Id, other.Code, other.Name }).ToDictionaryAsync(other => other.Id, other => (other.Code, other.Name), cancellationToken);
        var before = held.Select(candidate => candidate.RoleId).Where(roles.ContainsKey).ToList();

        db.UserRoles.Remove(assignment);
        UserRoleRecords.Record(user, roles, [], [role.Id], before, before.Where(id => id != role.Id));
        db.Entry(user).Property(candidate => candidate.DefaultCompanyId).IsModified = true;

        await db.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
