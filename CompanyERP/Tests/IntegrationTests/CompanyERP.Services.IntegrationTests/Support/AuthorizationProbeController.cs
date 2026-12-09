using Asp.Versioning;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// Endpoints that exist only in the tests' Administration host, one for each kind of access rule, so what every service enforces can be
/// proved from the outside: with a real token from Identity, a real change in Identity's database, and a real call to another service.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/test-probe")]
public sealed class AuthorizationProbeController : ErpControllerBase
{
    [HttpGet("company-view")]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.View)]
    public IActionResult CompanyView() => Ok(new { allowed = true });

    [HttpPost("company-create")]
    [HasPermission(PermissionCodes.Administration.Basic.Companies.Company.Create)]
    public IActionResult CompanyCreate() => Ok(new { allowed = true });

    [HttpGet("signed-in")]
    [Authorize]
    public IActionResult SignedIn() => Ok(new { allowed = true });

    [HttpGet("anyone")]
    [AllowAnonymous]
    public IActionResult Anyone() => Ok(new { allowed = true });

    /// <summary>Declares no access rule at all: the default must be that nobody gets in.</summary>
    [HttpGet("undeclared")]
    public IActionResult Undeclared() => Ok(new { allowed = true });
}
