using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Dashboard;

/// <summary>
/// What the dashboard shows of the working company (docs/adr/0064): figures only, each part read the way its own list reads it, and each part there only for a person who may open that list.
/// A part the person may not see is null, which is not the same as a part with nothing in it. No supplier is named: suppliers are counted.
/// </summary>
/// <param name="Rfqs">For whoever may view RFQs: those of the branch they work in, or of the branches they may use while none is chosen.</param>
/// <param name="Customers">For whoever may view customers, as far as the company's branch-wise choice lets them see.</param>
/// <param name="Suppliers">For whoever may view suppliers, as far as the company's branch-wise choice lets them see.</param>
/// <param name="Items">For whoever may view items, which belong to the company.</param>
/// <param name="Growth">How the customers, suppliers and items the person may see came to be as many as they are, day by day; null for a person who may see none of the three.</param>
public sealed record DashboardSummary(DashboardRfqs? Rfqs, DashboardCustomers? Customers, DashboardSuppliers? Suppliers, DashboardItems? Items, DashboardGrowth? Growth);

/// <summary>Where the RFQs stand, and the ones made last.</summary>
/// <param name="AwaitingMyApproval">The waiting ones that were submitted to a role the person holds: what they themselves are asked to approve or return.</param>
/// <param name="Latest">The RFQs made last, newest first, at most <see cref="GetDashboardSummaryHandler.LatestRfqs"/>.</param>
public sealed record DashboardRfqs(int Draft, int Submitted, int Returned, int Approved, int Sent, int AwaitingMyApproval, IReadOnlyList<DashboardRfq> Latest);

/// <summary>An RFQ as the dashboard lists it. Its customer is shown by ID and name, as the RFQ list shows it.</summary>
/// <param name="Status">One of <c>draft</c>, <c>submitted</c>, <c>returned</c>, <c>approved</c>, <c>sent</c>.</param>
public sealed record DashboardRfq(long Id, string Number, string Status, string CustomerCode, string CustomerName, string? Title, DateTimeOffset CreatedAt);

public sealed record DashboardCustomers(int Total, int Active);

/// <summary>How many suppliers there are and where they are, never who they are.</summary>
/// <param name="Manufacturers">Those that are manufacturers (docs/adr/0063).</param>
/// <param name="ManufacturerCategoryId">The category that makes a supplier a manufacturer, for a link to the supplier list filtered by it; null when the company has none.</param>
/// <param name="WithoutCountry">Those with no country set, which <paramref name="ByCountry"/> therefore leaves out.</param>
/// <param name="ByCountry">Every country that has suppliers, the one with most first.</param>
/// <param name="WithoutCategory">Those of no category, which <paramref name="ByCategory"/> therefore leaves out.</param>
/// <param name="ByCategory">Every supplier category that has suppliers, the one with most first.</param>
public sealed record DashboardSuppliers(
    int Total,
    int Active,
    int Manufacturers,
    long? ManufacturerCategoryId,
    int WithoutCountry,
    IReadOnlyList<DashboardCountryCount> ByCountry,
    int WithoutCategory,
    IReadOnlyList<DashboardCategoryCount> ByCategory);

/// <summary>A supplier category and how many suppliers are of it.</summary>
public sealed record DashboardCategoryCount(long Id, string Name, int Count);

/// <param name="Name">The country's name; its code where the country is not in the list of countries.</param>
public sealed record DashboardCountryCount(string Code, string Name, int Count);

/// <summary>How many items there are, how they are sorted into the main groups, and how many of them name who supplies and who makes them.</summary>
/// <param name="WithSuppliers">The items that name at least one supplier.</param>
/// <param name="WithManufacturers">The items that name at least one manufacturer.</param>
/// <param name="WithoutGroup">The items listed under no group the company has, which <paramref name="ByMainGroup"/> therefore leaves out.</param>
/// <param name="ByMainGroup">Every main group that has items (its own and those of its sub groups), the one with most first.</param>
public sealed record DashboardItems(int Total, int Active, int MainGroups, int SubGroups, int WithSuppliers, int WithManufacturers, int WithoutGroup, IReadOnlyList<DashboardGroupCount> ByMainGroup);

public sealed record DashboardGroupCount(long Id, string Number, string Description, int Count);

