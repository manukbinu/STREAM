using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Application.WorkingContexts;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Exports;

/// <summary>The lists that can be printed or exported, by the name in their address.</summary>
public static class ExportLists
{
    public const string UnitsOfMeasure = "units-of-measure";

    public const string ProductCertificates = "product-certificates";
    public const string ProductGroups = "product-groups";
    public const string Items = "items";
    public const string Rfqs = "rfqs";
    public const string Suppliers = "suppliers";
    public const string SupplierQuotations = "supplier-quotations";
    public const string PriceComparisons = "price-comparisons";
    public const string CostSheets = "cost-sheets";
    public const string Proposals = "proposals";
}

/// <summary>What a list was filtered by, exactly as its screen sent it: the page is ignored (everything is taken), the sort and the search are kept.</summary>
public sealed record ListExportFilters(
    PageRequest Page,
    string? Status,
    long? ProductGroupId,
    long? ManufacturerId,
    long? CustomerId,
    string? Level = null,
    long? MainGroupId = null,
    string? CountryCode = null,
    long? SupplierCategoryId = null,
    long? RfqId = null,
    long? SupplierId = null);

/// <summary>Every row of a list, as the list itself would show them (same query, same filters, same rights over branches), as a file: <c>xlsx</c> or <c>pdf</c>; or, to print, the PDF shown in the browser.</summary>
public sealed record ExportListQuery(string List, ListExportFilters Filters, string? Format, bool Inline) : IRequest<RecordFileContent>;

/// <summary>One RFQ, with its lines, as a document: <c>xlsx</c> or <c>pdf</c>; or, to print, the PDF shown in the browser. Suppliers appear by their IDs and names.</summary>
public sealed record ExportRfqQuery(long Id, string? Format, bool Inline) : IRequest<RecordFileContent>;

internal static class ExportErrors
{
    public static readonly Error UnknownList = Error.NotFound("export.unknown_list", "That list cannot be printed or exported.");

    public static readonly Error UnknownFormat = Error.Validation("export.unknown_format", "Choose xlsx or pdf.", new Dictionary<string, string[]> { ["format"] = ["Choose xlsx or pdf."] });

    public static Error TooManyRows(long total, int most) =>
        Error.BusinessRule(
            "export.too_many_rows",
            $"This list has {total.ToString("N0", CultureInfo.InvariantCulture)} rows, more than the {most.ToString("N0", CultureInfo.InvariantCulture)} that can be printed or exported at once. Narrow it with the search or the filters.");
}

internal sealed record ExportPage(long Total, IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>One list that can be printed or exported: its title, its columns, how a row reads, and how to ask it for a page. It asks the list's own query, so nothing is filtered or permitted differently.</summary>
internal interface IListExportSource
{
    string List { get; }

    string Title { get; }

    IReadOnlyList<TableColumn> Columns { get; }

    Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken);
}

internal static class ExportText
{
    public const int PageSize = PageRequest.MaxPageSize;

    public static string Status(bool isActive, bool isDeleted) => isDeleted ? "Deleted" : isActive ? "Active" : "Inactive";

