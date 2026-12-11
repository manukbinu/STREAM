using Asp.Versioning;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>The emirates (<c>/api/v1/administration/emirates</c>): global reference data, so no company header is needed or read.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/emirates")]
public sealed class EmiratesController(IHandler<ListEmirateOptionsQuery, IReadOnlyList<EmirateOption>> options) : ErpControllerBase
{
    /// <summary>Every emirate, for a dropdown. Any signed-in person may read them.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListEmirateOptionsQuery(), cancellationToken));
}
