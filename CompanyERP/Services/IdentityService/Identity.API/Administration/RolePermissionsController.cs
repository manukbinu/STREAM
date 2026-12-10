using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Identity.Application.Roles;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Administration;

/// <summary>
/// What a role grants, and who holds it (<c>/api/v1/administration/roles/{id}/permissions</c> and <c>/users</c>). The permissions are a page of their own, so they can be given
/// to fewer people than the right to edit a role's name; who holds a role is managed with the same permission as a person's access. Roles are global.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/roles/{id:long}")]
public sealed class RolePermissionsController(
    IHandler<GetRolePermissionsQuery, RolePermissions> get,
    IHandler<SaveRolePermissionsCommand, RolePermissions> save,
    IHandler<ListRoleMembersQuery, PagedResult<RoleMember>> list,
    IHandler<AddRoleMemberCommand, RoleMember> add,
    IHandler<RemoveRoleMemberCommand, Unit> remove) : ErpControllerBase
{
    /// <summary>The grants of a role the screen can manage, in the order of the menu, and the version of the role they were read at.</summary>
    [HttpGet("permissions")]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Permissions.View)]
    public async Task<IActionResult> GetPermissions(long id, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetRolePermissionsQuery(id), cancellationToken));

    /// <summary>
    /// Replaces what the role grants, in one transaction, and answers with it as it now is. Nobody gives what they do not hold (403 <c>permissions.exceeds_yours</c>) or edits a
    /// role that grants more than they hold (403 <c>role.exceeds_your_permissions</c>); the System Administrator role cannot be changed (409 <c>role.system_immutable</c>); a
    /// grant must name a node of the catalog and an action that means something there (422). The version it was read at must still be the current one, or the answer is 409.
    /// </summary>
    [HttpPut("permissions")]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Permissions.Edit)]
    public async Task<IActionResult> SavePermissions(long id, [FromBody] SaveRolePermissionsRequest request, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SaveRolePermissionsCommand(id, request.Version, request.Grants), cancellationToken));

    /// <summary>The people who hold the role, a page at a time. See <see cref="ListRequest"/> for the query string.</summary>
    [HttpGet("users")]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Role.View)]
    public async Task<IActionResult> ListUsers(long id, [FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListRoleMembersQuery(id, request.ToPage(), request.Status), cancellationToken));

    /// <summary>Gives a person the role. The role must be one the caller holds everything of, and the person must be inside the caller's scope. Safe to repeat.</summary>
    [HttpPost("users")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.Access.Edit)]
    public async Task<IActionResult> AddUser(long id, [FromBody] AddRoleMemberRequest request, CancellationToken cancellationToken) =>
        FromResult(await add.HandleAsync(new AddRoleMemberCommand(id, request.UserId), cancellationToken));

    /// <summary>Takes the role away from a person, under the same rules, and not from the last active System Administrator. Safe to repeat. Answers 204.</summary>
    [HttpDelete("users/{userId:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.Access.Edit)]
    public async Task<IActionResult> RemoveUser(long id, long userId, CancellationToken cancellationToken) =>
        FromResult(await remove.HandleAsync(new RemoveRoleMemberCommand(id, userId), cancellationToken), _ => NoContent());
}
