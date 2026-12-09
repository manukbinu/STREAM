using Asp.Versioning;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Errors;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Application.Organization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Organization;

/// <summary>
/// Receives the changes of companies and branches that Administration (who owns them) sends from its outbox (<c>POST /internal/v1/org-events</c>), to keep Identity's
/// copies current. It exists only on the internal loopback port and needs the internal API key, so it is not part of the public API and is left out of its documents.
/// The answer has one verdict per event, in the order they were sent; a branch whose company Identity does not have yet makes the whole request 503, which the sender
/// treats as an outage (it tries again, and nothing counts against the events).
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
[Route("internal/v{version:apiVersion}/org-events")]
public sealed class OrgEventsController(IHandler<ApplyOrgChangesCommand, ActivityEventBatchResult> handler) : ErpControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Apply([FromBody] ActivityEventBatch batch, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ApplyOrgChangesCommand(batch), cancellationToken);

        if (result.IsFailure && result.Error.Code == OrgReplicaErrors.CompanyCopyMissingCode)
        {
            var problem = ProblemDetailsFactory.CreateProblemDetails(
                HttpContext,
                StatusCodes.Status503ServiceUnavailable,
                "The companies this batch needs have not arrived yet.",
                detail: result.Error.Message);
            problem.Extensions[ErpProblemKeys.Code] = result.Error.Code;

            return new ObjectResult(problem) { StatusCode = StatusCodes.Status503ServiceUnavailable, ContentTypes = { "application/problem+json" } };
        }

        return FromResult(result);
    }
}
