using Asp.Versioning;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Countries;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>The countries (<c>/api/v1/administration/countries</c>): global master data, so no company header is needed or read.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/administration/countries")]
public sealed class CountriesController(
    IHandler<ListCountriesQuery, PagedResult<CountryDetail>> list,
    IHandler<ListCountryOptionsQuery, IReadOnlyList<CountryOption>> options,
    IHandler<GetCurrencyRatesQuery, CurrencyRates> rates,
    IHandler<GetCountryQuery, CountryDetail> get,
    IHandler<CreateCountryCommand, CountryDetail> create,
    IHandler<UpdateCountryCommand, CountryDetail> update,
    IHandler<SetCountryActiveCommand, CountryDetail> setActive,
    IHandler<DeleteCountryCommand, Unit> delete,
    IHandler<RestoreCountryCommand, CountryDetail> restore) : ErpControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.Administration.Basic.Countries.Country.View)]
    public async Task<IActionResult> List([FromQuery] ListRequest request, CancellationToken cancellationToken) =>
        FromResult(await list.HandleAsync(new ListCountriesQuery(request.ToPage(), request.Status), cancellationToken));

    /// <summary>Every country, for a dropdown. Any signed-in person may read it: whoever fills in a form needs it, whatever they may do with the list.</summary>
    [HttpGet("options")]
    [Authorize]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) =>
        FromResult(await options.HandleAsync(new ListCountryOptionsQuery(), cancellationToken));

    /// <summary>
    /// What one unit of each currency is worth in AED now. Empty when the rate source cannot be reached. Any signed-in person may read it: a
    /// form that shows a country's currency shows its rate beside it.
    /// </summary>
    [HttpGet("rates")]
    [Authorize]
    public async Task<IActionResult> Rates(CancellationToken cancellationToken) =>
        FromResult(await rates.HandleAsync(new GetCurrencyRatesQuery(), cancellationToken));

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Countries.Country.View)]
    public async Task<IActionResult> GetById(long id, [FromQuery] bool includeDeleted, CancellationToken cancellationToken) =>
        FromResult(await get.HandleAsync(new GetCountryQuery(id, includeDeleted), cancellationToken));

    [HttpPost]
    [HasPermission(PermissionCodes.Administration.Basic.Countries.Country.Create)]
    public async Task<IActionResult> Create([FromBody] CountryInput input, CancellationToken cancellationToken) =>
        FromResult(
            await create.HandleAsync(new CreateCountryCommand(input), cancellationToken),
            country => CreatedAtAction(nameof(GetById), new { id = country.Id }, country));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Countries.Country.Edit)]
    public async Task<IActionResult> Update(long id, [FromBody] UpdateCountryInput input, CancellationToken cancellationToken) =>
        FromResult(await update.HandleAsync(new UpdateCountryCommand(id, input.Version, input), cancellationToken));

    [HttpPost("{id:long}/activate")]
    [HasPermission(PermissionCodes.Administration.Basic.Countries.Country.Edit)]
    public async Task<IActionResult> Activate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetCountryActiveCommand(id, true), cancellationToken));

    [HttpPost("{id:long}/deactivate")]
    [HasPermission(PermissionCodes.Administration.Basic.Countries.Country.Edit)]
    public async Task<IActionResult> Deactivate(long id, CancellationToken cancellationToken) =>
        FromResult(await setActive.HandleAsync(new SetCountryActiveCommand(id, false), cancellationToken));

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.Administration.Basic.Countries.Country.Delete)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken) =>
        FromResult(await delete.HandleAsync(new DeleteCountryCommand(id), cancellationToken), _ => NoContent());

    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.Administration.Basic.Countries.Country.Restore)]
    public async Task<IActionResult> Restore(long id, CancellationToken cancellationToken) =>
        FromResult(await restore.HandleAsync(new RestoreCountryCommand(id), cancellationToken));
}
