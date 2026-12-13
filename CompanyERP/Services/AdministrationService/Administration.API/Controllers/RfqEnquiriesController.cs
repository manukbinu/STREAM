using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The enquiries of an approved RFQ to its suppliers (<c>/api/v1/operations/rfqs/{id}/enquiries</c>): who it can be sent to and what each is sent, what has been saved and sent, and the sending itself,
/// done as the signed-in person with their own mail account (docs/adr/0048, 0049). A supplier appears here only by its ID: no answer carries a supplier's name, email address or telephone number.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/operations/rfqs/{rfqId:long}/enquiries")]
public sealed class RfqEnquiriesController(
    IHandler<GetEnquiryPlanQuery, RfqEnquiryPlan> plan,
    IHandler<SaveEnquiryPlanCommand, RfqEnquiryPlan> save,
    IHandler<SendEnquiryCommand, RfqEnquiryPlan> send,
    IHandler<GetEnquirySheetQuery, RecordFileContent> sheet) : ErpControllerBase
{
    /// <summary>The Suppliers tab: the words every supplier is told, the day to reply by, each supplier with its lines and where its enquiry stands, and the lines nobody can be asked about.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> Get(long rfqId, CancellationToken cancellationToken) =>
        FromResult(await plan.HandleAsync(new GetEnquiryPlanQuery(rfqId), cancellationToken));

    /// <summary>Saves what the person decided: the common words and reply date, and which suppliers are asked about which lines (a whole list; null leaves them).</summary>
    [HttpPut]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Send)]
    public async Task<IActionResult> Save(long rfqId, [FromBody] SaveEnquiryPlanInput input, CancellationToken cancellationToken) =>
        FromResult(await save.HandleAsync(new SaveEnquiryPlanCommand(rfqId, input), cancellationToken));

    /// <summary>Sends one supplier's enquiry, as the signed-in person. Answers the plan as it then is; a refusal by the mail service is an error with its words (no address in them).</summary>
    [HttpPost("{enquiryId:long}/send")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.Send)]
    public async Task<IActionResult> Send(long rfqId, long enquiryId, [FromBody] SendEnquiryInput? input, CancellationToken cancellationToken) =>
        FromResult(await send.HandleAsync(new SendEnquiryCommand(rfqId, enquiryId, input?.AcknowledgeWarnings ?? false), cancellationToken));

    /// <summary>One supplier's sheet, as <c>xlsx</c> or <c>pdf</c>, always as a download. Once sent, it is the very file that was sent.</summary>
    [HttpGet("{enquiryId:long}/sheet")]
    [HasPermission(PermissionCodes.Operations.Activity.Rfqs.Rfq.View)]
    public async Task<IActionResult> Sheet(long rfqId, long enquiryId, [FromQuery] string? format, CancellationToken cancellationToken) =>
        FromResult(await sheet.HandleAsync(new GetEnquirySheetQuery(rfqId, enquiryId, format), cancellationToken), content => this.RecordFile(content, download: true));
}
