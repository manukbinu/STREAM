using Asp.Versioning;
using CompanyERP.Administration.Application.Branches;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The branches of the company the person is working in (<c>/api/v1/administration/branches</c>). Every call needs <c>X-Company-Id</c>, which the platform checks
/// against the person's scope before this runs; a branch belongs to that company and to no other, and nothing in a request can say otherwise. A person assigned to
/// some branches only sees those; one they may not see, or one of another company, is a 404.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/administration/branches")]
public sealed class BranchesController(
    IHandler<ListBranchesQuery, PagedResult<BranchSummary>> list,
    IHandler<GetBranchQuery, BranchDetail> get,
    IHandler<CreateBranchCommand, BranchDetail> create,
    IHandler<UpdateBranchCommand, BranchDetail> update,
    IHandler<SetBranchActiveCommand, BranchDetail> setActive,
    IHandler<DeleteBranchCommand, Unit> delete,
    IHandler<RestoreBranchCommand, BranchDetail> restore) : ErpControllerBase
{
    /// <summary>A page of branches. See <see cref="ListRequest"/> for the query string.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.Administration.Basic.Branches.Branch.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListBranchesQuery(request.ToPage(), request.Status), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Branches.Branch.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetBranchQuery(id, includeDeleted), cancellationToken));

    /// <summary>Makes a branch in the working company. Answers 201 with the branch and where to find it.</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Administration.Basic.Branches.Branch.Create)]
    public async Task<IActionResult> Create([FromBody] BranchInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateBranchCommand(input), cancellationToken),
            branch => CreatedAtAction(nameof(GetById), new { id = branch.Id }, branch));

    /// <summary>Saves the form over the branch. The version it was read at must still be the current one, or the answer is 409.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Branches.Branch.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateBranchInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateBranchCommand(id, input.Version, input), cancellationToken));

    /// <summary>Switches the branch on. Safe to repeat.</summary>
    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Administration.Basic.Branches.Branch.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetBranchActiveCommand(id, true), cancellationToken));

    /// <summary>Switches the branch off. Safe to repeat.</summary>
    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Administration.Basic.Branches.Branch.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetBranchActiveCommand(id, false), cancellationToken));

    /// <summary>Deletes the branch (it can be restored). Safe to repeat.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Branches.Branch.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteBranchCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted branch back, unless its company is deleted or switched off, or another branch now has its code. Safe to repeat.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Administration.Basic.Branches.Branch.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreBranchCommand(id), cancellationToken));
}
