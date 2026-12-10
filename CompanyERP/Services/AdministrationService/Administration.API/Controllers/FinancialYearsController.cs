using Asp.Versioning;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The financial years of the company the person is working in (<c>/api/v1/administration/financial-years</c>). Every call needs <c>X-Company-Id</c>, which the platform checks
/// against the person's scope before this runs; a year belongs to that company and to no other, and nothing in a request can say otherwise. One of another company is a 404.
/// A year has a life cycle (Draft, Open, Closed, Locked) whose changes are the endpoints <c>open</c>, <c>close</c>, <c>lock</c> and <c>reopen</c>, each with a permission of its own.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/administration/financial-years")]
public sealed class FinancialYearsController(
    IHandler<ListFinancialYearsQuery, PagedResult<FinancialYearSummary>> list,
    IHandler<GetFinancialYearQuery, FinancialYearDetail> get,
    IHandler<CreateFinancialYearCommand, FinancialYearDetail> create,
    IHandler<UpdateFinancialYearCommand, FinancialYearDetail> update,
    IHandler<SetFinancialYearActiveCommand, FinancialYearDetail> setActive,
    IHandler<DeleteFinancialYearCommand, Unit> delete,
    IHandler<RestoreFinancialYearCommand, FinancialYearDetail> restore,
    IHandler<ChangeFinancialYearStatusCommand, FinancialYearDetail> change) : ErpControllerBase
{
    /// <summary>A page of years. See <see cref="FinancialYearListRequest"/> for the query string.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.View)]
    public async Task<IActionResult> List([FromQuery] FinancialYearListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListFinancialYearsQuery(request.ToPage(), request.Status, request.Lifecycle), cancellationToken));

    /// <summary>One year, with its periods in order.</summary>
    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetFinancialYearQuery(id, includeDeleted), cancellationToken));

    /// <summary>Makes a year in the working company, with its periods (<c>periodPattern</c>: monthly, quarterly or none; monthly by default). Answers 201 with the year and where to find it.</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Create)]
    public async Task<IActionResult> Create([FromBody] CreateFinancialYearInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateFinancialYearCommand(input), cancellationToken),
            year => CreatedAtAction(nameof(GetById), new { id = year.Id }, year));

    /// <summary>Saves the form over the year, as far as its status allows. The version it was read at must still be the current one, or the answer is 409.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateFinancialYearInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateFinancialYearCommand(id, input.Version, input), cancellationToken));

    /// <summary>Switches the year on. Safe to repeat. Not while it is Open.</summary>
    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetFinancialYearActiveCommand(id, true), cancellationToken));

    /// <summary>Switches the year off. Safe to repeat. Not while it is Open.</summary>
    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetFinancialYearActiveCommand(id, false), cancellationToken));

    /// <summary>Deletes the year and its periods (they can be restored). Only a Draft. Safe to repeat.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteFinancialYearCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted year back, with the periods that were deleted with it, unless another year now has its code or overlaps its days. Safe to repeat.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreFinancialYearCommand(id), cancellationToken));

    /// <summary>Draft to Open, when the periods cover the year from its first day to its last.</summary>
    [HttpPost("{id:long}/open")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Open)]
    public async Task<IActionResult> Open(long id, CancellationToken cancellationToken) =>
        FromResult(await change.HandleAsync(new ChangeFinancialYearStatusCommand(id, FinancialAction.Open), cancellationToken));

    /// <summary>Open to Closed, when every period is Closed or Locked.</summary>
    [HttpPost("{id:long}/close")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Close)]
    public async Task<IActionResult> Close(long id, CancellationToken cancellationToken) =>
        FromResult(await change.HandleAsync(new ChangeFinancialYearStatusCommand(id, FinancialAction.Close), cancellationToken));

    /// <summary>Closed to Locked; every Closed period of the year is locked with it.</summary>
    [HttpPost("{id:long}/lock")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Lock)]
    public async Task<IActionResult> Lock(long id, CancellationToken cancellationToken) =>
        FromResult(await change.HandleAsync(new ChangeFinancialYearStatusCommand(id, FinancialAction.Lock), cancellationToken));

    /// <summary>
    /// Closed or Locked to Open, for the reason in the body (<c>{ "reason": "..." }</c>); none of its periods is reopened. Which permission it needs depends on the status the year
    /// is in (<c>reopen</c> for a Closed one, <c>reopen-locked</c> for a Locked one), so the endpoint asks only for a sign-in and the handler asks for the right one once it has read
    /// the year; somebody who holds neither is refused before anything is read.
    /// </summary>
    [HttpPost("{id:long}/reopen")]
    [Authorize]
    public async Task<IActionResult> Reopen(long id, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ReopenInput? input, CancellationToken cancellationToken) =>
        FromResult(await change.HandleAsync(new ChangeFinancialYearStatusCommand(id, FinancialAction.Reopen, input?.Reason), cancellationToken));
}