    public static string Number(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static string Date(DateOnly? value) => value?.ToString("d MMM yyyy", CultureInfo.InvariantCulture) ?? string.Empty;

    public static string Date(DateTimeOffset value) => value.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    public static string RfqStatus(string wire, bool isDeleted) => isDeleted ? "Deleted" : wire switch
    {
        "submitted" => "Waiting for approval",
        "returned" => "Returned",
        "approved" => "Approved",
        "sent" => "Sent to suppliers",
        _ => "Draft",
    };

    public static string QuotationStatus(string wire, bool isDeleted) => isDeleted ? "Deleted" : wire switch
    {
        "checked" => "Checked",
        "revision_asked" => "Revision asked",
        "supplier_to_choose" => "Supplier to choose",
        _ => "New",
    };

    public static string ComparisonStatus(string wire, bool isDeleted) => isDeleted ? "Deleted" : wire switch
    {
        "completed" => "Completed",
        "finalised" => "Finalised",
        "not_accepted" => "Not accepted",
        _ => "Draft",
    };

    public static string CostSheetStatus(string wire, bool isDeleted) => isDeleted ? "Deleted" : wire switch
    {
        "submitted" => "Waiting for approval",
        "returned" => "Returned",
        "approved" => "Approved",
        "finalised" => "Finalised",
        "not_accepted" => "Not accepted",
        _ => "Draft",
    };

    public static string ProposalStatus(string wire, bool isDeleted) => isDeleted ? "Deleted" : wire switch
    {
        "sent" => "Sent",
        "finalised" => "Finalised",
        "not_accepted" => "Not accepted",
        _ => "Draft",
    };

    /// <summary>What a document of one version of a record is called: "CS-26-00001", or "CS-26-00001-R1".</summary>
    public static string VersionName(string number, int revision) => revision == 0 ? number : string.Create(CultureInfo.InvariantCulture, $"{number}-R{revision}");

    /// <summary>"1 EUR = 1.08 USD, rate of 22 Dec 2026", or ", typed" when a person entered it.</summary>
    public static string Rate(ComparisonRateDetail rate, string? currency) =>
        $"1 {rate.Currency} = {(rate.Rate ?? 0).ToString("0.############", CultureInfo.InvariantCulture)} {currency}{(rate.ByHand ? ", typed" : rate.AsOf is { } day ? $", rate of {Date(day)}" : string.Empty)}";

    /// <summary>An amount as the screen writes it: with a comma for every thousand, and as many decimals as it has, at least two.</summary>
    public static string Amount(decimal value) => value.ToString("#,##0.00##", CultureInfo.InvariantCulture);

    /// <summary>An amount with the decimals its currency has: none for the yen, three for the Kuwaiti dinar.</summary>
    public static string Amount(decimal value, int decimals) => value.ToString(decimals == 0 ? "#,##0" : $"#,##0.{new string('0', decimals)}", CultureInfo.InvariantCulture);

    /// <summary>
    /// A unit price in the currency of a price comparison, as its window writes it. One a supplier gave in that currency has the digits the supplier gave; a converted one has those of the currency, or four
    /// when it is below 1, so that a very small price is not written as nothing.
    /// </summary>
    /// <param name="decimals">How many decimals the currency has.</param>
    public static string Price(decimal value, int decimals, bool isConverted) =>
        isConverted
            ? Amount(value, value is > 0 and < 1 ? Math.Max(decimals, PriceDigits) : decimals)
            : value.ToString($"#,##0.{new string('0', decimals)}{new string('#', Math.Max(0, PriceDigits - decimals))}", CultureInfo.InvariantCulture);

    private const int PriceDigits = 4;

    public static IReadOnlyList<string> Cells(params string?[] cells) => [.. cells.Select(cell => cell ?? string.Empty)];
}

internal sealed class UnitsExportSource(IHandler<ListUnitsOfMeasureQuery, PagedResult<UnitOfMeasureDetail>> list) : IListExportSource
{
    public string List => ExportLists.UnitsOfMeasure;

    public string Title => "Units of measure";

    public IReadOnlyList<TableColumn> Columns { get; } = [new("Code", 1), new("Name", 2), new("Other names", 3), new("Status", 1)];

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListUnitsOfMeasureQuery(page, filters.Status), cancellationToken);
        return result.IsFailure
            ? result.Error
            : new ExportPage(result.Value.TotalCount, [.. result.Value.Items.Select(unit => ExportText.Cells(unit.Code, unit.Name, string.Join(", ", unit.Aliases), ExportText.Status(unit.IsActive, unit.IsDeleted)))]);
    }
}

internal sealed class ProductCertificatesExportSource(IHandler<ListProductCertificatesQuery, PagedResult<ProductCertificateDetail>> list) : IListExportSource
{
    public string List => ExportLists.ProductCertificates;

    public string Title => "Product certificates";

