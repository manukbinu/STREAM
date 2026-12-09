using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Users;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Administration;

/// <summary>
/// The people of the system (<c>/api/v1/administration/users</c>). Users are global: no company header is needed or read, and the list shows everyone. Whom a caller may
/// change is a separate rule from what they may do: somebody without every company cannot touch a person who has access to something they have not (403
/// <c>user.outside_your_scope</c>). The platform's own identity is never listed.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/users")]
public sealed class UsersController(
    IHandler<ListUsersQuery, PagedResult<UserSummary>> list,
    IHandler<GetUserQuery, UserDetail> get,
    IHandler<CreateUserCommand, UserDetail> create,
    IHandler<UpdateUserCommand, UserDetail> update,
    IHandler<ActivateUserCommand, UserDetail> activate,
    IHandler<DeactivateUserCommand, UserDetail> deactivate,
    IHandler<ResetUserPasswordCommand, UserDetail> reset,
    IHandler<DeleteUserCommand, Unit> delete,
    IHandler<RestoreUserCommand, UserDetail> restore,
    IHandler<GetUserAccessQuery, UserAccess> getAccess,
    IHandler<SaveUserAccessCommand, UserAccess> saveAccess) : ErpControllerBase
{
    /// <summary>A page of people. See <see cref="UserListRequest"/> for the query string.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.Administration.Basic.Users.User.View)]
    public async Task<IActionResult> List([FromQuery] UserListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListUsersQuery(request.Standard.ToPage(), request.Status, request.RoleId), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.User.View)]
    public async Task<IActionResult> GetById(long id, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetUserQuery(id), cancellationToken));

    /// <summary>
    /// Makes a person with no role and no company, who must choose their own password at the first sign-in. Answers 201 with the person and where to find them.
    /// The password must satisfy the password policy (400 on <c>password</c>); a username or email address that is taken is a 409.
    /// </summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Administration.Basic.Users.User.Create)]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest request, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateUserCommand(request.Username, request.DisplayName, request.Email, request.Password), cancellationToken),
            user => CreatedAtAction(nameof(GetById), new { id = user.Id }, user));

    /// <summary>Saves the name and email address. The version it was read at must still be the current one, or the answer is 409.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.User.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateUserRequest request, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateUserCommand(id, request.DisplayName, request.Email, request.Version), cancellationToken));

    /// <summary>Switches the person on. Safe to repeat.</summary>
    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.User.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await activate.HandleAsync(new ActivateUserCommand(id), cancellationToken));

    /// <summary>Switches the person off and ends every session they have. Not for yourself, and not for the last System Administrator. Safe to repeat.</summary>
    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.User.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await deactivate.HandleAsync(new DeactivateUserCommand(id), cancellationToken));

    /// <summary>
    /// Sets the person's password: they must choose their own at the next sign-in, any lockout ends and every session they have ends. Not for yourself (use change
    /// password). The password is never returned or logged.
    /// </summary>
    [HttpPost("{id:long}/reset-password")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.User.Edit)]
    public async Task<IActionResult> ResetPassword(long id, [FromBody] ResetPasswordRequest request, CancellationToken cancellationToken) =>
        FromResult(await reset.HandleAsync(new ResetUserPasswordCommand(id, request.NewPassword), cancellationToken));

    /// <summary>Deletes the person (they can be restored) and ends every session they have. Not for yourself, and not for the last System Administrator. Answers 204.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.User.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteUserCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted person back, unless somebody has taken their username or email address. Safe to repeat.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.User.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreUserCommand(id), cancellationToken));

    /// <summary>The access page: the person's roles, companies, branches and defaults, and which of them the caller may change. Carries the version a save must send back.</summary>
    [HttpGet("{id:long}/access")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.Access.View)]
    public async Task<IActionResult> GetAccess(long id, CancellationToken cancellationToken) =>
        FromResult(await getAccess.HandleAsync(new GetUserAccessQuery(id), cancellationToken));

    /// <summary>
    /// Saves the access page in one transaction and answers with it as it now is. Only what the caller may give is changed: a role they hold every permission of, a company
    /// or branch they have themselves; anything else must be sent exactly as it is (403 otherwise). The version it was read at must still be the current one, or the answer is 409.
    /// </summary>
    [HttpPut("{id:long}/access")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.Access.Edit)]
    public async Task<IActionResult> SaveAccess(long id, [FromBody] SaveUserAccessRequest request, CancellationToken cancellationToken) =>
        FromResult(
            await saveAccess.HandleAsync(
                new SaveUserAccessCommand(id, request.Version, request.RoleIds, request.Companies, request.DefaultCompanyId, request.DefaultBranchId),
                cancellationToken));
}
