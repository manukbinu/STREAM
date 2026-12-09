using Asp.Versioning;
using CompanyERP.Administration.Application.WorkingContexts;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>The body of a choice: the company, and optionally the branch (and, from Stage 5B, the financial period) the person works in.</summary>
public sealed record SetWorkingContextRequest(long CompanyId, long? BranchId, long? FinancialPeriodId);

/// <summary>
/// What the signed-in person works in (<c>/api/v1/me/working-context</c>): any signed-in person may ask for and choose their own, and nobody else's, because
/// whose it is comes from the access token. The endpoints are the ones that <em>repair</em> a context, so they never read the working-context headers, whatever a
/// tab remembers: the platform's context middleware leaves them alone.
/// </summary>
[ApiVersion("1.0")]
[Authorize]
[IgnoreOrgContext]
[Route("api/v{version:apiVersion}/me/working-context")]
public sealed class WorkingContextController(
    IHandler<GetWorkingContextQuery, WorkingContext> get,
    IHandler<GetContextOptionsQuery, ContextOptions> options,
    IHandler<SetWorkingContextCommand, WorkingContext> set) : ErpControllerBase
{
    /// <summary>What the person works in now, settled from what they last chose and what they may use; what is still to choose; and the companies they may choose.</summary>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetWorkingContextQuery(), cancellationToken));

    /// <summary>What the person may choose within one company: the branches they may use there.</summary>
    [HttpGet("options")]
    public async Task<IActionResult> Options([FromQuery] long companyId, CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new GetContextOptionsQuery(companyId), cancellationToken));

    /// <summary>Chooses the company and branch to work in, remembers the choice, and answers with the context that results.</summary>
    [HttpPut]
    public async Task<IActionResult> Put([FromBody] SetWorkingContextRequest request, CancellationToken cancellationToken) =>
        FromResult(await set.HandleAsync(new SetWorkingContextCommand(request.CompanyId, request.BranchId, request.FinancialPeriodId), cancellationToken));
}
