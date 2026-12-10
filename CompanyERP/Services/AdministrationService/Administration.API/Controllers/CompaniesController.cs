using Asp.Versioning;
using CompanyERP.Administration.Application.Companies;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The companies of the group (<c>/api/v1/administration/companies</c>). Global master data: no company header is needed or read. A person sees the companies in
/// their scope and the ones they made themselves; one they may not see is a 404, the same as one that does not exist.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/companies")]
public sealed class CompaniesController(
    IHandler<ListCompaniesQuery, PagedResult<CompanySummary>> list,
    IHandler<GetCompanyQuery, CompanyDetail> get,
    IHandler<CreateCompanyCommand, CompanyDetail> create,
    IHandler<UpdateCompanyCommand, CompanyDetail> update,
    IHandler<SetCompanyActiveCommand, CompanyDetail> setActive,
    IHandler<DeleteCompanyCommand, Unit> delete,
    IHandler<RestoreCompanyCommand, CompanyDetail> restore) : ErpControllerBase
{
    /// <summary>A page of companies. See <see cref="ListRequest"/> for the query string.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListCompaniesQuery(request.ToPage(), request.Status), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetCompanyQuery(id, includeDeleted), cancellationToken));

    /// <summary>Makes a company. Answers 201 with the company and where to find it.</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.Create)]
    public async Task<IActionResult> Create([FromBody] CompanyInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateCompanyCommand(input), cancellationToken),
            company => CreatedAtAction(nameof(GetById), new { id = company.Id }, company));

    /// <summary>Saves the form over the company. The version it was read at must still be the current one, or the answer is 409.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateCompanyInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateCompanyCommand(id, input.Version, input), cancellationToken));

    /// <summary>Switches the company on. Safe to repeat.</summary>
    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetCompanyActiveCommand(id, true), cancellationToken));

    /// <summary>Switches the company off. Safe to repeat.</summary>
    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetCompanyActiveCommand(id, false), cancellationToken));

    /// <summary>Deletes the company (it can be restored), unless it still has branches. Safe to repeat.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteCompanyCommand(id), cancellationToken), _ => NoContent());

    /// <summary>Brings a deleted company back, unless another company now has its code. Safe to repeat.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreCompanyCommand(id), cancellationToken));
}
