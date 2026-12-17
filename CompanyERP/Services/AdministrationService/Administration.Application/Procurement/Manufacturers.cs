using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>A manufacturer as a dropdown needs it: its ID and name, and its country, which tell two of one name apart.</summary>
public sealed record ManufacturerOption(long Id, string Code, string Name, string? CountryCode);

/// <param name="Search">Active manufacturers whose ID, name or other name contains it.</param>
/// <param name="Ids">These manufacturers whatever their status (a form that already holds one asks for its label); with no search, only these.</param>
/// <param name="Take">At most this many found by the search, never more than 50.</param>
public sealed record ListManufacturerOptionsQuery(string? Search = null, IReadOnlyList<long>? Ids = null, int? Take = null) : IQuery<IReadOnlyList<ManufacturerOption>>;

/// <summary>
/// The one place that knows what a manufacturer is (docs/adr/0063): a supplier of the company's Manufacturer category (<see cref="SupplierCategory.ManufacturerCode"/>). The connections that used to name a
/// manufacturer (an item's manufacturers, a supplier's "deals in" list, what a supplier is approved for, a manufacturer's other names) name the supplier by its id. A manufacturer is found whichever branch keeps
/// its record: it belongs to the item and the customer's RFQ as much as to the branch that made it, and a person who picks one is not shown who else the branch has.
/// </summary>
internal static class Manufacturers
{
    /// <summary>The most a search answers.</summary>
    public const int MaxTake = 50;

    /// <summary>The most manufacturers named by id that are answered at once.</summary>
    public const int MaxIds = 100;

    /// <summary>The id of the working company's Manufacturer category; null when the company has none (a company is made with it, and it is never deleted).</summary>
    public static async Task<long?> CategoryIdAsync(IAdministrationDb db, CancellationToken cancellationToken) =>
        await db.SupplierCategories.AsNoTracking()
            .Where(category => category.NormalizedCode == SupplierCategory.ManufacturerCode)
            .Select(category => (long?)category.Id)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// The suppliers of the working company that are manufacturers, whichever branch keeps the record; deleted ones only when asked. The category is judged by the same query, so that nothing here can
    /// answer another supplier.
    /// </summary>
    public static IQueryable<Supplier> Query(IAdministrationDb db, bool includeDeleted = false) => Among(db, db.AcrossBranches<Supplier>(includeDeleted));

    /// <summary>
    /// Those of these suppliers that are manufacturers: for whoever counts the manufacturers among the suppliers a person may see (the dashboard), where <see cref="Query"/>, which reaches every
    /// branch, would count more than the person's own list shows. The category is judged by the same query.
    /// </summary>
    public static IQueryable<Supplier> Among(IAdministrationDb db, IQueryable<Supplier> suppliers)
    {
        var categories = db.SupplierCategories;
        return suppliers.Where(supplier => supplier.SupplierCategoryId != null
            && categories.Any(category => category.Id == supplier.SupplierCategoryId && category.NormalizedCode == SupplierCategory.ManufacturerCode));
    }

    /// <summary>Whether every one of these is an active manufacturer (nobody asked for is counted twice): what a manufacturer that is newly named anywhere must be.</summary>
    public static async Task<bool> AllAvailableAsync(IAdministrationDb db, IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        return wanted.Count == 0 || await Query(db).CountAsync(supplier => supplier.IsActive && wanted.Contains(supplier.Id), cancellationToken) == wanted.Count;
    }

    /// <summary>Which of these suppliers are manufacturers.</summary>
    public static async Task<HashSet<long>> AmongAsync(IAdministrationDb db, IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        return wanted.Count == 0
            ? []
            : (await Query(db).AsNoTracking().Where(supplier => wanted.Contains(supplier.Id)).Select(supplier => supplier.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>
    /// Whether the supplier is named as a manufacturer anywhere: on an item, in another supplier's list of what it deals in, or in what a supplier is approved for. Its other names do not count. A supplier
    /// that is can be switched off but neither deleted nor moved to another category.
    /// </summary>
    public static async Task<bool> IsUsedAsync(IAdministrationDb db, long supplierId, CancellationToken cancellationToken) =>
        await db.ItemManufacturers.AnyAsync(link => link.ManufacturerId == supplierId, cancellationToken)
        || await db.SupplierManufacturers.AnyAsync(link => link.ManufacturerId == supplierId && link.SupplierId != supplierId, cancellationToken)
        || await db.ItemSupplierApprovals.AnyAsync(approval => approval.ManufacturerId == supplierId, cancellationToken);
}

internal sealed class ListManufacturerOptionsHandler(IAdministrationDb db) : IHandler<ListManufacturerOptionsQuery, IReadOnlyList<ManufacturerOption>>
{
    public async Task<Result<IReadOnlyList<ManufacturerOption>>> HandleAsync(ListManufacturerOptionsQuery query, CancellationToken cancellationToken)
    {
        var take = Math.Clamp(query.Take ?? Manufacturers.MaxTake, 1, Manufacturers.MaxTake);
        var ids = (query.Ids ?? []).Distinct().Take(Manufacturers.MaxIds).ToList();
        var term = ListSupport.SearchTerm(query.Search);
        var found = new List<ManufacturerOption>();

        // What a form already holds, whatever its status, so that it can be named. A list of ids that names nobody names nobody: it is not "no list". It is manufacturers only, whoever is named: no other
        // supplier's name can be read through here.
        if (ids.Count > 0)
        {
            found.AddRange(await Manufacturers.Query(db).AsNoTracking()
                .Where(row => ids.Contains(row.Id))
                .OrderBy(row => row.NormalizedName).ThenBy(row => row.Id)
                .Select(row => new ManufacturerOption(row.Id, row.Code, row.Name, row.CountryCode))
                .ToListAsync(cancellationToken));
        }

        if (term is not null || query.Ids is null)
        {
            var rows = Manufacturers.Query(db).AsNoTracking().Where(row => row.IsActive);
            if (term is not null)
            {
                var pattern = ListSupport.ContainsPattern(term);
                var names = db.ManufacturerAliases.Where(alias => !alias.IsDeleted);
                rows = rows.Where(row =>
                    EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape)
                    || EF.Functions.Like(SqlText.Lower(row.Code), pattern, ListSupport.LikeEscape)
                    || names.Any(alias => alias.ManufacturerId == row.Id && EF.Functions.Like(SqlText.Lower(alias.Alias), pattern, ListSupport.LikeEscape)));
            }

            var matched = await rows
                .OrderBy(row => row.NormalizedName).ThenBy(row => row.Id)
                .Take(take)
                .Select(row => new ManufacturerOption(row.Id, row.Code, row.Name, row.CountryCode))
                .ToListAsync(cancellationToken);
            found.AddRange(matched.Where(option => found.TrueForAll(held => held.Id != option.Id)));
        }

        return found;
    }
}
