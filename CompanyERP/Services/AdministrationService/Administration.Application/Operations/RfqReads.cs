using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>Which RFQs a list shows, by where they stand. <c>All</c> is everything that is not deleted.</summary>
internal enum RfqStatusFilter
{
    All,
    Draft,
    Submitted,
    Returned,
    Approved,
    Sent,
    Deleted,
}

internal static class RfqStatusFilters
{
    /// <summary>Nothing, blank and "all" mean everything not deleted. The words are not case-sensitive. Anything else is not a status.</summary>
    public static bool TryParse(string? value, out RfqStatusFilter filter)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "" or "all":
                filter = RfqStatusFilter.All;
                return true;
            case "draft":
                filter = RfqStatusFilter.Draft;
                return true;
            case "submitted":
                filter = RfqStatusFilter.Submitted;
                return true;
            case "returned":
                filter = RfqStatusFilter.Returned;
                return true;
            case "approved":
                filter = RfqStatusFilter.Approved;
                return true;
            case "sent":
                filter = RfqStatusFilter.Sent;
                return true;
            case "deleted":
                filter = RfqStatusFilter.Deleted;
                return true;
            default:
                filter = RfqStatusFilter.All;
                return false;
        }
    }

    public static RfqStatusFilter Of(string? value) => TryParse(value, out var filter) ? filter : RfqStatusFilter.All;
}

/// <summary>What the list reads of an RFQ itself, before the names and counts that are read apart are added.</summary>
internal sealed record RfqRow(
    long Id,
    string Number,
    RfqStatus Status,
    long CustomerId,
    string? CustomerRfqNumber,
    DateOnly? RfqDate,
    string? Title,
    string CreatedByName,
    DateTimeOffset CreatedAt,
    long BranchId,
    bool IsDeleted,
    uint Version);

