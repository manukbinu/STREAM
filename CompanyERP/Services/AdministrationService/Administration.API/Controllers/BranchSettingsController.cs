using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>Which Operations lists the working company keeps branch-wise (<c>/api/v1/operations/branch-settings</c>).</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/branch-settings")]
public sealed class BranchSettingsController(
    IHandler<GetBranchSettingsQuery, BranchSettings> get,
    IHandler<SaveBranchSettingsCommand, BranchSettings> save) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Settings.BranchSettings.Branches.View)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetBranchSettingsQuery(), cancellationToken));

    [HttpPut]
    [HasPermission(PermissionCodes.Operations.Settings.BranchSettings.Branches.Edit)]
    public async Task<IActionResult> Save([FromBody] SaveBranchSettingsInput input, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SaveBranchSettingsCommand(input), cancellationToken));
}
