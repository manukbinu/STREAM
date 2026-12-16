using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>An item to choose from: its ID and name, and the unit it is counted in.</summary>
public sealed record ItemOption(long Id, string Code, string Name, long? UnitId, string? UnitCode);

/// <summary>The active items that match what was typed, for whoever picks an item on another record (an RFQ line). Items are many, so it is a search and not the whole list.</summary>
public sealed record ListItemOptionsQuery(string? Search, int? Take) : IQuery<IReadOnlyList<ItemOption>>;

internal sealed class ListItemOptionsHandler(IAdministrationDb db) : IHandler<ListItemOptionsQuery, IReadOnlyList<ItemOption>>
{
    public const int DefaultTake = 50;
    public const int MostTake = 100;

    public async Task<Result<IReadOnlyList<ItemOption>>> HandleAsync(ListItemOptionsQuery query, CancellationToken cancellationToken)
    {
        var rows = db.Items.AsNoTracking().Where(item => item.IsActive);

        if (ListSupport.SearchTerm(query.Search) is { } term)
        {
            // What a person types is found in the item's ID, name and the numbers its manufacturers know it by, and in the numbers customers call it by, as the list of items finds it.
            var pattern = ListSupport.ContainsPattern(term);
            var codes = db.ItemCustomerCodes.Where(code => !code.IsDeleted);
            var withNumber = ItemNumberSearch.ItemsWithNumber(db.ItemManufacturers, pattern);
            rows = rows.Where(item =>
                EF.Functions.Like(SqlText.Lower(item.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(item.Name), pattern, ListSupport.LikeEscape)
                || withNumber.Contains(item.Id)
                || codes.Any(code => code.ItemId == item.Id && EF.Functions.Like(SqlText.Lower(code.MaterialNumber), pattern, ListSupport.LikeEscape)));
        }

        var take = Math.Clamp(query.Take ?? DefaultTake, 1, MostTake);
        var found = await rows
            .OrderBy(item => item.NormalizedCode).ThenBy(item => item.Id)
            .Take(take)
            .Select(item => new { item.Id, item.Code, item.Name, item.UnitId })
            .ToListAsync(cancellationToken);

        var units = await db.UnitCodesAsync(found.Select(item => item.UnitId), cancellationToken);
        return found
            .Select(item => new ItemOption(item.Id, item.Code, item.Name, item.UnitId, item.UnitId is { } unitId ? units.GetValueOrDefault(unitId) : null))
            .ToList();
    }
}
