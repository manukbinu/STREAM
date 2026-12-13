using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// Reading a customer's files into an RFQ (<c>/api/v1/operations/rfq-imports</c>). The files are uploaded first (<c>rfq-files</c>); a post names them and the customer, and answers with how
/// they were read and what to look at, and the id of the draft RFQ that was made (<c>rfqId</c>). The same answer is what a reading that takes longer will give later, so a screen asks for it
/// by id and does not care how long it took. Making an RFQ needs a branch.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/rfq-imports")]
public sealed class RfqImportsController(
    IHandler<ImportRfqCommand, RfqImportDetail> import,
    IHandler<GetRfqImportQuery, RfqImportDetail> get,
    IHandler<MarkRfqImportCheckedCommand, RfqImportDetail> markChecked,
    IHandler<GetRfqImportOptionsQuery, RfqImportOptions> options) : ErpControllerBase
{
    /// <summary>Whether the files of a layout no built-in reader knows would be sent to an AI service: what the import window says before the person chooses.</summary>
    [HttpGet("options")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Create)]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new GetRfqImportOptionsQuery(), cancellationToken));

    [HttpPost]
    [RequireBranch]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Create)]
    public async Task<IActionResult> Import([FromBody] ImportRfqInput input, CancellationToken cancellationToken) =>
        FromResult(
            await import.HandleAsync(new ImportRfqCommand(input), cancellationToken),
            reading => CreatedAtAction(nameof(GetById), new { id = reading.Id }, reading));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> GetById(long id, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetRfqImportQuery(id), cancellationToken));

    /// <summary>The person says they have looked at what the reading asked them to look at.</summary>
    [HttpPost("{id:long}/checked")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Edit)]
    public async Task<IActionResult> Checked(long id, CancellationToken cancellationToken) =>
        FromResult(await markChecked.HandleAsync(new MarkRfqImportCheckedCommand(id), cancellationToken));
}
