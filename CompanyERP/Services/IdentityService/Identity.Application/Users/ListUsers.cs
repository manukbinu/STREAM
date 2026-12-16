using System.Linq.Expressions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Users;

/// <summary>
/// The people, a page at a time. Sort by <c>username</c>, <c>displayName</c>, <c>email</c>, <c>lastLoginAt</c>, <c>isActive</c>, <c>createdAt</c> or <c>deletedAt</c> (the screen opens
/// by <c>createdAt</c> newest first, docs/adr/0062; the default is the display name; anything else sorts by that too); search looks for the text in the username, the display name and the email address, whatever its case.
/// The platform's own identity is never listed.
/// </summary>
public sealed record ListUsersQuery(PageRequest Page, string? Status = null, long? RoleId = null) : IQuery<PagedResult<UserSummary>>;

internal sealed class ListUsersQueryValidator : AbstractValidator<ListUsersQuery>
{
    public ListUsersQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}

internal sealed class ListUsersHandler(IIdentityDb db, TimeProvider time) : IHandler<ListUsersQuery, PagedResult<UserSummary>>
{
    private static readonly SortMap<User> Sorting = new SortMap<User>("displayName", user => user.Id)
        .Add("username", user => user.Username)
        .Add("displayName", user => user.DisplayName)
        .Add("email", user => user.Email)
        .Add("lastLoginAt", user => user.LastLoginAt)
        .Add("isActive", user => user.IsActive)
        .Add("createdAt", user => user.CreatedAt)
        .Add("deletedAt", user => user.DeletedAt);

    // The database lowers the column (lower()), not the runtime: no culture is involved, which is what the analyzers ask about.
#pragma warning disable CA1304, CA1311
    private static Expression<Func<User, bool>> Matches(string pattern) => user =>
        EF.Functions.Like(user.Username.ToLower(), pattern, ListSearch.LikeEscape)
        || EF.Functions.Like(user.DisplayName.ToLower(), pattern, ListSearch.LikeEscape)
        || (user.Email != null && EF.Functions.Like(user.Email.ToLower(), pattern, ListSearch.LikeEscape));
#pragma warning restore CA1304, CA1311

    public async Task<Result<PagedResult<UserSummary>>> HandleAsync(ListUsersQuery request, CancellationToken cancellationToken)
    {
        var status = ListStatuses.Of(request.Status);
        var users = status == ListStatus.Deleted ? db.Users.OnlyDeleted() : db.Users.AsQueryable();
        users = users.AsNoTracking().Where(user => user.Id != SystemIdentity.SystemUserId);

        users = status switch
        {
            ListStatus.Active => users.Where(user => user.IsActive),
            ListStatus.Inactive => users.Where(user => !user.IsActive),
            _ => users,
        };

        if (request.RoleId is { } roleId)
        {
            users = users.Where(user => db.UserRoles.Any(assignment => assignment.UserId == user.Id && assignment.RoleId == roleId && !assignment.IsDeleted));
        }

        if (ListSearch.Term(request.Page.Search) is { } term)
        {
            users = users.Where(Matches(ListSearch.ContainsPattern(term)));
        }

        var total = await users.LongCountAsync(cancellationToken);
        var page = Sorting.Apply(users, request.Page.SortBy, request.Page.SortDirection).Skip(request.Page.Skip).Take(request.Page.NormalizedPageSize);

        var rows = await UserReads.Rows(page, time.GetUtcNow()).ToListAsync(cancellationToken);
        var roles = await UserReads.RolesAsync(db, [.. rows.Select(row => row.Id)], cancellationToken);

        return PagedResult.Create<UserSummary>([.. rows.Select(row => UserReads.Summary(row, roles[row.Id]))], request.Page, total);
    }
}

/// <summary>One person. A person who was deleted can still be read (the record shows that they were), so they can be looked at and restored.</summary>
public sealed record GetUserQuery(long Id) : IQuery<UserDetail>;

internal sealed class GetUserHandler(IIdentityDb db, TimeProvider time) : IHandler<GetUserQuery, UserDetail>
{
    public async Task<Result<UserDetail>> HandleAsync(GetUserQuery request, CancellationToken cancellationToken)
    {
        var detail = await UserReads.DetailAsync(db, time, request.Id, cancellationToken);
        return detail is null ? UserErrors.NotFound : detail;
    }
}
