using System.Text.Json;
using Asp.Versioning;
using CompanyERP.Administration.Application.Themes;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The form of a theme. <c>scope</c> is <c>personal</c> (the default) or <c>organization</c>; <c>values</c> holds the colours, the mode, the depth and the effects level, key to value;
/// <c>version</c> is the one the theme was read at (a save needs it).
/// </summary>
public sealed record ThemeBody(string? Name, string? Scope, Dictionary<string, JsonElement?>? Values, uint? Version);

/// <summary>
/// The themes (<c>/api/v1/settings/themes</c>): a person's own and the organization's. Any signed-in person keeps their own; nobody reads or changes another person's (it is a 404).
/// The organization's themes are for everybody to read and apply, and for a person who may change the organization's defaults to save, change and delete (the handler asks: whether
/// a theme needs that permission depends on whose it is, which an attribute cannot say). They belong to the person and the organization, not to a company: the working-context
/// headers are not looked at. A deleted theme is read under <c>deleted</c>, and brought back, by whoever could delete it.
/// </summary>
[ApiVersion("1.0")]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/settings/themes")]
public sealed class ThemesController(
    IHandler<ListThemesQuery, IReadOnlyList<ThemeView>> list,
    IHandler<GetThemeQuery, ThemeView> get,
    IHandler<CreateThemeCommand, ThemeView> create,
    IHandler<UpdateThemeCommand, ThemeView> update,
    IHandler<DeleteThemeCommand, Unit> delete,
    IHandler<ListDeletedThemesQuery, PagedResult<DeletedThemeSummary>> listDeleted,
    IHandler<GetDeletedThemeQuery, DeletedThemeDetail> getDeleted,
    IHandler<RestoreThemeCommand, ThemeView> restore) : ErpControllerBase
{
    /// <summary>The person's own themes, then the organization's, each by name: <c>[{ id, name, scope, values, version }]</c>.</summary>
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListThemesQuery(), cancellationToken));

    [HttpGet("{id:long}")]
    [Authorize]
    public async Task<IActionResult> GetById(long id, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetThemeQuery(id), cancellationToken));

    /// <summary>Saves a new theme. Answers 201 with the theme and where to find it.</summary>
    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Create([FromBody] ThemeBody body, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateThemeCommand(body.Name, body.Scope, body.Values), cancellationToken),
            theme => CreatedAtAction(nameof(GetById), new { id = theme.Id }, theme));

    /// <summary>Saves the form over the theme. The version it was read at must still be the current one, or the answer is 409.</summary>
    [HttpPut("{id:long}")]
    [Authorize]
    public async Task<IActionResult> Update(long id, [FromBody] ThemeBody body, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateThemeCommand(id, body.Version, body.Name, body.Scope, body.Values), cancellationToken));

    [HttpDelete("{id:long}")]
    [Authorize]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteThemeCommand(id), cancellationToken), _ => NoContent());

    /// <summary>A page of the deleted themes the person may bring back, by name, optionally narrowed by <c>search</c>.</summary>
    [HttpGet("deleted")]
    [Authorize]
    public async Task<IActionResult> ListDeleted([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await listDeleted.HandleAsync(new ListDeletedThemesQuery(request.ToPage()), cancellationToken));

    [HttpGet("deleted/{id:long}")]
    [Authorize]
    public async Task<IActionResult> GetDeleted(long id, CancellationToken cancellationToken) =>
        FromResult(await getDeleted.HandleAsync(new GetDeletedThemeQuery(id), cancellationToken));

    /// <summary>Brings a deleted theme back. Asking again is not an error.</summary>
    [HttpPost("{id:long}/restore")]
    [Authorize]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreThemeCommand(id), cancellationToken));
}
