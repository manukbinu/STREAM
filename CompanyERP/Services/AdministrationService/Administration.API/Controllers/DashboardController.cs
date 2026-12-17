using Asp.Versioning;
using CompanyERP.Administration.Application.Dashboard;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// What the dashboard shows of the working company (<c>/api/v1/dashboard</c>, docs/adr/0064). The dashboard is everybody's, so any signed-in person may ask; what comes back is only the
/// parts whose lists that person may open, each read as its list reads it. It needs <c>X-Company-Id</c>, and follows the branch the person selected where a list does.
/// </summary>
[ApiVersion("1.0")]
[Authorize]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/dashboard")]
public sealed class DashboardController(IHandler<GetDashboardSummaryQuery, DashboardSummary> summary) : ErpControllerBase
{
    /// <summary>The figures of the working company that the person may see; a part they may not see is null.</summary>
    [HttpGet("summary")]
    public async Task<IActionResult> Summary(CancellationToken cancellationToken) =>
        FromResult(await summary.HandleAsync(new GetDashboardSummaryQuery(), cancellationToken));
}
