using Asp.Versioning;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.SharedKernel.Organization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// Endpoints that exist only in the tests' Administration host, which need a financial period (and, for the second, a branch as well), and say what the platform made of the
/// working context of the request. No business endpoint needs a period yet, so this is how the check on every request is proved from the outside, with real periods.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/test-probe")]
public sealed class PeriodProbeController(IOrgContext org) : ErpControllerBase
{
    [HttpGet("period")]
    [Authorize]
    [RequireFinancialPeriod]
    public IActionResult Period() => Ok(new { companyId = org.CompanyId, branchId = org.BranchId, periodId = org.FinancialPeriodId });

    [HttpGet("branch-and-period")]
    [Authorize]
    [RequireBranch]
    [RequireFinancialPeriod]
    public IActionResult BranchAndPeriod() => Ok(new { companyId = org.CompanyId, branchId = org.BranchId, periodId = org.FinancialPeriodId });
}
