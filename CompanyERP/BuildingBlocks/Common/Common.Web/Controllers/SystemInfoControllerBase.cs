using System.Reflection;
using CompanyERP.Common.Web.Hosting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;

namespace CompanyERP.Common.Web.Controllers;

/// <summary>Non-sensitive identity of a running service. Used to prove routing end to end; absent in Production.</summary>
public sealed record SystemInfoResponse(
    string Service,
    string DisplayName,
    string Version,
    string Environment,
    DateTimeOffset ServerTimeUtc);

/// <summary>
/// Each service derives a controller from this and supplies its own route
/// (<c>api/v1/system/{service}</c>), which is what the gateway forwards.
/// </summary>
public abstract class SystemInfoControllerBase(ErpServiceInfo service, IHostEnvironment environment, TimeProvider timeProvider)
    : ErpControllerBase
{
    [HttpGet("info")]
    [AllowAnonymous] // a diagnostic that exists only outside Production and says nothing about anyone
    [NonProductionOnly]
    [ProducesResponseType<SystemInfoResponse>(StatusCodes.Status200OK)]
    public IActionResult Info()
    {
        var version = GetType().Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

        return Ok(new SystemInfoResponse(
            service.Name,
            service.DisplayName,
            version,
            environment.EnvironmentName,
            timeProvider.GetUtcNow()));
    }
}
