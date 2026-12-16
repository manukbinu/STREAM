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

/// <summary>The RFQ types of the working company (<c>/api/v1/operations/rfq-types</c>). Every call needs <c>X-Company-Id</c>.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/rfq-types")]
public sealed class RfqTypesController(
    IHandler<ListRfqTypesQuery, PagedResult<RfqTypeDetail>> list,
    IHandler<ListRfqTypeOptionsQuery, IReadOnlyList<RfqTypeOption>> options,
    IHandler<GetRfqTypeQuery, RfqTypeDetail> get,
    IHandler<CreateRfqTypeCommand, RfqTypeDetail> create,
    IHandler<UpdateRfqTypeCommand, RfqTypeDetail> update,
    IHandler<SetRfqTypeActiveCommand, RfqTypeDetail> setActive,
    IHandler<DeleteRfqTypeCommand, Unit> delete,
    IHandler<RestoreRfqTypeCommand, RfqTypeDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Basic.RfqTypes.RfqType.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListRfqTypesQuery(request.ToPage(), request.Status), cancellationToken));

    /// <summary>The active ones, for a dropdown. Whoever fills in a form needs them, whatever they may do with the list.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListRfqTypeOptionsQuery(), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.RfqTypes.RfqType.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetRfqTypeQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Basic.RfqTypes.RfqType.Create)]
    public async Task<IActionResult> Create([FromBody] RfqTypeInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateRfqTypeCommand(input), cancellationToken),
            created => CreatedAtAction(nameof(GetById), new { id = created.Id }, created));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.RfqTypes.RfqType.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateRfqTypeInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateRfqTypeCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Operations.Basic.RfqTypes.RfqType.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetRfqTypeActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Operations.Basic.RfqTypes.RfqType.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetRfqTypeActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.RfqTypes.RfqType.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteRfqTypeCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Basic.RfqTypes.RfqType.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreRfqTypeCommand(id), cancellationToken));
}
