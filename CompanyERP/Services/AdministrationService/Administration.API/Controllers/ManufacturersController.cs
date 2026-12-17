using Asp.Versioning;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The manufacturers of the working company, for a dropdown (<c>/api/v1/procurement/manufacturers/options</c>). A manufacturer is a supplier of the company's Manufacturer category (docs/adr/0063): it is
/// added, changed and listed as a supplier, in Operations, Basic, Supplier. Only the dropdown stays, so that an item's window can pick a manufacturer without being shown the other suppliers.
/// </summary>
[ApiVersion("1.0")]
[RequireOrgContext]
[Route("api/v{version:apiVersion}/procurement/manufacturers")]
public sealed class ManufacturersController(IHandler<ListManufacturerOptionsQuery, IReadOnlyList<ManufacturerOption>> options) : ErpControllerBase
{
    /// <summary>
    /// The active manufacturers whose ID, name or other name contains <c>search</c>, at most <c>take</c> (never more than 50), for a dropdown that searches as the person types; and the ones named
    /// in <c>ids</c> (comma separated) whatever their status. Only suppliers of the Manufacturer category are ever answered, whoever is asked for. Whoever fills in a form needs them, whatever they may do
    /// with the supplier list.
    /// </summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options([FromQuery] string? search, [FromQuery] string? ids, [FromQuery] int? take, CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListManufacturerOptionsQuery(search, IdLists.Parse(ids), take), cancellationToken));
}
