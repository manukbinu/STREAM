using CompanyERP.Common.Application.Messaging;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Security;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Navigation;

/// <summary>The menu of the signed-in user: the catalog's modules, sections, menus and pages, cut down to what they may open.</summary>
public sealed record GetMyNavigationQuery : IQuery<MyNavigation>;

internal sealed class GetMyNavigationHandler(SecuritySnapshotBuilder snapshots, IIdentityDb db, ICurrentUser currentUser)
    : IHandler<GetMyNavigationQuery, MyNavigation>
{
    public async Task<Result<MyNavigation>> HandleAsync(GetMyNavigationQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        // The same snapshot every service enforces: what the menu shows is what the endpoints will allow, and its version is the one in X-Authz-Version.
        var snapshot = await snapshots.BuildAsync(userId, cancellationToken);
        if (snapshot is null)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        var nodes = await db.PermissionNodes.AsNoTracking()
            .Select(node => new NavigationNodeInfo(node.Id, node.ParentId, node.Type, node.Code, node.Name, node.Icon, node.Route, node.SortOrder, node.IsActive, node.IsPersonal))
            .ToListAsync(cancellationToken);

        // A module with no page yet has no permission in the snapshot, so who may see it is asked about the module itself.
        var emptyModules = snapshot.IsActive
            ? await snapshots.ViewableAsync(userId, [.. NavigationBuilder.ModulesNotYetDefined(nodes).Select(module => module.Id)], cancellationToken)
            : [];

        return new MyNavigation(snapshot.Version, [NavigationBuilder.Dashboard, .. NavigationBuilder.Build(nodes, [.. snapshot.Permissions, .. emptyModules])]);
    }
}
