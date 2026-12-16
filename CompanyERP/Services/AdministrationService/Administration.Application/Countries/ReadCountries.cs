using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Countries;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Countries;

/// <summary>A page of countries, by state, optionally narrowed by a search over the name and the codes.</summary>
public sealed record ListCountriesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<CountryDetail>>;

internal sealed class ListCountriesHandler(IAdministrationDb db) : IHandler<ListCountriesQuery, PagedResult<CountryDetail>>
{
    public async Task<Result<PagedResult<CountryDetail>>> HandleAsync(ListCountriesQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);

        IQueryable<Country> countries = (status == StatusFilter.Deleted ? db.CountriesIncludingDeleted().Where(country => country.IsDeleted) : db.Countries).AsNoTracking();
        countries = status switch
        {
            StatusFilter.Active => countries.Where(country => country.IsActive),
            StatusFilter.Inactive => countries.Where(country => !country.IsActive),
            _ => countries,
        };

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            countries = countries.Where(country =>
                EF.Functions.Like(SqlText.Lower(country.Name), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(country.Code), pattern, ListSupport.LikeEscape)
                || (country.Alpha3Code != null && EF.Functions.Like(SqlText.Lower(country.Alpha3Code), pattern, ListSupport.LikeEscape))
                || (country.CurrencyCode != null && EF.Functions.Like(SqlText.Lower(country.CurrencyCode), pattern, ListSupport.LikeEscape)));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "code" => countries.OrderedBy(country => country.Code, descending),
            "currencycode" => countries.OrderedBy(country => country.CurrencyCode ?? string.Empty, descending),
            "isactive" => countries.OrderedBy(country => country.IsActive, descending),
            "createdat" => countries.OrderedByMoment(country => country.CreatedAt, country => SqlText.Lower(country.Name), descending),
            "deletedat" => countries.OrderedByMoment(country => country.DeletedAt, country => SqlText.Lower(country.Name), descending),
            _ => countries.OrderedBy(country => SqlText.Lower(country.Name), descending),
        };

        return await ListSupport.PageAsync(ordered.Select(CountryMapping.DetailOf), query.Page, cancellationToken);
    }
}

public sealed record GetCountryQuery(long Id, bool IncludeDeleted = false) : IQuery<CountryDetail>;

internal sealed class GetCountryHandler(IAdministrationDb db) : IHandler<GetCountryQuery, CountryDetail>
{
    public async Task<Result<CountryDetail>> HandleAsync(GetCountryQuery query, CancellationToken cancellationToken)
    {
        var country = await (query.IncludeDeleted ? db.CountriesIncludingDeleted() : db.Countries).AsNoTracking()
            .Where(candidate => candidate.Id == query.Id)
            .Select(CountryMapping.DetailOf)
            .FirstOrDefaultAsync(cancellationToken);

        return country is null ? CountryErrors.NotFound : country;
    }
}

/// <summary>
/// Every country, for the dropdowns and for naming the country of a record: all of them at once, because there are a few hundred at most.
/// A deleted one is listed as not active, unless a live country has taken its code.
/// </summary>
public sealed record ListCountryOptionsQuery : IQuery<IReadOnlyList<CountryOption>>;

internal sealed class ListCountryOptionsHandler(IAdministrationDb db) : IHandler<ListCountryOptionsQuery, IReadOnlyList<CountryOption>>
{
    public async Task<Result<IReadOnlyList<CountryOption>>> HandleAsync(ListCountryOptionsQuery query, CancellationToken cancellationToken)
    {
        var rows = await db.CountriesIncludingDeleted().AsNoTracking()
            .OrderBy(country => country.IsDeleted).ThenByDescending(country => country.Id)
            .Select(country => new { country.Code, country.Name, country.IsActive, country.IsDeleted, country.CurrencyCode })
            .ToListAsync(cancellationToken);

        return rows
            .DistinctBy(row => row.Code)
            .Select(row => new CountryOption(row.Code, row.Name, row.IsActive && !row.IsDeleted, row.CurrencyCode))
            .OrderBy(option => option.Name, StringComparer.InvariantCultureIgnoreCase)
            .ToList();
    }
}
