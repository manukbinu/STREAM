using System.Linq.Expressions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Roles;

/// <summary>
/// The roles, a page at a time. Sort by <c>code</c>, <c>name</c>, <c>isActive</c>, <c>userCount</c>, <c>createdAt</c> or <c>deletedAt</c> (the screen opens by <c>createdAt</c> newest first,
/// docs/adr/0062; the default is the name; anything else sorts by
/// that too); search looks for the text in the code, the name and the description, whatever its case.
/// </summary>
public sealed record ListRolesQuery(PageRequest Page, string? Status = null) : IQuery<PagedResult<RoleSummary>>;

internal sealed class ListRolesQueryValidator : AbstractValidator<ListRolesQuery>
{
    public ListRolesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}

internal sealed class ListRolesHandler(IIdentityDb db) : IHandler<ListRolesQuery, PagedResult<RoleSummary>>
{
    // The database lowers the column (lower()), not the runtime: no culture is involved, which is what the analyzers ask about.
#pragma warning disable CA1304, CA1311
    private static Expression<Func<Role, bool>> Matches(string pattern) => role =>
        EF.Functions.Like(role.Code.ToLower(), pattern, ListSearch.LikeEscape)
        || EF.Functions.Like(role.Name.ToLower(), pattern, ListSearch.LikeEscape)
        || (role.Description != null && EF.Functions.Like(role.Description.ToLower(), pattern, ListSearch.LikeEscape));
#pragma warning restore CA1304, CA1311

    public async Task<Result<PagedResult<RoleSummary>>> HandleAsync(ListRolesQuery request, CancellationToken cancellationToken)
    {
        var sorting = new SortMap<Role>("name", role => role.Id)
            .Add("code", role => role.Code)
            .Add("name", role => role.Name)
            .Add("isActive", role => role.IsActive)
            .Add("userCount", role => (from assignment in db.UserRoles join user in db.Users on assignment.UserId equals user.Id where assignment.RoleId == role.Id && !assignment.IsDeleted && !user.IsDeleted select assignment.Id).Count())
            .Add("createdAt", role => role.CreatedAt)
            .Add("deletedAt", role => role.DeletedAt);

        var status = ListStatuses.Of(request.Status);
        var roles = status == ListStatus.Deleted ? db.Roles.OnlyDeleted() : db.Roles.AsQueryable();
        roles = roles.AsNoTracking();

        roles = status switch
        {
            ListStatus.Active => roles.Where(role => role.IsActive),
            ListStatus.Inactive => roles.Where(role => !role.IsActive),
            _ => roles,
        };

        if (ListSearch.Term(request.Page.Search) is { } term)
        {
            roles = roles.Where(Matches(ListSearch.ContainsPattern(term)));
        }

        var total = await roles.LongCountAsync(cancellationToken);
        var page = sorting.Apply(roles, request.Page.SortBy, request.Page.SortDirection).Skip(request.Page.Skip).Take(request.Page.NormalizedPageSize);
        var rows = await RoleReads.Rows(db, page).ToListAsync(cancellationToken);

        return PagedResult.Create<RoleSummary>([.. rows.Select(RoleReads.Summary)], request.Page, total);
    }
}

/// <summary>One role. A role that was deleted can still be read (the record shows that it was), so it can be looked at and restored.</summary>
public sealed record GetRoleQuery(long Id) : IQuery<RoleDetail>;

internal sealed class GetRoleHandler(IIdentityDb db) : IHandler<GetRoleQuery, RoleDetail>
{
    public async Task<Result<RoleDetail>> HandleAsync(GetRoleQuery request, CancellationToken cancellationToken)
    {
        var detail = await RoleReads.DetailAsync(db, request.Id, cancellationToken);
        return detail is null ? RoleErrors.NotFound : detail;
    }
}
