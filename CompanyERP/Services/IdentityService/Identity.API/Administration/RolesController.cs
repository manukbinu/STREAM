using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Roles;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Administration;

/// <summary>
/// The roles (<c>/api/v1/administration/roles</c>). Roles are global. What a role grants is set on the permission screens of Stage 6; here a role is named, described,
/// switched on or off, deleted and restored. A system role cannot be changed.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/roles")]
public sealed class RolesController(
    IHandler<ListRolesQuery, PagedResult<RoleSummary>> list,
    IHandler<GetRoleQuery, RoleDetail> get,
    IHandler<CreateRoleCommand, RoleDetail> create,
    IHandler<UpdateRoleCommand, RoleDetail> update,
    IHandler<ActivateRoleCommand, RoleDetail> activate,
    IHandler<DeactivateRoleCommand, RoleDetail> deactivate,
    IHandler<DeleteRoleCommand, Unit> delete,
    IHandler<RestoreRoleCommand, RoleDetail> restore) : ErpControllerBase
{
    /// <summary>A page of roles. See <see cref="ListRequest"/> for the query string.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Role.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListRolesQuery(request.ToPage(), request.Status), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Role.View)]
    public async Task<IActionResult> GetById(long id, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetRoleQuery(id), cancellationToken));

    /// <summary>Makes a role. Answers 201 with the role and where to find it.</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Role.Create)]
    public async Task<IActionResult> Create([FromBody] CreateRoleRequest request, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateRoleCommand(request.Code, request.Name, request.Description), cancellationToken),
            role => CreatedAtAction(nameof(GetById), new { id = role.Id }, role));

    /// <summary>Saves the name and description (the code never changes). The version it was read at must still be the current one, or the answer is 409.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Role.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateRoleRequest request, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateRoleCommand(id, request.Name, request.Description, request.Version), cancellationToken));

    /// <summary>Switches the role on. Safe to repeat.</summary>
    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Role.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await activate.HandleAsync(new ActivateRoleCommand(id), cancellationToken));

    /// <summary>Switches the role off: everyone who holds it stops getting what it grants. Safe to repeat.</summary>
    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Role.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await deactivate.HandleAsync(new DeactivateRoleCommand(id), cancellationToken));

    /// <summary>Deletes the role (it can be restored), unless somebody still holds it. Answers 204.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Role.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteRoleCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted role back, unless another role has taken its code. Safe to repeat.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Administration.Basic.Roles.Role.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreRoleCommand(id), cancellationToken));
}
