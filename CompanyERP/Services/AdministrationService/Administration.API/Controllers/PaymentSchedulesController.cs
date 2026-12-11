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

/// <summary>The payment schedules of the working company (<c>/api/v1/operations/payment-schedules</c>). Every call needs <c>X-Company-Id</c>; adding one also needs a branch.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/payment-schedules")]
public sealed class PaymentSchedulesController(
    IHandler<ListPaymentSchedulesQuery, PagedResult<PaymentScheduleDetail>> list,
    IHandler<ListPaymentScheduleOptionsQuery, IReadOnlyList<PaymentScheduleOption>> options,
    IHandler<GetPaymentScheduleQuery, PaymentScheduleDetail> get,
    IHandler<CreatePaymentScheduleCommand, PaymentScheduleDetail> create,
    IHandler<UpdatePaymentScheduleCommand, PaymentScheduleDetail> update,
    IHandler<SetPaymentScheduleActiveCommand, PaymentScheduleDetail> setActive,
    IHandler<DeletePaymentScheduleCommand, Unit> delete,
    IHandler<RestorePaymentScheduleCommand, PaymentScheduleDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListPaymentSchedulesQuery(request.ToPage(), request.Status), cancellationToken));

    /// <summary>The active ones, for a dropdown. Whoever fills in a form needs them, whatever they may do with the list.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListPaymentScheduleOptionsQuery(), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetPaymentScheduleQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [RequireBranch]
    [HasPermission(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Create)]
    public async Task<IActionResult> Create([FromBody] PaymentScheduleInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreatePaymentScheduleCommand(input), cancellationToken),
            created => CreatedAtAction(nameof(GetById), new { id = created.Id }, created));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdatePaymentScheduleInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdatePaymentScheduleCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetPaymentScheduleActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetPaymentScheduleActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeletePaymentScheduleCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestorePaymentScheduleCommand(id), cancellationToken));
}
