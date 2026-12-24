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

/// <summary>The charge types of the working company (<c>/api/v1/operations/charge-types</c>). Every call needs <c>X-Company-Id</c>.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/charge-types")]
public sealed class ChargeTypesController(
    IHandler<ListChargeTypesQuery, PagedResult<ChargeTypeDetail>> list,
    IHandler<ListChargeTypeOptionsQuery, IReadOnlyList<ChargeTypeOption>> options,
    IHandler<GetChargeTypeQuery, ChargeTypeDetail> get,
    IHandler<CreateChargeTypeCommand, ChargeTypeDetail> create,
    IHandler<UpdateChargeTypeCommand, ChargeTypeDetail> update,
    IHandler<SetChargeTypeActiveCommand, ChargeTypeDetail> setActive,
    IHandler<DeleteChargeTypeCommand, Unit> delete,
    IHandler<RestoreChargeTypeCommand, ChargeTypeDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListChargeTypesQuery(request.ToPage(), request.Status), cancellationToken));

    /// <summary>The active ones, for a dropdown. Whoever fills in a form needs them, whatever they may do with the list.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListChargeTypeOptionsQuery(), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetChargeTypeQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Create)]
    public async Task<IActionResult> Create([FromBody] ChargeTypeInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateChargeTypeCommand(input), cancellationToken),
            created => CreatedAtAction(nameof(GetById), new { id = created.Id }, created));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateChargeTypeInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateChargeTypeCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetChargeTypeActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetChargeTypeActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteChargeTypeCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreChargeTypeCommand(id), cancellationToken));
}
