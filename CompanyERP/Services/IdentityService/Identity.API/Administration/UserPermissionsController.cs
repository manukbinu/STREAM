using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Permissions;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Administration;

/// <summary>
/// A person's direct permissions and what they all add up to (<c>/api/v1/administration/users/{id}/permissions</c> and <c>/effective-permissions</c>). Part of a person's
/// access, so the permission is the one that guards the access page. Users are global: no company header is needed or read.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/users/{id:long}")]
public sealed class UserPermissionsController(
    IHandler<GetUserRulesQuery, UserRules> get,
    IHandler<SaveUserRuleCommand, UserRules> save,
    IHandler<RemoveUserRuleCommand, UserRules> remove,
    IHandler<GetUserEffectivePermissionsQuery, IReadOnlyList<EffectivePermissionRow>> effective) : ErpControllerBase
{
    /// <summary>The permissions the person was given or refused directly, apart from their roles, and the version of the person.</summary>
    [HttpGet("permissions")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.Access.View)]
    public async Task<IActionResult> GetRules(long id, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetUserRulesQuery(id), cancellationToken));

    /// <summary>
    /// Gives the person a permission directly, or takes one from them, replacing the rule they had for that node and action, and answers with their rules as they now are.
    /// A denial needs a reason. Nobody gives what they do not hold (403), forbids themselves the means to manage access (409), or leaves nobody able to administer (409);
    /// a person outside the caller's scope cannot be changed (403).
    /// </summary>
    [HttpPost("permissions")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.Access.Edit)]
    public async Task<IActionResult> SaveRule(long id, [FromBody] SaveUserRuleRequest request, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SaveUserRuleCommand(id, request.Node, request.Action, request.Effect, request.Reason), cancellationToken));

    /// <summary>Lifts a rule the person was given, and answers with their rules as they now are. Lifting a denial gives back what it took, so the caller must hold that too.</summary>
    [HttpDelete("permissions/{ruleId:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.Access.Edit)]
    public async Task<IActionResult> RemoveRule(long id, long ruleId, CancellationToken cancellationToken) =>
        FromResult(await remove.HandleAsync(new RemoveUserRuleCommand(id, ruleId), cancellationToken));

    /// <summary>
    /// What the person may do on every page of the catalog that is switched on, one row for each page and action, with what decides it. Exactly what is enforced: the same
    /// decision their security snapshot is made from.
    /// </summary>
    [HttpGet("effective-permissions")]
    [HasPermission(PermissionCodes.Administration.Basic.Users.Access.View)]
    public async Task<IActionResult> GetEffective(long id, CancellationToken cancellationToken) =>
        FromResult(await effective.HandleAsync(new GetUserEffectivePermissionsQuery(id), cancellationToken));
}
