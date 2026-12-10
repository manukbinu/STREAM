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
/// The financial periods of the company the person is working in (<c>/api/v1/administration/financial-periods</c>). Every call needs <c>X-Company-Id</c>, which the platform checks
/// against the person's scope before this runs; a period belongs to a year of that company and to no other, and nothing in a request can say otherwise. One of another company is a 404.
/// A period has the same life cycle as a year, with the same endpoints and permissions of its own.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/administration/financial-periods")]
public sealed class FinancialPeriodsController(
    IHandler<ListFinancialPeriodsQuery, PagedResult<FinancialPeriodSummary>> list,
    IHandler<GetFinancialPeriodQuery, FinancialPeriodDetail> get,
    IHandler<CreateFinancialPeriodCommand, FinancialPeriodDetail> create,
    IHandler<UpdateFinancialPeriodCommand, FinancialPeriodDetail> update,
    IHandler<SetFinancialPeriodActiveCommand, FinancialPeriodDetail> setActive,
    IHandler<DeleteFinancialPeriodCommand, Unit> delete,
    IHandler<RestoreFinancialPeriodCommand, FinancialPeriodDetail> restore,
    IHandler<ChangeFinancialPeriodStatusCommand, FinancialPeriodDetail> change) : ErpControllerBase
{
    /// <summary>A page of periods. See <see cref="FinancialPeriodListRequest"/> for the query string.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.View)]
    public async Task<IActionResult> List([FromQuery] FinancialPeriodListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListFinancialPeriodsQuery(request.ToPage(), request.Status, request.Lifecycle, request.FinancialYearId), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetFinancialPeriodQuery(id, includeDeleted), cancellationToken));

    /// <summary>Makes a period in a year of the working company (<c>financialYearId</c>). Answers 201 with the period and where to find it.</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Create)]
    public async Task<IActionResult> Create([FromBody] CreateFinancialPeriodInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateFinancialPeriodCommand(input), cancellationToken),
            period => CreatedAtAction(nameof(GetById), new { id = period.Id }, period));

    /// <summary>Saves the form over the period, as far as its status allows. The version it was read at must still be the current one, or the answer is 409.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateFinancialPeriodInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateFinancialPeriodCommand(id, input.Version, input), cancellationToken));

    /// <summary>Switches the period on. Safe to repeat. Not while it is Open.</summary>
    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetFinancialPeriodActiveCommand(id, true), cancellationToken));

    /// <summary>Switches the period off. Safe to repeat. Not while it is Open.</summary>
    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetFinancialPeriodActiveCommand(id, false), cancellationToken));

    /// <summary>Deletes the period (it can be restored). Only a Draft. Safe to repeat.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteFinancialPeriodCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted period back, unless its year is deleted, closed or locked, or another period now overlaps its days or has its code or number. Safe to repeat.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreFinancialPeriodCommand(id), cancellationToken));

    /// <summary>Draft to Open, when its year is Open.</summary>
    [HttpPost("{id:long}/open")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Open)]
    public async Task<IActionResult> Open(long id, CancellationToken cancellationToken) =>
        FromResult(await change.HandleAsync(new ChangeFinancialPeriodStatusCommand(id, FinancialAction.Open), cancellationToken));

    /// <summary>Open to Closed.</summary>
    [HttpPost("{id:long}/close")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Close)]
    public async Task<IActionResult> Close(long id, CancellationToken cancellationToken) =>
        FromResult(await change.HandleAsync(new ChangeFinancialPeriodStatusCommand(id, FinancialAction.Close), cancellationToken));

    /// <summary>Closed to Locked.</summary>
    [HttpPost("{id:long}/lock")]
    [HasPermission(PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Lock)]
    public async Task<IActionResult> Lock(long id, CancellationToken cancellationToken) =>
        FromResult(await change.HandleAsync(new ChangeFinancialPeriodStatusCommand(id, FinancialAction.Lock), cancellationToken));

    /// <summary>
    /// Closed or Locked to Open, for the reason in the body (<c>{ "reason": "..." }</c>). A Closed period needs its year to be Open and the permission <c>reopen</c>; a Locked one needs
    /// its year not to be Locked and the permission <c>reopen-locked</c>. Which permission depends on the status the period is in, so the endpoint asks only for a sign-in and the
    /// handler asks for the right one once it has read the period; somebody who holds neither is refused before anything is read.
    /// </summary>
    [HttpPost("{id:long}/reopen")]
    [Authorize]
    public async Task<IActionResult> Reopen(long id, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ReopenInput? input, CancellationToken cancellationToken) =>
        FromResult(await change.HandleAsync(new ChangeFinancialPeriodStatusCommand(id, FinancialAction.Reopen, input?.Reason), cancellationToken));
}