    public IReadOnlyList<TableColumn> Columns { get; } = [new("Code", 1), new("Name", 2), new("Description", 3), new("Main groups", 1.5), new("Sub groups", 1.5), new("Status", 1)];

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListProductCertificatesQuery(page, filters.Status), cancellationToken);
        return result.IsFailure
            ? result.Error
            : new ExportPage(
                result.Value.TotalCount,
                [.. result.Value.Items.Select(certificate => ExportText.Cells(
                    certificate.Code,
                    certificate.Name,
                    certificate.Description,
                    certificate.MainGroups.Count == 0 && certificate.SubGroups.Count == 0 ? "Every product" : Named(certificate.MainGroups),
                    Named(certificate.SubGroups),
                    ExportText.Status(certificate.IsActive, certificate.IsDeleted)))]);
    }

    /// <summary>
    /// Groups as a row of the list on screen shows them: the first few by name, then how many more. A certificate can be for hundreds of groups, and a row taller than a page could not be
    /// printed at all.
    /// </summary>
    private static string Named(IReadOnlyList<ProductGroupReference> groups)
    {
        const int Shown = 2;
        var names = groups.Select(group => $"{group.Number} — {group.Description}");
        return groups.Count <= Shown + 1 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(Shown))} +{groups.Count - Shown} more";
    }
}

internal sealed class ProductGroupsExportSource(IHandler<ListProductGroupsQuery, PagedResult<ProductGroupDetail>> list) : IListExportSource
{
    public string List => ExportLists.ProductGroups;

    public string Title => "Product groups";

    public IReadOnlyList<TableColumn> Columns { get; } = [new("Number", 1), new("Description", 4), new("Type", 1.2), new("Main group", 1.2), new("Sub group", 1.2), new("Status", 1)];

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListProductGroupsQuery(page, filters.Status, filters.Level, filters.MainGroupId), cancellationToken);
        if (result.IsFailure)
        {
            return result.Error;
        }

        return new ExportPage(
            result.Value.TotalCount,
            [.. result.Value.Items.Select(group => ExportText.Cells(
                group.Number,
                group.Description,
                ProductGroupLevels.TryParse(group.Level, out var level) ? ProductGroupLevels.Name(level) : group.Level,
                group.MainGroup?.Number,
                group.SubGroup?.Number,
                ExportText.Status(group.IsActive, group.IsDeleted)))]);
    }
}

internal sealed class ItemsExportSource(IHandler<ListItemsQuery, PagedResult<ItemSummary>> list) : IListExportSource
{
    public string List => ExportLists.Items;

    public string Title => "Items";

    public IReadOnlyList<TableColumn> Columns { get; } =
        [new("Item ID", 1.2), new("Name", 3), new("Main group", 1.6), new("Sub group", 1.6), new("Unit", 0.8), new("Manufacturers", 1.8), new("Part numbers", 1.6), new("Status", 1)];

    /// <summary>A group as the screen words it: its number, a dash, its description.</summary>
    private static string? GroupText(ProductGroupReference? group) => group is null ? null : $"{group.Number} — {group.Description}";

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListItemsQuery(page, filters.Status, filters.ProductGroupId, filters.ManufacturerId), cancellationToken);
        return result.IsFailure
            ? result.Error
            : new ExportPage(
                result.Value.TotalCount,
                [.. result.Value.Items.Select(item => ExportText.Cells(
                    item.Code,
                    item.Name,
                    GroupText(item.MainGroup),
                    GroupText(item.SubGroup),
                    item.Unit,
                    string.Join("; ", item.Manufacturers),
                    string.Join("; ", item.PartNumbers),
                    ExportText.Status(item.IsActive, item.IsDeleted)))]);
    }
}

internal sealed class RfqsExportSource(IHandler<ListRfqsQuery, PagedResult<RfqSummary>> list) : IListExportSource
{
    public string List => ExportLists.Rfqs;

    public string Title => "RFQs";