/// <summary>
/// How many of the records there are today were already there at the end of each of the last days: what a graph draws as the lists filling up. It counts today's records by the day they
/// were made, so a record deleted since is in none of them, and the last day is what the figures say. A day is the company's own day (its time zone; UTC when it has none).
/// </summary>
/// <param name="Days">The last <see cref="GetDashboardSummaryHandler.GrowthDays"/> days, oldest first, the last being today.</param>
public sealed record DashboardGrowth(IReadOnlyList<DashboardGrowthDay> Days);

/// <param name="Customers">Null for a person who may not view customers; so the others.</param>
public sealed record DashboardGrowthDay(DateOnly Date, int? Customers, int? Suppliers, int? Items);

public sealed record GetDashboardSummaryQuery : IQuery<DashboardSummary>;

/// <summary>
/// Counts what the person may see. Nothing here is a second way into a list: RFQs come through the platform's own branch filter, customers and suppliers through <see cref="BranchReach"/>, items and
/// groups are the company's, and a part is read only when the person holds the View right of its list. A manufacturer is told from another supplier by <see cref="Manufacturers"/> and nowhere else.
/// </summary>
internal sealed class GetDashboardSummaryHandler(IAdministrationDb db, BranchReach reach, ICallerSecurity caller, IOrgContext org, TimeProvider time)
    : IHandler<GetDashboardSummaryQuery, DashboardSummary>
{
    /// <summary>How many of the newest RFQs are listed.</summary>
    public const int LatestRfqs = 5;

    /// <summary>How many days the growth of the lists goes back, today included.</summary>
    public const int GrowthDays = 14;

    public async Task<Result<DashboardSummary>> HandleAsync(GetDashboardSummaryQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        var customers = me.Allows(PermissionCodes.Operations.Basic.Customers.Customer.View) ? await CustomersAsync(cancellationToken) : null;
        var suppliers = me.Allows(PermissionCodes.Operations.Basic.Suppliers.Supplier.View) ? await SuppliersAsync(cancellationToken) : null;
        var items = me.Allows(PermissionCodes.Procurement.Basic.Items.Item.View) ? await ItemsAsync(cancellationToken) : null;

        return new DashboardSummary(
            me.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.View) ? await RfqsAsync(me, cancellationToken) : null,
            customers,
            suppliers,
            items,
            await GrowthAsync(customers, suppliers, items, cancellationToken));
    }

    /// <summary>
    /// The growth of the lists the person may see, each read exactly as its figure was (the same rows, so the last day is the figure). The days are the company's own: the end of a day is
    /// midnight by the company's clock.
    /// </summary>
    private async Task<DashboardGrowth?> GrowthAsync(DashboardCustomers? customers, DashboardSuppliers? suppliers, DashboardItems? items, CancellationToken cancellationToken)
    {
        if (customers is null && suppliers is null && items is null)
        {
            return null;
        }

        var zone = await CompanyZoneAsync(cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);
        var days = Enumerable.Range(0, GrowthDays).Select(index => today.AddDays(index - (GrowthDays - 1))).ToList();

        // The moment each day ends: the first moment of the next one, by the company's clock.
        var ends = days.Select(day => EndOf(day, zone)).ToList();

        var customersAt = customers is null ? null : await ThereAtAsync((await reach.VisibleAsync<Customer>(includeDeleted: false, cancellationToken)).AsNoTracking(), customers.Total, ends, cancellationToken);
        var suppliersAt = suppliers is null ? null : await ThereAtAsync((await reach.VisibleAsync<Supplier>(includeDeleted: false, cancellationToken)).AsNoTracking(), suppliers.Total, ends, cancellationToken);
        var itemsAt = items is null ? null : await ThereAtAsync(db.Items.AsNoTracking(), items.Total, ends, cancellationToken);

        return new DashboardGrowth([.. days.Select((day, index) => new DashboardGrowthDay(day, customersAt?[index], suppliersAt?[index], itemsAt?[index]))]);
    }

    /// <summary>The company's time zone, as the name it was given says; UTC when it has none, or one this server does not know.</summary>
    private async Task<TimeZoneInfo> CompanyZoneAsync(CancellationToken cancellationToken)
    {
        var companyId = org.CompanyId;
        var name = await db.Companies.AsNoTracking().Where(company => company.Id == companyId).Select(company => company.TimeZone).FirstOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(name))
        {
            return TimeZoneInfo.Utc;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone) ? zone : TimeZoneInfo.Utc;
    }

    private static DateTimeOffset EndOf(DateOnly day, TimeZoneInfo zone)
    {
        var nextMidnight = day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

        // A midnight the clocks skip over (a change to summer time at that very hour) is taken as the moment they jump to.
        if (zone.IsInvalidTime(nextMidnight))
        {
            nextMidnight = nextMidnight.AddHours(1);
        }

        return new DateTimeOffset(nextMidnight, zone.GetUtcOffset(nextMidnight)).ToUniversalTime();
    }

    /// <summary>
    /// How many of these rows were there at each of these moments. Most days nothing is added, so the rows made before the first moment are counted first: when that is all of them, every day
    /// is the total and nothing more is asked.
    /// </summary>
    private static async Task<int[]> ThereAtAsync<T>(IQueryable<T> rows, int total, List<DateTimeOffset> ends, CancellationToken cancellationToken)
        where T : AuditableEntity
    {
        var counts = new int[ends.Count];
        var first = ends[0];
        counts[0] = await rows.CountAsync(row => row.CreatedAt < first, cancellationToken);
        for (var index = 1; index < ends.Count; index++)
        {
            if (counts[index - 1] >= total)
            {
                counts[index] = total;
                continue;
            }

            var end = ends[index];
            counts[index] = await rows.CountAsync(row => row.CreatedAt < end, cancellationToken);
        }

        return counts;
    }

    private async Task<DashboardRfqs> RfqsAsync(SecuritySnapshot me, CancellationToken cancellationToken)
    {
        var byStatus = (await db.Rfqs.AsNoTracking()
                .GroupBy(rfq => rfq.Status)
                .Select(group => new { Status = group.Key, Count = group.Count() })
                .ToListAsync(cancellationToken))
            .ToDictionary(group => group.Status, group => group.Count);

        // Nobody is asked by a role they do not hold; a person with no roles is asked nothing.
        var roles = me.RoleIds.ToList();
        var awaiting = roles.Count == 0
            ? 0
            : await db.Rfqs.AsNoTracking().CountAsync(rfq => rfq.Status == RfqStatus.Submitted && rfq.ApproverRoleId != null && roles.Contains(rfq.ApproverRoleId.Value), cancellationToken);

        var latest = await db.Rfqs.AsNoTracking()
            .OrderByDescending(rfq => rfq.CreatedAt).ThenByDescending(rfq => rfq.Id)
            .Take(LatestRfqs)
            .Select(rfq => new { rfq.Id, rfq.Number, rfq.Status, rfq.CustomerId, rfq.Title, rfq.CreatedAt })
            .ToListAsync(cancellationToken);

        // The customers are read apart, whichever branch added them and deleted ones included: an RFQ shows the customer it has.
        var customers = await RfqReads.CustomersAsync(db, latest.Select(rfq => rfq.CustomerId), cancellationToken);

        return new DashboardRfqs(
            byStatus.GetValueOrDefault(RfqStatus.Draft),
            byStatus.GetValueOrDefault(RfqStatus.Submitted),
            byStatus.GetValueOrDefault(RfqStatus.Returned),
            byStatus.GetValueOrDefault(RfqStatus.Approved),
            byStatus.GetValueOrDefault(RfqStatus.Sent),
            awaiting,
            [
                .. latest.Select(rfq => new DashboardRfq(
                    rfq.Id,
                    rfq.Number,
                    RfqErrorsOf.Wire(rfq.Status),
                    customers.GetValueOrDefault(rfq.CustomerId)?.Code ?? string.Empty,
                    customers.GetValueOrDefault(rfq.CustomerId)?.Name ?? string.Empty,
                    rfq.Title,
                    rfq.CreatedAt)),
            ]);
    }

    private async Task<DashboardCustomers> CustomersAsync(CancellationToken cancellationToken)
    {
        var customers = (await reach.VisibleAsync<Customer>(includeDeleted: false, cancellationToken)).AsNoTracking();
        return new DashboardCustomers(
            await customers.CountAsync(cancellationToken),
            await customers.CountAsync(customer => customer.IsActive, cancellationToken));
    }

    private async Task<DashboardSuppliers> SuppliersAsync(CancellationToken cancellationToken)
    {
        var suppliers = (await reach.VisibleAsync<Supplier>(includeDeleted: false, cancellationToken)).AsNoTracking();
        var total = await suppliers.CountAsync(cancellationToken);
        var active = await suppliers.CountAsync(supplier => supplier.IsActive, cancellationToken);
        var manufacturers = await Manufacturers.Among(db, suppliers).CountAsync(cancellationToken);

        var perCountry = await suppliers
            .Where(supplier => supplier.CountryCode != null)
            .GroupBy(supplier => supplier.CountryCode!)
            .Select(group => new { Code = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        // The names are read apart, deleted countries included: a supplier keeps the country it was given.
        var codes = perCountry.Select(country => country.Code).ToList();
        var names = await db.CountriesIncludingDeleted().AsNoTracking()
            .Where(country => codes.Contains(country.Code))
            .Select(country => new { country.Code, country.Name })
            .ToListAsync(cancellationToken);
        var nameOf = names.GroupBy(country => country.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First().Name, StringComparer.OrdinalIgnoreCase);

        var byCountry = perCountry
            .Select(country => new DashboardCountryCount(country.Code, nameOf.GetValueOrDefault(country.Code, country.Code), country.Count))
            .OrderByDescending(country => country.Count).ThenBy(country => country.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var perCategory = await suppliers
            .Where(supplier => supplier.SupplierCategoryId != null)
            .GroupBy(supplier => supplier.SupplierCategoryId!.Value)
            .Select(group => new { Id = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        // The names are read apart, deleted categories included: a supplier keeps the category it was given.
        var categoryIds = perCategory.Select(category => category.Id).ToList();
        var categoryNames = await db.SupplierCategoriesIncludingDeleted().AsNoTracking()
            .Where(category => categoryIds.Contains(category.Id))
            .ToDictionaryAsync(category => category.Id, category => category.Name, cancellationToken);
        var byCategory = perCategory
            .Select(category => new DashboardCategoryCount(category.Id, categoryNames.GetValueOrDefault(category.Id, string.Empty), category.Count))
            .OrderByDescending(category => category.Count).ThenBy(category => category.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new DashboardSuppliers(
            total,
            active,
            manufacturers,
            await Manufacturers.CategoryIdAsync(db, cancellationToken),
            total - byCountry.Sum(country => country.Count),
            byCountry,
            total - byCategory.Sum(category => category.Count),
            byCategory);
    }

    private async Task<DashboardItems> ItemsAsync(CancellationToken cancellationToken)
    {
        var items = db.Items.AsNoTracking();
        var total = await items.CountAsync(cancellationToken);
        var active = await items.CountAsync(item => item.IsActive, cancellationToken);
        var withSuppliers = await items.CountAsync(item => db.ItemSuppliers.Any(link => link.ItemId == item.Id && !link.IsDeleted), cancellationToken);
        var withManufacturers = await items.CountAsync(item => db.ItemManufacturers.Any(link => link.ItemId == item.Id && !link.IsDeleted), cancellationToken);

        // An item is listed under a main group or a sub group (docs/adr/0056); a main group counts the items of its sub groups as its own, as the item list's filter does.
        var groups = await db.ProductGroups.AsNoTracking()
            .Where(group => group.Level != ProductGroupLevel.Product)
            .Select(group => new { group.Id, group.Level, group.ParentId, group.Number, group.Description })
            .ToListAsync(cancellationToken);
        var perGroup = await items
            .Where(item => item.ProductGroupId != null)
            .GroupBy(item => item.ProductGroupId!.Value)
            .Select(group => new { GroupId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var groupOf = groups.ToDictionary(group => group.Id);
        var perMain = new Dictionary<long, int>();
        foreach (var count in perGroup)
        {
            if (!groupOf.TryGetValue(count.GroupId, out var group))
            {
                continue;
            }

            var main = group.Level == ProductGroupLevel.Main ? group.Id : group.ParentId;
            if (main is { } mainId && groupOf.ContainsKey(mainId))
            {
                perMain[mainId] = perMain.GetValueOrDefault(mainId) + count.Count;
            }
        }

        var byMainGroup = perMain
            .Select(entry => new DashboardGroupCount(entry.Key, groupOf[entry.Key].Number, groupOf[entry.Key].Description, entry.Value))
            .OrderByDescending(group => group.Count).ThenBy(group => group.Number, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new DashboardItems(
            total,
            active,
            groups.Count(group => group.Level == ProductGroupLevel.Main),
            groups.Count(group => group.Level == ProductGroupLevel.Sub),
            withSuppliers,
            withManufacturers,
            total - byMainGroup.Sum(group => group.Count),
            byMainGroup);
    }
}
