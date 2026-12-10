using System.Text.Json;
using Asp.Versioning;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The body of a save: the person's whole set of choices, preference key to value. A value of <c>null</c> says "no explicit value" for that key.
/// </summary>
public sealed record SavePreferencesRequest(Dictionary<string, JsonElement?>? Settings);

/// <summary>
/// The signed-in user's own appearance choices (the mode, density, effects level, colours, depth, type, bars, sidebar and layout: see the settings registry). Any signed-in person may keep their own and nobody
/// else's: there is no permission to ask for, and no way to name another user, because whose they are comes from the access token. They belong to the
/// person, not to a company, so the working-context headers are not looked at (a person with no company, or a stale one, can still change their theme).
/// </summary>
[ApiVersion("1.0")]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/settings/preferences")]
public sealed class PreferencesController(
    IHandler<GetMyPreferencesQuery, MyPreferences> get,
    IHandler<SaveMyPreferencesCommand, MyPreferences> save,
    IHandler<ResetMyPreferencesCommand, Unit> reset) : ErpControllerBase
{
    /// <summary>Only what the user has chosen; <c>{ "settings": {} }</c> when nothing is.</summary>
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetMyPreferencesQuery(), cancellationToken));

    /// <summary>
    /// Replaces the whole set. Answers with the set as stored (values normalised, nulls left out). Sending the same body again changes nothing. A setting the organization has locked cannot be
    /// chosen: a set that holds a value for one is a 400 with the code <c>settings.locked</c> and a field error under <c>settings.&lt;key&gt;</c> for each, and nothing is changed.
    /// </summary>
    [HttpPut]
    [Authorize]
    public async Task<IActionResult> Put([FromBody] SavePreferencesRequest request, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SaveMyPreferencesCommand(request.Settings), cancellationToken));

    /// <summary>Forgets every choice, so the defaults apply again. Safe to repeat.</summary>
    [HttpDelete]
    [Authorize]
    public async Task<IActionResult> Delete(CancellationToken cancellationToken) =>
        FromResult(await reset.HandleAsync(new ResetMyPreferencesCommand(), cancellationToken), _ => NoContent());
}