    public IReadOnlyList<TableColumn> Columns { get; } =
    [
        new("RFQ number", 1.3), new("Customer", 2), new("Customer's RFQ no.", 1.4), new("RFQ date", 1), new("Title", 2), new("Lines", 0.6, IsNumber: true),
        new("Status", 1.2), new("Created by", 1.4), new("Created on", 1), new("Branch", 1.2),
    ];

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListRfqsQuery(page, filters.Status, filters.CustomerId), cancellationToken);
        return result.IsFailure
            ? result.Error
            : new ExportPage(
                result.Value.TotalCount,
                [.. result.Value.Items.Select(rfq => ExportText.Cells(
                    rfq.Number,
                    $"{rfq.CustomerCode} - {rfq.CustomerName}",
                    rfq.CustomerRfqNumber,
                    ExportText.Date(rfq.RfqDate),
                    rfq.Title,
                    rfq.LineCount.ToString(CultureInfo.InvariantCulture),
                    ExportText.RfqStatus(rfq.Status, rfq.IsDeleted),
                    rfq.CreatedByName,
                    ExportText.Date(rfq.CreatedAt),
                    rfq.BranchName))]);
    }
}

internal sealed class SuppliersExportSource(IHandler<ListSuppliersQuery, PagedResult<SupplierSummary>> list) : IListExportSource
{
    public string List => ExportLists.Suppliers;

    public string Title => "Suppliers";

    public IReadOnlyList<TableColumn> Columns { get; } =
    [
        new("ID", 1.2), new("Name", 3), new("Category", 1.4), new("Country", 0.8), new("TRN", 1.4), new("Mobile", 1.3), new("Payment schedule", 1.6), new("Branch", 1.2), new("Status", 0.9),
    ];

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListSuppliersQuery(page, filters.Status, filters.CountryCode, filters.SupplierCategoryId), cancellationToken);
        return result.IsFailure
            ? result.Error
            : new ExportPage(
                result.Value.TotalCount,
                [.. result.Value.Items.Select(supplier => ExportText.Cells(
                    supplier.Code,
                    supplier.Name,
                    supplier.SupplierCategory,
                    supplier.CountryCode,
                    supplier.TaxNumber,
                    supplier.Mobile,
                    supplier.PaymentSchedule,
                    supplier.BranchName,
                    ExportText.Status(supplier.IsActive, supplier.IsDeleted)))]);
    }
}

/// <summary>The supplier quotations, each supplier by its ID and name (docs/adr/0068). A total says how many of the items have no price, because it is then not the whole.</summary>
internal sealed class SupplierQuotationsExportSource(IHandler<ListSupplierQuotationsQuery, PagedResult<SupplierQuotationSummary>> list) : IListExportSource
{
    public string List => ExportLists.SupplierQuotations;

    public string Title => "Supplier quotations";

    public IReadOnlyList<TableColumn> Columns { get; } =
    [
        new("Quotation", 1.2), new("RFQ", 1.2), new("Supplier", 2.4), new("Version", 0.9), new("Received", 1), new("Items", 0.6, IsNumber: true), new("With a price", 0.8, IsNumber: true),
        new("Total", 1.8), new("Status", 1.1), new("Created by", 1.3), new("Branch", 1.2),
    ];

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListSupplierQuotationsQuery(page, filters.Status, filters.RfqId, filters.SupplierId), cancellationToken);
        return result.IsFailure
            ? result.Error
            : new ExportPage(
                result.Value.TotalCount,
                [.. result.Value.Items.Select(quotation => ExportText.Cells(
                    quotation.Number,
                    quotation.RfqNumber,
                    quotation.SupplierId is null ? "To be chosen" : ManufacturerLabel.Of(quotation.SupplierCode ?? string.Empty, quotation.SupplierName ?? string.Empty),
                    SupplierQuotationRevision.NameOf(quotation.LatestRevision),
                    quotation.ReceivedAt is { } received ? ExportText.Date(received) : null,
                    quotation.ItemCount.ToString(CultureInfo.InvariantCulture),
                    quotation.PricedCount.ToString(CultureInfo.InvariantCulture),
                    string.Join("; ", quotation.Totals.Select(total => $"{ExportText.Amount(total.Amount)} {total.Currency}".TrimEnd())),
                    ExportText.QuotationStatus(quotation.Status, quotation.IsDeleted),
                    quotation.CreatedByName ?? "From a mail",
                    quotation.BranchName))]);
    }
}

