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

/// <summary>
/// The customers of the working company (<c>/api/v1/operations/customers</c>). Every call needs <c>X-Company-Id</c>; adding one also needs
/// a branch, which the customer then belongs to. Whether a branch sees the other branches' customers is the company's choice; one the person
/// may not see is a 404.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/customers")]
public sealed class CustomersController(
    IHandler<ListCustomersQuery, PagedResult<CustomerSummary>> list,
    IHandler<ListCustomerOptionsQuery, IReadOnlyList<CustomerOption>> options,
    IHandler<GetCustomerQuery, CustomerDetail> get,
    IHandler<CreateCustomerCommand, CustomerDetail> create,
    IHandler<UpdateCustomerCommand, CustomerDetail> update,
    IHandler<ActivateCustomerCommand, CustomerDetail> activate,
    IHandler<DeactivateCustomerCommand, CustomerDetail> deactivate,
    IHandler<DeleteCustomerCommand, Unit> delete,
    IHandler<RestoreCustomerCommand, CustomerDetail> restore,
    IHandler<GetCustomerPictureQuery, RecordFileContent> picture,
    IHandler<GetCustomerDocumentFileQuery, RecordFileContent> documentFile) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, [FromQuery] string? countryCode, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListCustomersQuery(request.ToPage(), request.Status, countryCode), cancellationToken));

    /// <summary>The active customers the person may see, by ID and name, for a dropdown. Whoever fills in a form that names a customer needs them, whatever they may do with the list.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListCustomerOptionsQuery(), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetCustomerQuery(id, includeDeleted), cancellationToken));

    /// <summary>The customer's picture. It is not public: the application asks for it with the person's token and shows what it gets.</summary>
    [HttpGet("{id:long}/picture")]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.View)]
    public async Task<IActionResult> Picture(long id, CancellationToken cancellationToken) =>
        FromResult(await picture.HandleAsync(new GetCustomerPictureQuery(id), cancellationToken), file => this.RecordFile(file, download: false));

    /// <summary>The file of one of the customer's documents, always as a download.</summary>
    [HttpGet("{id:long}/documents/{documentId:long}/file")]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.View)]
    public async Task<IActionResult> DocumentFile(long id, long documentId, CancellationToken cancellationToken) =>
        FromResult(await documentFile.HandleAsync(new GetCustomerDocumentFileQuery(id, documentId), cancellationToken), file => this.RecordFile(file, download: true));

    [HttpPost]
    [RequireBranch]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.Create)]
    public async Task<IActionResult> Create([FromBody] CustomerInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateCustomerCommand(input), cancellationToken),
            customer => CreatedAtAction(nameof(GetById), new { id = customer.Id }, customer));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateCustomerInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateCustomerCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await activate.HandleAsync(new ActivateCustomerCommand(id), cancellationToken));

    /// <summary>Switches the customer off, for a reason that is kept.</summary>
    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.Edit)]
    public async Task<IActionResult> Deactivate(long id, [FromBody] DeactivateCustomerInput input, CancellationToken cancellationToken) =>
        FromResult(await deactivate.HandleAsync(new DeactivateCustomerCommand(id, input.Reason), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteCustomerCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Operations.Basic.Customers.Customer.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreCustomerCommand(id), cancellationToken));
}
