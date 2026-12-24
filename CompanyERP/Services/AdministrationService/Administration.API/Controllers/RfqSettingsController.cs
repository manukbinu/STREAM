using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// What the working company has chosen about its RFQs (<c>/api/v1/operations/rfq-settings</c>): the role whose members approve them, the words of the mail to suppliers, the roles that are told when a
/// supplier's quotation arrives, and the role whose members approve cost sheets; and how the reading of the mailbox that suppliers answer to stands, which is the organization's and the same in every company.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/rfq-settings")]
public sealed class RfqSettingsController(
    IHandler<GetRfqSettingsQuery, RfqSettingsDetail> get,
    IHandler<ListApproverRolesQuery, IReadOnlyList<RoleOption>> roles,
    IHandler<SaveRfqSettingsCommand, RfqSettingsDetail> save,
    IHandler<GetSupplierReplyStatusQuery, SupplierReplyStatus> replies,
    IHandler<CheckSupplierRepliesCommand, SupplierReplyStatus> check,
    IHandler<ForgetUnfiledRepliesCommand, SupplierReplyStatus> forget) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Settings.RfqSettings.Rfqs.View)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetRfqSettingsQuery(), cancellationToken));

    /// <summary>The roles that can be chosen: those that are switched on, by name.</summary>
    [HttpGet("roles")]
    [HasPermission(PermissionCodes.Operations.Settings.RfqSettings.Rfqs.View)]
    public async Task<IActionResult> Roles(CancellationToken cancellationToken) =>
        FromResult(await roles.HandleAsync(new ListApproverRolesQuery(), cancellationToken));

    [HttpPut]
    [HasPermission(PermissionCodes.Operations.Settings.RfqSettings.Rfqs.Edit)]
    public async Task<IActionResult> Save([FromBody] SaveRfqSettingsInput input, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SaveRfqSettingsCommand(input), cancellationToken));

    /// <summary>When the mailbox was last read, what is wrong if it cannot be, and how many mails could not be filed.</summary>
    [HttpGet("mailbox")]
    [HasPermission(PermissionCodes.Operations.Settings.RfqSettings.Rfqs.View)]
    public async Task<IActionResult> Mailbox(CancellationToken cancellationToken) =>
        FromResult(await replies.HandleAsync(new GetSupplierReplyStatusQuery(), cancellationToken));

    /// <summary>Has the mailbox read now instead of in a few minutes, and answers how it stands then.</summary>
    [HttpPost("mailbox/check")]
    [HasPermission(PermissionCodes.Operations.Settings.RfqSettings.Rfqs.Edit)]
    public async Task<IActionResult> Check(CancellationToken cancellationToken) =>
        FromResult(await check.HandleAsync(new CheckSupplierRepliesCommand(), cancellationToken));

    /// <summary>Says that somebody has looked in the mailbox for the mails that could not be filed: the counting starts afresh.</summary>
    [HttpPost("mailbox/looked")]
    [HasPermission(PermissionCodes.Operations.Settings.RfqSettings.Rfqs.Edit)]
    public async Task<IActionResult> Looked(CancellationToken cancellationToken) =>
        FromResult(await forget.HandleAsync(new ForgetUnfiledRepliesCommand(), cancellationToken));
}