/// <summary>The price comparisons: how many of the items have a supplier, and what the selected prices come to.</summary>
internal sealed class PriceComparisonsExportSource(IHandler<ListPriceComparisonsQuery, PagedResult<PriceComparisonSummary>> list) : IListExportSource
{
    public string List => ExportLists.PriceComparisons;

    public string Title => "Price comparisons";

    public IReadOnlyList<TableColumn> Columns { get; } =
    [
        new("Comparison", 1.2), new("Version", 0.9), new("RFQ", 1.2), new("Title", 1.8), new("Customer", 2.2), new("Items priced", 0.9), new("Selected total", 1.2, IsNumber: true), new("Currency", 0.7),
        new("Status", 0.9), new("Created by", 1.3), new("Created on", 1), new("Branch", 1.2),
    ];

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListPriceComparisonsQuery(page, filters.Status, filters.RfqId, filters.CustomerId), cancellationToken);
        return result.IsFailure
            ? result.Error
            : new ExportPage(
                result.Value.TotalCount,
                [.. result.Value.Items.Select(comparison => ExportText.Cells(
                    comparison.Number,
                    SupplierQuotationRevision.NameOf(comparison.Revision),
                    comparison.RfqNumber,
                    comparison.RfqTitle,
                    $"{comparison.CustomerCode} · {comparison.CustomerName}",
                    $"{comparison.OfferedCount.ToString(CultureInfo.InvariantCulture)} of {comparison.ItemCount.ToString(CultureInfo.InvariantCulture)}",
                    comparison.SelectedTotal is { } total ? ExportText.Amount(total, comparison.Decimals) : null,
                    comparison.Currency,
                    ExportText.ComparisonStatus(comparison.Status, comparison.IsDeleted),
                    comparison.CreatedByName,
                    ExportText.Date(comparison.CreatedAt),
                    comparison.BranchName))]);
    }
}

internal sealed class CostSheetsExportSource(IHandler<ListCostSheetsQuery, PagedResult<CostSheetSummary>> list) : IListExportSource
{
    public string List => ExportLists.CostSheets;

    public string Title => "Cost sheets";

    public IReadOnlyList<TableColumn> Columns { get; } =
    [
        new("Cost sheet", 1.2), new("Version", 0.9), new("RFQ", 1.2), new("Title", 1.7), new("Customer", 2.1), new("Cost", 1.1, IsNumber: true), new("Charges", 1, IsNumber: true),
        new("Profit", 1, IsNumber: true), new("Total", 1.1, IsNumber: true), new("Currency", 0.7), new("Status", 1.1), new("Created by", 1.2), new("Created on", 1), new("Branch", 1.1),
    ];

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListCostSheetsQuery(page, filters.Status, filters.RfqId, filters.CustomerId), cancellationToken);
        return result.IsFailure
            ? result.Error
            : new ExportPage(
                result.Value.TotalCount,
                [.. result.Value.Items.Select(sheet => ExportText.Cells(
                    sheet.Number,
                    SupplierQuotationRevision.NameOf(sheet.Revision),
                    sheet.RfqNumber,
                    sheet.RfqTitle,
                    $"{sheet.CustomerCode} · {sheet.CustomerName}",
                    Amount(sheet.Cost, sheet),
                    Amount(sheet.Charges, sheet),
                    Amount(sheet.Profit, sheet),
                    Amount(sheet.Total, sheet),
                    sheet.Currency,
                    ExportText.CostSheetStatus(sheet.Status, sheet.IsDeleted),
                    sheet.CreatedByName,
                    ExportText.Date(sheet.CreatedAt),
                    sheet.BranchName))]);
    }

    private static string? Amount(decimal? amount, CostSheetSummary sheet) => amount is { } value ? ExportText.Amount(value, sheet.Decimals) : null;
}

