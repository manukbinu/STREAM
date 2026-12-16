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

/// <summary>The supplier categories of the working company (<c>/api/v1/operations/supplier-categories</c>). Every call needs <c>X-Company-Id</c>.</summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/supplier-categories")]
public sealed class SupplierCategoriesController(
    IHandler<ListSupplierCategoriesQuery, PagedResult<SupplierCategoryDetail>> list,
    IHandler<ListSupplierCategoryOptionsQuery, IReadOnlyList<SupplierCategoryOption>> options,
    IHandler<GetSupplierCategoryQuery, SupplierCategoryDetail> get,
    IHandler<CreateSupplierCategoryCommand, SupplierCategoryDetail> create,
    IHandler<UpdateSupplierCategoryCommand, SupplierCategoryDetail> update,
    IHandler<SetSupplierCategoryActiveCommand, SupplierCategoryDetail> setActive,
    IHandler<DeleteSupplierCategoryCommand, Unit> delete,
    IHandler<RestoreSupplierCategoryCommand, SupplierCategoryDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListSupplierCategoriesQuery(request.ToPage(), request.Status), cancellationToken));

    /// <summary>The active ones, for a dropdown. Whoever fills in a form needs them, whatever they may do with the list.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListSupplierCategoryOptionsQuery(), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetSupplierCategoryQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [HasPermission(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.Create)]
    public async Task<IActionResult> Create([FromBody] SupplierCategoryInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateSupplierCategoryCommand(input), cancellationToken),
            created => CreatedAtAction(nameof(GetById), new { id = created.Id }, created));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateSupplierCategoryInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateSupplierCategoryCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetSupplierCategoryActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetSupplierCategoryActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteSupplierCategoryCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreSupplierCategoryCommand(id), cancellationToken));
}
