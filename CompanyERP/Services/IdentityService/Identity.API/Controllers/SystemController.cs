using Asp.Versioning;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Hosting;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Controllers;

/// <summary>Diagnostic identity endpoint (<c>GET api/v1/system/identity/info</c>); answers 404 in Production.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/system/identity")]
public sealed class SystemController(ErpServiceInfo service, IHostEnvironment environment, TimeProvider timeProvider)
    : SystemInfoControllerBase(service, environment, timeProvider);