/// <summary>The proposals to customers: what each is asked, when it went out and when the customer last wrote.</summary>
internal sealed class ProposalsExportSource(IHandler<ListProposalsQuery, PagedResult<ProposalSummary>> list) : IListExportSource
{
    public string List => ExportLists.Proposals;

    public string Title => "Proposals";

    public IReadOnlyList<TableColumn> Columns { get; } =
    [
        new("Proposal", 1.2), new("Version", 0.9), new("RFQ", 1.2), new("Title", 1.6), new("Customer", 2.1), new("Customer's RFQ", 1.2), new("Total", 1.1, IsNumber: true), new("Currency", 0.7),
        new("Sent on", 1), new("Customer replied on", 1), new("Status", 1), new("Created by", 1.2), new("Created on", 1), new("Branch", 1.1),
    ];

    public async Task<Result<ExportPage>> PageAsync(ListExportFilters filters, PageRequest page, CancellationToken cancellationToken)
    {
        var result = await list.HandleAsync(new ListProposalsQuery(page, filters.Status, filters.RfqId, filters.CustomerId), cancellationToken);
        return result.IsFailure
            ? result.Error
            : new ExportPage(
                result.Value.TotalCount,
                [.. result.Value.Items.Select(proposal => ExportText.Cells(
                    proposal.Number,
                    SupplierQuotationRevision.NameOf(proposal.Revision),
                    proposal.RfqNumber,
                    proposal.RfqTitle,
                    $"{proposal.CustomerCode} · {proposal.CustomerName}",
                    proposal.CustomerRfqNumber,
                    proposal.Total is { } total ? ExportText.Amount(total, proposal.Decimals) : null,
                    proposal.Currency,
                    proposal.SentAt is { } sent ? ExportText.Date(sent) : null,
                    proposal.RepliedAt is { } replied ? ExportText.Date(replied) : null,
                    ExportText.ProposalStatus(proposal.Status, proposal.IsDeleted),
                    proposal.CreatedByName,
                    ExportText.Date(proposal.CreatedAt),
                    proposal.BranchName))]);
    }
}

/// <summary>What the printed page says about the working company and about who prepared it: the letterhead, the person, the day.</summary>
internal sealed class ExportLetterhead(IAdministrationDb db, IOrgContext org, ICallerSecurity caller, TimeProvider time)
{
    public async Task<(string CompanyName, IReadOnlyList<string> Lines, string PreparedBy, DateOnly PreparedOn)> ReadAsync(CancellationToken cancellationToken)
    {
        var companyId = org.CompanyId ?? 0;
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == companyId, cancellationToken);
        var lines = new List<string>();
        foreach (var line in new[] { company?.AddressLine1, company?.AddressLine2, string.Join(", ", new[] { company?.City, company?.State, company?.PostalCode }.Where(part => !string.IsNullOrWhiteSpace(part))), company?.Phone is { } phone ? $"Tel: {phone}" : null, company?.Email is { } email ? $"Email: {email}" : null })
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                lines.Add(line.Trim());
            }
        }

        var name = caller.Snapshot is { } me ? FinancialSupport.ChangeBy(me, time).ByName : string.Empty;
        var today = companyId == 0 ? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime) : await WorkingContextSupport.TodayAsync(db, companyId, time, cancellationToken);
        return (string.IsNullOrWhiteSpace(company?.LegalName) ? company?.Name ?? string.Empty : company.LegalName, lines, name, today);
    }
}

