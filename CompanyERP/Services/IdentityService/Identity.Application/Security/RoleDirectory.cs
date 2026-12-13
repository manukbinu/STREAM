using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Security;

/// <summary>The roles that are switched on, for the services that address work to a role (internal endpoint). Their names are all that leaves Identity: never what a role grants, nor who holds it.</summary>
public sealed record ListRoleOptionsQuery : IQuery<IReadOnlyList<RoleOption>>;

internal sealed class ListRoleOptionsHandler(IIdentityDb db) : IHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOption>>
{
    public async Task<Result<IReadOnlyList<RoleOption>>> HandleAsync(ListRoleOptionsQuery request, CancellationToken cancellationToken) =>
        await db.Roles.AsNoTracking()
            .Where(role => role.IsActive)
            .OrderBy(role => role.Name).ThenBy(role => role.Id)
            .Select(role => new RoleOption(role.Id, role.Code, role.Name))
            .ToListAsync(cancellationToken);
}