internal sealed class ListRfqsHandler(IAdministrationDb db) : IHandler<ListRfqsQuery, PagedResult<RfqSummary>>
{
    public async Task<Result<PagedResult<RfqSummary>>> HandleAsync(ListRfqsQuery query, CancellationToken cancellationToken)
    {
        var status = RfqStatusFilters.Of(query.Status);
        var rows = (status == RfqStatusFilter.Deleted ? db.RfqsIncludingDeleted() : db.Rfqs).AsNoTracking();
        rows = status switch
        {
            RfqStatusFilter.Draft => rows.Where(row => row.Status == RfqStatus.Draft),
            RfqStatusFilter.Submitted => rows.Where(row => row.Status == RfqStatus.Submitted),
            RfqStatusFilter.Returned => rows.Where(row => row.Status == RfqStatus.Returned),
            RfqStatusFilter.Approved => rows.Where(row => row.Status == RfqStatus.Approved),
            RfqStatusFilter.Sent => rows.Where(row => row.Status == RfqStatus.Sent),
            RfqStatusFilter.Deleted => rows.Where(row => row.IsDeleted),
            _ => rows,
        };

        if (query.CustomerId is { } customerId)
        {
            rows = rows.Where(row => row.CustomerId == customerId);
        }

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            // The customers are looked up apart: reading them with their deleted ones lifts a filter for the whole query, which must not reach the RFQs.
            var pattern = ListSupport.ContainsPattern(term);
            var customerIds = await db.AcrossBranches<Customer>(includeDeleted: true).AsNoTracking()
                .Where(customer => EF.Functions.Like(SqlText.Lower(customer.Code), pattern, ListSupport.LikeEscape) || EF.Functions.Like(SqlText.Lower(customer.Name), pattern, ListSupport.LikeEscape))
                .Select(customer => customer.Id)
                .ToListAsync(cancellationToken);

            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Number), pattern, ListSupport.LikeEscape)
                || (row.Title != null && EF.Functions.Like(SqlText.Lower(row.Title), pattern, ListSupport.LikeEscape))
                || (row.CustomerRfqNumber != null && EF.Functions.Like(SqlText.Lower(row.CustomerRfqNumber), pattern, ListSupport.LikeEscape))
                || (row.BuyerName != null && EF.Functions.Like(SqlText.Lower(row.BuyerName), pattern, ListSupport.LikeEscape))
                || customerIds.Contains(row.CustomerId));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "title" => rows.OrderedBy(row => SqlText.Lower(row.Title ?? string.Empty), descending),
            "status" => rows.OrderedBy(row => row.Status, descending),
            "createdby" => rows.OrderedBy(row => SqlText.Lower(row.CreatedByName), descending),
            "createdat" => rows.OrderedBy(row => row.CreatedAt, descending),
            "deletedat" => rows.OrderedBy(row => row.DeletedAt, descending),

            // The number is the year and a running number to five digits; a longer one (after 99999 in a year) is the later one, so the length comes first.
            _ => descending
                ? rows.OrderByDescending(row => row.Number.Length).ThenByDescending(row => row.Number).ThenByDescending(row => row.Id)
                : rows.OrderBy(row => row.Number.Length).ThenBy(row => row.Number).ThenBy(row => row.Id),
        };

        var page = await ListSupport.PageAsync(
            ordered.Select(row => new RfqRow(
                row.Id,
                row.Number,
                row.Status,
                row.CustomerId,
                row.CustomerRfqNumber,
                row.RfqDate,
                row.Title,
                row.CreatedByName,
                row.CreatedAt,
                row.BranchId,
                row.IsDeleted,
                EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);

        // What the rows say beyond their own columns is read apart, for the rows of this page only.
        var rowIds = page.Items.Select(item => item.Id).ToList();
        var lineCounts = await db.RfqLines.AsNoTracking()
            .Where(line => rowIds.Contains(line.RfqId))
            .GroupBy(line => line.RfqId)
            .Select(group => new { RfqId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.RfqId, group => group.Count, cancellationToken);
        var customers = await RfqReads.CustomersAsync(db, page.Items.Select(item => item.CustomerId), cancellationToken);
        var branches = await db.BranchNamesAsync(page.Items.Select(item => item.BranchId), cancellationToken);

        var items = page.Items
            .Select(item => new RfqSummary(
                item.Id,
                item.Number,
                RfqErrorsOf.Wire(item.Status),
                item.CustomerId,
                customers.GetValueOrDefault(item.CustomerId)?.Code ?? string.Empty,
                customers.GetValueOrDefault(item.CustomerId)?.Name ?? string.Empty,
                item.CustomerRfqNumber,
                item.RfqDate,
                item.Title,
                item.CreatedByName,
                item.CreatedAt,
                lineCounts.GetValueOrDefault(item.Id),
                item.BranchId,
                branches.GetValueOrDefault(item.BranchId, string.Empty),
                item.IsDeleted,
                item.Version))
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class GetRfqHandler(IAdministrationDb db, RfqDetails details) : IHandler<GetRfqQuery, RfqDetail>
{
    public async Task<Result<RfqDetail>> HandleAsync(GetRfqQuery query, CancellationToken cancellationToken)
    {
        var rows = query.IncludeDeleted ? db.RfqsIncludingDeleted() : db.Rfqs;
        var rfq = await rows.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (rfq is null)
        {
            return RfqErrorsOf.NotFound;
        }

        var version = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => EF.Property<uint>(candidate, OperationsReads.VersionColumn))
            .FirstAsync(cancellationToken);
        return await details.OfAsync(rfq, version, cancellationToken);
    }
}

internal sealed record CustomerRef(string Code, string Name);

/// <summary>The suppliers an enquiry for a line goes to, for one whose item or manufacturer has just been chosen: by ID and name, as the lines that are saved show them.</summary>
internal sealed class GetRfqItemSuppliersHandler(IAdministrationDb db, SupplierResolver resolver) : IHandler<GetRfqItemSuppliersQuery, RfqLineSupply>
{
    public async Task<Result<RfqLineSupply>> HandleAsync(GetRfqItemSuppliersQuery query, CancellationToken cancellationToken)
    {
        if (!await db.Items.AnyAsync(item => item.Id == query.ItemId, cancellationToken))
        {
            return ItemErrors.NotFound;
        }

        IReadOnlyList<RfqLineExtra>? details = query.ManufacturerNumber is null ? null : [new RfqLineExtra(ManufacturerNames.NumberDetail, query.ManufacturerNumber)];
        var supply = await RfqReads.SupplyAsync(db, resolver, [new LineToSupply(query.ItemId, query.ItemId, query.ManufacturerName, details)], cancellationToken);
        return supply.TryGetValue(query.ItemId, out var found) ? found : new RfqLineSupply(null, [], []);
    }
}

internal static class RfqReads
{
    /// <summary>The lines that name an item, as the question who each is asked of.</summary>
    public static List<LineToSupply> ToSupply(IEnumerable<RfqLine> lines) =>
        [.. lines.Where(line => line.ItemId is not null).Select(line => new LineToSupply(line.Id, line.ItemId!.Value, line.ManufacturerName, line.Extras()))];

    /// <summary>The suppliers each of these lines is asked of, by line, with their names. Who they are is <see cref="SupplierResolver"/>'s question; this only names them.</summary>
    public static async Task<IReadOnlyDictionary<long, RfqLineSupply>> SupplyAsync(IAdministrationDb db, SupplierResolver resolver, IReadOnlyCollection<LineToSupply> lines, CancellationToken cancellationToken)
    {
        var resolved = await resolver.ResolveLinesAsync(lines, cancellationToken);
        var suppliers = await SuppliersAsync(db, resolved.Values.SelectMany(resolution => resolution.Suppliers.Select(supplier => supplier.Id)), cancellationToken);
        return resolved.ToDictionary(
            entry => entry.Key,
            entry => new RfqLineSupply(
                entry.Value.Basis,
                [.. entry.Value.Suppliers.Select(supplier => suppliers.GetValueOrDefault(supplier.Id) ?? new RfqSupplierDetail(supplier.Id, supplier.Code, string.Empty))],
                entry.Value.ManufacturerSupplierIds));
    }

    /// <summary>The ID and name of these suppliers, whichever branch added them and deleted ones included: what names a supplier once goes on naming it. Nothing else of a supplier is read here.</summary>
    public static async Task<IReadOnlyDictionary<long, RfqSupplierDetail>> SuppliersAsync(IAdministrationDb db, IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        return wanted.Count == 0
            ? new Dictionary<long, RfqSupplierDetail>()
            : await db.AcrossBranches<Supplier>(includeDeleted: true).AsNoTracking()
                .Where(supplier => wanted.Contains(supplier.Id))
                .Select(supplier => new RfqSupplierDetail(supplier.Id, supplier.Code, supplier.Name))
                .ToDictionaryAsync(supplier => supplier.Id, cancellationToken);
    }

    /// <summary>The ID and name of these customers, whichever branch added them and deleted ones included: an RFQ shows the customer it has.</summary>
    public static async Task<IReadOnlyDictionary<long, CustomerRef>> CustomersAsync(IAdministrationDb db, IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        return await db.AcrossBranches<Customer>(includeDeleted: true).AsNoTracking()
            .Where(customer => wanted.Contains(customer.Id))
            .ToDictionaryAsync(customer => customer.Id, customer => new CustomerRef(customer.Code, customer.Name), cancellationToken);
    }

    /// <summary>The certificates each of these lines asks for, by line, by code. A certificate is named whether or not it is still offered.</summary>
    public static async Task<IReadOnlyDictionary<long, IReadOnlyList<RfqLineCertificateDetail>>> LineCertificatesAsync(IAdministrationDb db, List<long> lineIds, CancellationToken cancellationToken)
    {
        if (lineIds.Count == 0)
        {
            return new Dictionary<long, IReadOnlyList<RfqLineCertificateDetail>>();
        }

        var links = await db.RfqLineCertificates.AsNoTracking()
            .Where(link => lineIds.Contains(link.RfqLineId))
            .Select(link => new { link.RfqLineId, link.CertificateId })
            .ToListAsync(cancellationToken);
        if (links.Count == 0)
        {
            return new Dictionary<long, IReadOnlyList<RfqLineCertificateDetail>>();
        }

        var wanted = links.Select(link => link.CertificateId).Distinct().ToList();
        var named = await db.ProductCertificatesIncludingDeleted().AsNoTracking()
            .Where(certificate => wanted.Contains(certificate.Id))
            .Select(certificate => new RfqLineCertificateDetail(certificate.Id, certificate.Code, certificate.Name))
            .ToDictionaryAsync(certificate => certificate.Id, cancellationToken);

        return links.GroupBy(link => link.RfqLineId).ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<RfqLineCertificateDetail>)[.. group.Select(link => named.GetValueOrDefault(link.CertificateId))
                .OfType<RfqLineCertificateDetail>()
                .OrderBy(certificate => certificate.Code, StringComparer.OrdinalIgnoreCase)]);
    }

    public static async Task<RfqDetail> DetailAsync(IAdministrationDb db, SupplierResolver suppliers, CompanyERP.Contracts.Security.SecuritySnapshot? caller, Rfq rfq, uint version, CancellationToken cancellationToken)
    {
        var id = rfq.Id;

        var lines = await db.RfqLines.AsNoTracking()
            .Where(line => line.RfqId == id)
            .OrderBy(line => line.SortOrder).ThenBy(line => line.Id)
            .ToListAsync(cancellationToken);

        // Items and units are named whether or not they are still offered, and read apart from the lines: "including deleted" applies to a whole query.
        var itemIds = lines.Select(line => line.ItemId).OfType<long>().Distinct().ToList();
        var items = itemIds.Count == 0
            ? new Dictionary<long, (string Code, string Name)>()
            : await db.ItemsIncludingDeleted().AsNoTracking()
                .Where(item => itemIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => (item.Code, item.Name), cancellationToken);
        var unitIds = lines.Select(line => line.UnitId).OfType<long>().Distinct().ToList();
        var units = unitIds.Count == 0
            ? new Dictionary<long, (string Code, string Name)>()
            : await db.UnitsOfMeasureIncludingDeleted().AsNoTracking()
                .Where(unit => unitIds.Contains(unit.Id))
                .ToDictionaryAsync(unit => unit.Id, unit => (unit.Code, unit.Name), cancellationToken);
        var resolved = await SupplyAsync(db, suppliers, ToSupply(lines), cancellationToken);
        var certificates = await LineCertificatesAsync(db, [.. lines.Select(line => line.Id)], cancellationToken);

        // A line that has no item yet is going to be given one, and the manufacturer its file names for it is what the item starts with: found here, in the words the company knows its
        // manufacturers by, exactly as the lines that ask for a new item find it (an RFQ that has all its items reads nothing more).
        var makers = await ManufacturerLookup.CreateAsync(
            db,
            lines.Where(line => line.ItemId is null).Select(line => ((string?)line.ManufacturerName, (IReadOnlyList<RfqLineExtra>?)line.Extras())),
            activeOnly: true,
            cancellationToken);

        var files = await db.RfqFiles.AsNoTracking()
            .Where(file => file.RfqId == id)
            .OrderBy(file => file.Id)
            .Select(file => new RfqFileDetail(file.Id, file.FileName, file.ContentType, file.SizeBytes))
            .ToListAsync(cancellationToken);

        var import = await db.RfqImports.AsNoTracking().Where(candidate => candidate.RfqId == id).OrderByDescending(candidate => candidate.Id).FirstOrDefaultAsync(cancellationToken);
        var customers = await CustomersAsync(db, [rfq.CustomerId], cancellationToken);
        var branches = await db.BranchNamesAsync([rfq.BranchId], cancellationToken);
        var customer = customers.GetValueOrDefault(rfq.CustomerId);

        return new RfqDetail(
            rfq.Id,
            rfq.Number,
            RfqErrorsOf.Wire(rfq.Status),
            rfq.IsChangeable,
            rfq.CustomerId,
            customer?.Code ?? string.Empty,
            customer?.Name ?? string.Empty,
            rfq.CustomerRfqNumber,
            rfq.RfqDate,
            rfq.Title,
            rfq.BuyerName,
            rfq.BuyerEmail,
            rfq.Currency,
            rfq.Incoterm,
            rfq.IncotermPlace,
            rfq.ShipTo,
            rfq.Remarks,
            rfq.CreatedByName,
            rfq.ApproverRoleName,
            rfq.ReturnReason,
            rfq.StatusChangedAt,
            rfq.StatusChangedByName,
            rfq.Status == RfqStatus.Submitted && rfq.ApproverRoleId is { } approver && caller is not null && caller.HoldsRole(approver),
            await RfqReadiness.ProblemsAsync(db, rfq, cancellationToken),
            [.. lines.Select((line, position) => new RfqLineDetail(
                line.Id,
                position + 1,
                line.CustomerLineReference,
                line.ItemId,
                line.ItemId is { } itemId ? items.GetValueOrDefault(itemId).Code : null,
                line.ItemId is { } named ? items.GetValueOrDefault(named).Name : null,
                line.CustomerMaterialNumber,
                line.Description,
                line.Quantity,
                line.UnitId,
                line.UnitId is { } unitId ? units.GetValueOrDefault(unitId).Code : null,
                line.UnitId is { } unit ? units.GetValueOrDefault(unit).Name : null,
                line.RequiredDate,
                line.Specification,
                line.ManufacturerName,
                line.PartNumber,
                line.Extras(),
                resolved.GetValueOrDefault(line.Id),
                certificates.GetValueOrDefault(line.Id, []),
                line.ItemId is null ? makers.Single(line.ManufacturerName, line.Extras()) : null))],
            files,
            import is null ? null : RfqImportErrors.Detail(import),
            rfq.BranchId,
            branches.GetValueOrDefault(rfq.BranchId, string.Empty),
            rfq.IsDeleted,
            rfq.CreatedAt,
            rfq.ModifiedAt,
            version,
            await RfqBidReads.BidAsync(db, id, rfq.IsDeleted, cancellationToken),
            rfq.RfqTypeId,
            rfq.RfqTypeId is { } typeId
                ? await db.RfqTypesIncludingDeleted().AsNoTracking().Where(type => type.Id == typeId).Select(type => type.Code + " · " + type.Name).FirstOrDefaultAsync(cancellationToken)
                : null);
    }
}
