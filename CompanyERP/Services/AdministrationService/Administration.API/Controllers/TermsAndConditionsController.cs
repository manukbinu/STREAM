using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>The terms and conditions of the working company (<c>/api/v1/operations/terms-and-conditions</c>). Every call needs <c>X-Company-Id</c>; adding one also needs a branch.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/terms-and-conditions")]
public sealed class TermsAndConditionsController(
    IHandler<ListTermsListQuery, PagedResult<TermsDetail>> list,
    IHandler<ListTermsOptionsQuery, IReadOnlyList<TermsOption>> options,
    IHandler<GetTermsQuery, TermsDetail> get,
    IHandler<CreateTermsCommand, TermsDetail> create,
    IHandler<UpdateTermsCommand, TermsDetail> update,
    IHandler<SetTermsActiveCommand, TermsDetail> setActive,
    IHandler<DeleteTermsCommand, Unit> delete,
    IHandler<RestoreTermsCommand, TermsDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListTermsListQuery(request.ToPage(), request.Status), cancellationToken));

    /// <summary>The active ones, for a dropdown. Whoever fills in a form needs them, whatever they may do with the list.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options([FromQuery(Name = "for")] string? audience, CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListTermsOptionsQuery(audience), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetTermsQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [RequireBranch]
    [HasPermission(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Create)]
    public async Task<IActionResult> Create([FromBody] TermsInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateTermsCommand(input), cancellationToken),
            created => CreatedAtAction(nameof(GetById), new { id = created.Id }, created));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateTermsInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateTermsCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetTermsActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetTermsActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteTermsCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreTermsCommand(id), cancellationToken));
}
