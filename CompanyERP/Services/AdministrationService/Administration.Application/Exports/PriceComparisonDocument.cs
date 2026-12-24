using System.Globalization;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Exports;

/// <summary>
/// One price comparison as a document for the company's own people: <c>xlsx</c> or <c>pdf</c>; or, to print, the PDF shown in the browser. It names the suppliers and shows their prices, so it is never sent to a
/// customer.
/// </summary>
/// <param name="Revision">The version to make it of; the latest when it is left out.</param>
public sealed record ExportPriceComparisonQuery(long Id, string? Format, bool Inline, int? Revision = null) : IRequest<RecordFileContent>;

/// <summary>
/// The head of the comparison as facts, a row for each item, a column for each supplier. The PDF says in one cell what the window says there; the Excel file has the prices as numbers, and beside them in a column
/// of its own what the supplier quoted when that is in another currency.
/// </summary>
internal sealed class ExportPriceComparisonHandler(IHandler<GetPriceComparisonQuery, PriceComparisonDetail> get, ITableDocumentWriter writer, ExportLetterhead letterhead)
    : IHandler<ExportPriceComparisonQuery, RecordFileContent>
{
    /// <summary>How many suppliers fit beside each other on a page. An Excel file takes any number.</summary>
    public const int MaxSuppliersOnPage = 8;

    /// <summary>One column: its heading, what it says about an item, and what it says in the two rows that sum the table up.</summary>
    private sealed record Part(TableColumn Column, Func<ComparisonItemDetail, string?> Of, string? ItemsPriced = null, string? Total = null);

    public async Task<Result<RecordFileContent>> HandleAsync(ExportPriceComparisonQuery query, CancellationToken cancellationToken)
    {
        var format = ExportFiles.FormatOf(query.Format, query.Inline);
        if (format is null)
        {
            return ExportErrors.UnknownFormat;
        }

        var found = await get.HandleAsync(new GetPriceComparisonQuery(query.Id, IncludeDeleted: true, query.Revision), cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var comparison = found.Value;
        var figures = comparison.Figures;
        if (format == "pdf" && figures.Suppliers.Count > MaxSuppliersOnPage)
        {
            return ComparisonErrorsOf.TooManySuppliersForPdf(figures.Suppliers.Count);
        }

        var parts = format == "pdf" ? PageParts(figures) : SheetParts(figures);
        var head = await letterhead.ReadAsync(cancellationToken);
        var document = new TableDocument(
            $"Price comparison {comparison.Number}",
            head.CompanyName,
            head.Lines,
            Facts(comparison),
            Notes(comparison, isPage: format == "pdf"),
            [.. parts.Select(part => part.Column)],
            [.. figures.Items.Select(item => ExportText.Cells([.. parts.Select(part => part.Of(item))]))],
            head.PreparedBy,
            head.PreparedOn,
            [ExportText.Cells([.. parts.Select(part => part.ItemsPriced)]), ExportText.Cells([.. parts.Select(part => part.Total)])]);
        return ExportFiles.Make(writer, document, format, ExportText.VersionName(comparison.Number, comparison.Revision));
    }

    // ---- The table -------------------------------------------------------------------------------------------------------------

    private static List<Part> PageParts(ComparisonFigures figures) =>
    [
        new(new TableColumn("#", 0.4, IsNumber: true), item => Whole(item.Number)),
        new(new TableColumn("Item", 2.6), item => string.Join('\n', new[] { item.ItemCode, item.Description }.Where(part => !string.IsNullOrWhiteSpace(part))), "Items priced", Titled("Total", figures.Currency)),
        new(new TableColumn("Quantity", 0.8, IsNumber: true), item => ExportText.Number(item.Quantity)),
        new(new TableColumn("Unit", 0.6), item => item.UnitCode),
        .. figures.Suppliers.Select(supplier => new Part(
            new TableColumn(supplier.Code, 1.2, IsNumber: true),
            item => OnPage(OfferOf(item, supplier.SupplierId), figures),
            Priced(supplier.ItemsPriced, figures),
            Amount(supplier.Total, figures))),
        .. Selected(figures),
    ];

    private static List<Part> SheetParts(ComparisonFigures figures) =>
    [
        new(new TableColumn("#", 0.6, IsNumber: true), item => Whole(item.Number)),
        new(new TableColumn("Customer ref.", 0.9), item => item.CustomerLineReference),
        new(new TableColumn("Customer material no.", 1.2), item => item.CustomerMaterialNumber),
        new(new TableColumn("Item ID", 1.1), item => item.ItemCode),
        new(new TableColumn("Description", 2.6), item => item.Description, "Items priced", Titled("Total", figures.Currency)),
        new(new TableColumn("Specification", 2.2), item => item.Specification),
        new(new TableColumn("Manufacturer", 1.4), item => item.ManufacturerName),
        new(new TableColumn("Part number", 1.2), item => item.PartNumber),
        new(new TableColumn("Quantity", 0.8, IsNumber: true), item => ExportText.Number(item.Quantity)),
        new(new TableColumn("Unit", 0.6), item => item.UnitCode),
        .. figures.Suppliers.SelectMany(supplier => SheetPartsOf(supplier, figures)),
        new(new TableColumn("Lowest price from", 1.2), item => string.Join(", ", item.Offers.Where(offer => offer.IsLowest).Select(offer => CodeOf(offer.SupplierId, figures)))),
        .. Selected(figures),
        new(new TableColumn("Delivery days", 0.8, IsNumber: true), item => SelectedOffer(item)?.DeliveryDays is { } days ? Whole(days) : null),
    ];

    private static IEnumerable<Part> SheetPartsOf(ComparisonSupplierDetail supplier, ComparisonFigures figures)
    {
        yield return new Part(
            new TableColumn(supplier.Code, 1.1, IsNumber: true),
            item => OfferOf(item, supplier.SupplierId) switch
            {
                null => "not asked",
                { UnitPrice: null } => "not quoted",
                { CanBeSelected: true, Price: { } price } offer => PriceText(price, offer, figures),
                _ => "not compared",
            },
            Priced(supplier.ItemsPriced, figures),
            Amount(supplier.Total, figures));

        if (figures.Items.SelectMany(item => item.Offers).Any(offer => offer.SupplierId == supplier.SupplierId && ShowsOwn(offer, figures)))
        {
            yield return new Part(new TableColumn($"{supplier.Code} quoted", 1.1), item => OfferOf(item, supplier.SupplierId) is { UnitPrice: not null } offer ? Own(offer) : null);
        }
    }

    private static IEnumerable<Part> Selected(ComparisonFigures figures) =>
    [
        new(
            new TableColumn("Selected", 1.1),
            item => item.SelectedSupplierId is { } selected
                ? CodeOf(selected, figures)
                : item.Outcome switch
                {
                    "not_quoted" => "Not quoted",
                    "left_out" => "Left out",
                    _ => "To be decided",
                },
            Priced(figures.OfferedCount, figures)),
        new(new TableColumn("Unit price", 1, IsNumber: true), item => SelectedOffer(item) is { Price: { } price } offer ? PriceText(price, offer, figures) : null),
        new(
            new TableColumn("Amount", 1.1, IsNumber: true),
            item => SelectedOffer(item)?.Amount is { } amount ? Amount(amount, figures) : null,
            Total: figures.SelectedTotal is { } total ? Amount(total, figures) : null),
        new(new TableColumn("Reason", 1.5), item => item.Reason),
    ];

    /// <summary>What the window shows where an item and a supplier meet: the price that is compared, a star at the lowest, and what the supplier quoted when that is in another currency.</summary>
    private static string OnPage(ComparisonOfferDetail? offer, ComparisonFigures figures) => offer switch
    {
        null => "not asked",
        { UnitPrice: null } => "not quoted",
        { CanBeSelected: true, Price: { } price } => $"{PriceText(price, offer, figures)}{(offer.IsLowest ? " *" : string.Empty)}{(ShowsOwn(offer, figures) ? $"\n({Own(offer)})" : string.Empty)}",
        _ => $"{Own(offer)}\nnot compared",
    };

    private static ComparisonOfferDetail? OfferOf(ComparisonItemDetail item, long supplierId) => item.Offers.FirstOrDefault(offer => offer.SupplierId == supplierId);

    private static ComparisonOfferDetail? SelectedOffer(ComparisonItemDetail item) => item.SelectedSupplierId is { } selected ? OfferOf(item, selected) : null;

    private static bool ShowsOwn(ComparisonOfferDetail offer, ComparisonFigures figures) => offer.UnitPrice is not null && (offer.Currency != figures.Currency || !offer.CanBeSelected);

    private static string Own(ComparisonOfferDetail offer) => $"{offer.Currency} {ExportText.Price(offer.UnitPrice ?? 0, offer.Decimals, isConverted: false)}".TrimStart();

    private static string PriceText(decimal price, ComparisonOfferDetail offer, ComparisonFigures figures) => ExportText.Price(price, figures.Decimals, offer.Currency != figures.Currency);

    private static string Amount(decimal amount, ComparisonFigures figures) => ExportText.Amount(amount, figures.Decimals);

    private static string CodeOf(long supplierId, ComparisonFigures figures) => figures.Suppliers.FirstOrDefault(supplier => supplier.SupplierId == supplierId)?.Code ?? string.Empty;

    private static string Priced(int count, ComparisonFigures figures) => $"{Whole(count)} of {Whole(figures.ItemCount)}";

    private static string Titled(string title, string? currency) => currency is null ? title : $"{title} {currency}";

    private static string Whole(int number) => number.ToString(CultureInfo.InvariantCulture);

    // ---- Above it --------------------------------------------------------------------------------------------------------------

    private static List<TableFact> Facts(PriceComparisonDetail comparison)
    {
        var figures = comparison.Figures;
        var facts = new List<TableFact>
        {
            new("Price comparison", $"{comparison.Number}, {SupplierQuotationRevision.NameOf(comparison.Revision)}"),
            new("Status", ExportText.ComparisonStatus(comparison.Status, comparison.IsDeleted)),
            new("RFQ", string.Join(", ", new[] { comparison.RfqNumber, comparison.RfqTitle }.Where(part => !string.IsNullOrWhiteSpace(part)))),
            new("Customer", $"{comparison.CustomerCode} · {comparison.CustomerName}"),
        };
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                facts.Add(new TableFact(label, value.Trim()));
            }
        }

        Add("Customer's RFQ number", comparison.CustomerRfqNumber);
        Add("Currency", figures.Currency);
        foreach (var rate in figures.Rates.Where(rate => rate.Rate is not null))
        {
            Add("Exchange rate", ExportText.Rate(rate, figures.Currency));
        }

        foreach (var supplier in figures.Suppliers)
        {
            Add(
                "Supplier",
                string.Join(
                    ", ",
                    new[]
                    {
                        $"{ManufacturerLabel.Of(supplier.Code, supplier.Name)}: quotation {supplier.QuotationNumber}",
                        SupplierQuotationRevision.NameOf(supplier.Version),
                        supplier.ValidUntil is { } until ? $"valid until {ExportText.Date(until)}" : null,
                        string.IsNullOrWhiteSpace(supplier.DeliveryTerms) ? null : $"delivery terms asked for: {supplier.DeliveryTerms}",
                    }.Where(part => !string.IsNullOrWhiteSpace(part))));
            Add($"Remarks of {supplier.Code}", supplier.Remarks);
        }

        Add("Asked, no price yet", string.Join(", ", figures.WithoutPrices.Select(supplier => ManufacturerLabel.Of(supplier.Code, supplier.Name))));
        foreach (var note in figures.ToConfirm)
        {
            Add("Pointed out", note.Message);
        }

        foreach (var problem in figures.Problems)
        {
            Add("Still to do", problem.Message);
        }

        Add("Remarks", comparison.Remarks);
        Add("Branch", comparison.BranchName);
        Add("Created by", $"{comparison.CreatedByName}, {ExportText.Date(comparison.CreatedAt)}");
        if (comparison.CompletedByName is not null && comparison.CompletedAt is { } completed)
        {
            Add("Completed by", $"{comparison.CompletedByName}, {ExportText.Date(completed)}");
        }

        return facts;
    }

    private static List<string> Notes(PriceComparisonDetail comparison, bool isPage)
    {
        var notes = new List<string> { "For internal use. Prices are compared as the suppliers quote them: delivery terms, delivery times and what a supplier says in its remarks are not added in." };
        if (isPage)
        {
            notes.Add("* The lowest price for the item.");
        }

        if (comparison.Status != "completed")
        {
            notes.Add("A draft: it shows what the suppliers quote now.");
        }

        return notes;
    }
}
