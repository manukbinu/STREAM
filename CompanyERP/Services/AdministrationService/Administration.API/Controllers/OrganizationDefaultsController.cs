using System.Text.Json;
using Asp.Versioning;
using CompanyERP.Administration.Application.Appearance;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>What an administrator says about one setting: its default value (text, or null) and whether people may change it.</summary>
public sealed record PolicyBody(JsonElement? Value, bool? Locked);

/// <summary>The body of a save: everything the organization says about its settings, setting key to what is said about it.</summary>
public sealed record SaveOrganizationDefaultsRequest(Dictionary<string, PolicyBody?>? Settings);

/// <summary>
/// What the organization says about the appearance (<c>/api/v1/settings/organization-defaults</c>): for each setting it says something about, a default and whether people may change
/// it. For the whole organization, not for a company: the working-context headers are not looked at.
/// </summary>
[ApiVersion("1.0")]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/settings/organization-defaults")]
public sealed class OrganizationDefaultsController(
    IHandler<GetOrganizationDefaultsQuery, OrganizationDefaults> get,
    IHandler<SaveOrganizationDefaultsCommand, OrganizationDefaults> save) : ErpControllerBase
{
    /// <summary><c>{ settings: { key: { value, locked } } }</c>: only the settings the organization says something about.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.Settings.OrganizationDefaults.View)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetOrganizationDefaultsQuery(), cancellationToken));

    /// <summary>
    /// Replaces everything the organization says about its settings. A setting left out is no longer said anything about. An unknown setting or a value the registry does not accept is a
    /// 400 with a field error under <c>settings.&lt;key&gt;</c>. Answers with what is stored. Sending the same body again changes nothing.
    /// </summary>
    [HttpPut]
    [HasPermission(PermissionCodes.Settings.OrganizationDefaults.Edit)]
    public async Task<IActionResult> Put([FromBody] SaveOrganizationDefaultsRequest request, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(
            new SaveOrganizationDefaultsCommand(request.Settings?.ToDictionary(
                pair => pair.Key,
                pair => pair.Value is null ? null : new PolicyInput(pair.Value.Value, pair.Value.Locked ?? false),
                StringComparer.Ordinal)),
            cancellationToken));
}