internal static class ExportFiles
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Pdf = "application/pdf";

    /// <summary>The format asked for: a print is always the PDF; otherwise <c>xlsx</c> or <c>pdf</c>.</summary>
    public static string? FormatOf(string? asked, bool inline) => inline ? "pdf" : asked?.Trim().ToLowerInvariant() is "xlsx" or "pdf" ? asked.Trim().ToLowerInvariant() : null;

    public static RecordFileContent Make(ITableDocumentWriter writer, TableDocument document, string format, string baseName)
    {
        var bytes = format == "xlsx" ? writer.Xlsx(document) : writer.Pdf(document);
        var safe = new string([.. baseName.Select(character => char.IsLetterOrDigit(character) || character is ' ' or '-' or '_' or '.' ? character : '_')]);
        return new RecordFileContent($"{safe}.{format}", format == "xlsx" ? Xlsx : Pdf, new MemoryStream(bytes, writable: false));
    }
}

/// <summary>
/// Prints or exports a list: takes every page of the list's own query (so the filters, the search, the sort and the person's reach over branches are exactly the screen's), refuses a list with more
/// rows than the limit instead of cutting it, and writes what it found. The words of each cell are the words of the screen.
/// </summary>
internal sealed class ExportListHandler(
    IEnumerable<IListExportSource> sources,
    IExportLimits limits,
    ITableDocumentWriter writer,
    ExportLetterhead letterhead) : IHandler<ExportListQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(ExportListQuery query, CancellationToken cancellationToken)
    {
        var format = ExportFiles.FormatOf(query.Format, query.Inline);
        if (format is null)
        {
            return ExportErrors.UnknownFormat;
        }

        var source = sources.FirstOrDefault(candidate => candidate.List == query.List);
        if (source is null)
        {
            return ExportErrors.UnknownList;
        }

        var rows = new List<IReadOnlyList<string>>();
        long total;
        for (var number = 1; ; number++)
        {
            var page = await source.PageAsync(query.Filters, query.Filters.Page with { Page = number, PageSize = ExportText.PageSize }, cancellationToken);
            if (page.IsFailure)
            {
                return page.Error;
            }

            total = page.Value.Total;
            if (total > limits.MaxRows)
            {
                return ExportErrors.TooManyRows(total, limits.MaxRows);
            }

            rows.AddRange(page.Value.Rows);
            if (rows.Count >= total || page.Value.Rows.Count == 0)
            {
                break;
            }
        }

        var head = await letterhead.ReadAsync(cancellationToken);
        var notes = new List<string>();
        if (!string.IsNullOrWhiteSpace(query.Filters.Page.Search))
        {
            notes.Add($"Search: {query.Filters.Page.Search.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(query.Filters.Status) && !string.Equals(query.Filters.Status, "all", StringComparison.OrdinalIgnoreCase))
        {
            notes.Add($"Status: {query.Filters.Status.Trim().Replace('_', ' ')}");
        }

        if (query.Filters.ProductGroupId is not null)
        {
            notes.Add("Filtered by group");
        }

        if (query.Filters.ManufacturerId is not null)
        {
            notes.Add("Filtered by manufacturer");
        }

        if (query.Filters.CustomerId is not null)
        {
            notes.Add("Filtered by customer");
        }

        if (!string.IsNullOrWhiteSpace(query.Filters.CountryCode))
        {
            notes.Add($"Country: {query.Filters.CountryCode.Trim().ToUpperInvariant()}");
        }

        if (query.Filters.SupplierCategoryId is not null)
        {
            notes.Add("Filtered by category");
        }

        if (ProductGroupLevels.TryParse(query.Filters.Level, out var level))
        {
            notes.Add($"Type: {ProductGroupLevels.Name(level)}");
        }

        if (query.Filters.MainGroupId is not null)
        {
            notes.Add("Filtered by main group");
        }

        if (query.Filters.RfqId is not null)
        {
            notes.Add("Filtered by RFQ");
        }

        if (query.Filters.SupplierId is not null)
        {
            notes.Add("Filtered by supplier");
        }

        notes.Add($"{rows.Count.ToString("N0", CultureInfo.InvariantCulture)} row{(rows.Count == 1 ? string.Empty : "s")}");

        var document = new TableDocument(source.Title, head.CompanyName, head.Lines, [], notes, source.Columns, rows, head.PreparedBy, head.PreparedOn);
        return ExportFiles.Make(writer, document, format, $"{source.Title} {head.PreparedOn:yyyy-MM-dd}");
    }
}

/// <summary>One RFQ as a document: its head as facts, and its lines as the table, with the suppliers of each line by ID and name.</summary>
internal sealed class ExportRfqHandler(IHandler<GetRfqQuery, RfqDetail> get, ITableDocumentWriter writer, ExportLetterhead letterhead) : IHandler<ExportRfqQuery, RecordFileContent>
{
    private static readonly TableColumn[] Columns =
    [
        new("#", 0.4, IsNumber: true), new("Customer ref.", 0.9), new("Customer material no.", 1.3), new("Item ID", 1.1), new("Description", 2.4), new("Specification", 2.6),
        new("Manufacturer", 1.4), new("Part number", 1.3), new("Quantity", 0.8, IsNumber: true), new("Unit", 0.6), new("Needed by", 1), new("Suppliers", 2.2),
    ];

    public async Task<Result<RecordFileContent>> HandleAsync(ExportRfqQuery query, CancellationToken cancellationToken)
    {
        var format = ExportFiles.FormatOf(query.Format, query.Inline);
        if (format is null)
        {
            return ExportErrors.UnknownFormat;
        }

        var found = await get.HandleAsync(new GetRfqQuery(query.Id, IncludeDeleted: true), cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var rfq = found.Value;
        var head = await letterhead.ReadAsync(cancellationToken);

        var facts = new List<TableFact> { new("RFQ number", rfq.Number), new("Status", ExportText.RfqStatus(rfq.Status, rfq.IsDeleted)), new("Customer", $"{rfq.CustomerCode} - {rfq.CustomerName}") };
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                facts.Add(new TableFact(label, value.Trim()));
            }
        }

        Add("Customer's RFQ number", rfq.CustomerRfqNumber);
        Add("RFQ date", ExportText.Date(rfq.RfqDate));
        Add("Title", rfq.Title);
        Add("Buyer", string.Join(" - ", new[] { rfq.BuyerName, rfq.BuyerEmail }.Where(part => !string.IsNullOrWhiteSpace(part))));
        Add("Currency", rfq.Currency);
        Add("Delivery terms", string.Join(" ", new[] { rfq.Incoterm, rfq.IncotermPlace }.Where(part => !string.IsNullOrWhiteSpace(part))));
        Add("Ship to", rfq.ShipTo);
        Add("Remarks", rfq.Remarks);
        Add("Branch", rfq.BranchName);
        Add("Created by", $"{rfq.CreatedByName}, {ExportText.Date(rfq.CreatedAt)}");
        if (rfq.StatusChangedByName is not null && rfq.StatusChangedAt is { } changedAt)
        {
            Add("Last step by", $"{rfq.StatusChangedByName}, {ExportText.Date(changedAt)}");
        }

        Add("Approving role", rfq.ApproverRoleName);
        Add("Returned because", rfq.ReturnReason);

        var rows = rfq.Lines.Select(line => ExportText.Cells(
            line.LineNumber.ToString(CultureInfo.InvariantCulture),
            line.CustomerLineReference,
            line.CustomerMaterialNumber,
            line.ItemCode,
            line.Description,
            line.Specification,
            line.ManufacturerName,
            line.PartNumber,
            ExportText.Number(line.Quantity),
            line.UnitCode,
            ExportText.Date(line.RequiredDate),
            line.Suppliers is { Suppliers.Count: > 0 } supply ? string.Join("; ", supply.Suppliers.Select(supplier => supplier.Label)) : string.Empty)).ToList();

        var document = new TableDocument($"RFQ {rfq.Number}", head.CompanyName, head.Lines, facts, [$"{rows.Count.ToString("N0", CultureInfo.InvariantCulture)} line{(rows.Count == 1 ? string.Empty : "s")}"], Columns, rows, head.PreparedBy, head.PreparedOn);
        return ExportFiles.Make(writer, document, format, $"{rfq.Number}");
    }
}
