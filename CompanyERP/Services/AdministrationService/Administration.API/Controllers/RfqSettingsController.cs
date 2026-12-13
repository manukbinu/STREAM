using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>What the working company has chosen about its RFQs (<c>/api/v1/operations/rfq-settings</c>): the role whose members approve them.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/rfq-settings")]
public sealed class RfqSettingsController(
    IHandler<GetRfqSettingsQuery, RfqSettingsDetail> get,
    IHandler<ListApproverRolesQuery, IReadOnlyList<RoleOption>> roles,
    IHandler<SaveRfqSettingsCommand, RfqSettingsDetail> save) : ErpControllerBase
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
}
