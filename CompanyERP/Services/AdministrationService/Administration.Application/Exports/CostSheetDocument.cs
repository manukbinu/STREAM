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
/// One cost sheet as a document for the company's own people: <c>xlsx</c> or <c>pdf</c>; or, to print, the PDF shown in the browser. It names the suppliers and shows costs and profit, so it is never sent to a
/// customer.
/// </summary>
/// <param name="Revision">The version to make it of; the latest when it is left out.</param>
public sealed record ExportCostSheetQuery(long Id, string? Format, bool Inline, int? Revision = null) : IRequest<RecordFileContent>;

/// <summary>
/// The head of the cost sheet as facts, with every charge; a row for each item; and the totals. The Excel file has a column for everything that is known about an item, the PDF what fits on a page.
/// </summary>
internal sealed class ExportCostSheetHandler(IHandler<GetCostSheetQuery, CostSheetDetail> get, ITableDocumentWriter writer, ExportLetterhead letterhead) : IHandler<ExportCostSheetQuery, RecordFileContent>
{
    /// <summary>One column: its heading, what it says about an item, and what it says in the row that sums the table up.</summary>
    private sealed record Part(TableColumn Column, Func<CostItemDetail, string?> Of, string? Total = null);

    public async Task<Result<RecordFileContent>> HandleAsync(ExportCostSheetQuery query, CancellationToken cancellationToken)
    {
        var format = ExportFiles.FormatOf(query.Format, query.Inline);
        if (format is null)
        {
            return ExportErrors.UnknownFormat;
        }

        var found = await get.HandleAsync(new GetCostSheetQuery(query.Id, IncludeDeleted: true, query.Revision), cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var sheet = found.Value;
        var parts = format == "pdf" ? PageParts(sheet.Figures) : SheetParts(sheet.Figures);
        var head = await letterhead.ReadAsync(cancellationToken);
        var document = new TableDocument(
            $"Cost sheet {sheet.Number}",
            head.CompanyName,
            head.Lines,
            Facts(sheet),
            Notes(sheet),
            [.. parts.Select(part => part.Column)],
            [.. sheet.Figures.Items.Select(item => ExportText.Cells([.. parts.Select(part => part.Of(item))]))],
            head.PreparedBy,
            head.PreparedOn,
            [ExportText.Cells([.. parts.Select(part => part.Total)])]);
        return ExportFiles.Make(writer, document, format, ExportText.VersionName(sheet.Number, sheet.Revision));
    }

    // ---- The table -------------------------------------------------------------------------------------------------------------

    private static List<Part> PageParts(CostSheetFigures figures) =>
    [
        new(new TableColumn("#", 0.4, IsNumber: true), item => Whole(item.Number)),
        new(new TableColumn("Item", 2.6), item => string.Join('\n', new[] { item.ItemCode, item.Description }.Where(part => !string.IsNullOrWhiteSpace(part))), Titled("Total", figures.Currency)),
        new(new TableColumn("Supplier", 0.9), item => item.SupplierCode ?? Undecided(item)),
        new(new TableColumn("Quantity", 0.8, IsNumber: true), item => ExportText.Number(item.Quantity)),
        new(new TableColumn("Unit", 0.6), item => item.UnitCode),
        .. Money(figures),
    ];

    private static List<Part> SheetParts(CostSheetFigures figures) =>
    [
        new(new TableColumn("#", 0.6, IsNumber: true), item => Whole(item.Number)),
        new(new TableColumn("Customer ref.", 0.9), item => item.CustomerLineReference),
        new(new TableColumn("Customer material no.", 1.2), item => item.CustomerMaterialNumber),
        new(new TableColumn("Item ID", 1.1), item => item.ItemCode),
        new(new TableColumn("Description", 2.6), item => item.Description, Titled("Total", figures.Currency)),
        new(new TableColumn("Specification", 2.2), item => item.Specification),
        new(new TableColumn("Manufacturer", 1.4), item => item.ManufacturerName),
        new(new TableColumn("Part number", 1.2), item => item.PartNumber),
        new(new TableColumn("Supplier", 1), item => item.SupplierCode ?? Undecided(item)),
        new(new TableColumn("Supplier name", 1.8), item => item.SupplierName),
        new(new TableColumn("Quantity", 0.8, IsNumber: true), item => ExportText.Number(item.Quantity)),
        new(new TableColumn("Unit", 0.6), item => item.UnitCode),
        new(new TableColumn("Own charges", 1, IsNumber: true), item => Amount(item.OwnChargesTotal, figures), Sum(figures, item => item.OwnChargesTotal)),
        new(new TableColumn("Share of RFQ charges", 1, IsNumber: true), item => Amount(item.SharedCharges, figures), Sum(figures, item => item.SharedCharges)),
        .. Money(figures),
        new(new TableColumn("Delivery days", 0.8, IsNumber: true), item => item.DeliveryDays is { } days ? Whole(days) : null),
        new(new TableColumn("Why not the lowest price", 2), item => item.NotLowest ? item.Reason : null),
    ];

    private static IEnumerable<Part> Money(CostSheetFigures figures) =>
    [
        .. figures.Items.Any(item => item.PreviousUnitPrice is not null)
            ? [new Part(new TableColumn("Previous unit price", 1, IsNumber: true), item => item.PreviousUnitPrice is { } price ? ExportText.Price(price, figures.Decimals, isConverted: true) : null)]
            : Array.Empty<Part>(),
        new(new TableColumn("Unit cost", 1, IsNumber: true), item => item.UnitCost is { } cost ? ExportText.Price(cost, figures.Decimals, isConverted: false) : null),
        new(new TableColumn("Cost", 1.1, IsNumber: true), item => Amount(item.Cost, figures), Amount(figures.Cost, figures)),
        new(new TableColumn("Charges", 1, IsNumber: true), item => Amount(item.Charges, figures), Amount(figures.ChargesTotal, figures)),
        new(new TableColumn("Profit %", 0.7, IsNumber: true), item => item.ProfitPercent is { } percent ? ExportText.Number(percent) : null),
        new(new TableColumn("Profit", 1, IsNumber: true), item => Amount(item.Profit, figures), Amount(figures.Profit, figures)),
        new(new TableColumn("Unit price", 1, IsNumber: true), item => item.UnitPrice is { } price ? ExportText.Price(price, figures.Decimals, isConverted: true) : null),
        new(new TableColumn("Amount", 1.2, IsNumber: true), item => Amount(item.Amount, figures), Amount(figures.Total, figures)),
    ];

    private static string Undecided(CostItemDetail item) => item.Outcome == "not_quoted" ? "Not quoted" : "To be decided";

    private static string? Amount(decimal? amount, CostSheetFigures figures) => amount is { } value ? ExportText.Amount(value, figures.Decimals) : null;

    private static string? Sum(CostSheetFigures figures, Func<CostItemDetail, decimal?> part) => figures.ChargesTotal is null ? null : Amount(figures.Items.Sum(part), figures);

    private static string Titled(string title, string? currency) => currency is null ? title : $"{title} {currency}";

    private static string Whole(int number) => number.ToString(CultureInfo.InvariantCulture);

    // ---- Above it --------------------------------------------------------------------------------------------------------------

    private static List<TableFact> Facts(CostSheetDetail sheet)
    {
        var figures = sheet.Figures;
        var facts = new List<TableFact>
        {
            new("Cost sheet", $"{sheet.Number}, {SupplierQuotationRevision.NameOf(sheet.Revision)}"),
            new("Status", ExportText.CostSheetStatus(sheet.Status, sheet.IsDeleted)),
            new("RFQ", string.Join(", ", new[] { sheet.RfqNumber, sheet.RfqTitle }.Where(part => !string.IsNullOrWhiteSpace(part)))),
            new("Customer", $"{sheet.CustomerCode} · {sheet.CustomerName}"),
        };
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                facts.Add(new TableFact(label, value.Trim()));
            }
        }

        Add("Customer's RFQ number", sheet.CustomerRfqNumber);
        Add("Price comparison", sheet.ComparisonNumber);
        Add("Currency", figures.Currency);
        Add("Profit", figures.ProfitPercent is { } percent ? $"{ExportText.Number(percent)}% of cost and charges" : null);
        foreach (var charge in figures.Charges)
        {
            Add("Charge for the whole RFQ", Charge(charge, figures));
        }

        foreach (var item in figures.Items)
        {
            foreach (var charge in item.OwnCharges)
            {
                Add($"Charge for item {Whole(item.Number)}", Charge(charge, figures));
            }

            Add($"Profit for item {Whole(item.Number)}", item.OwnProfitPercent is { } own ? $"{ExportText.Number(own)}% of cost and charges" : null);
        }

        foreach (var rate in figures.Rates.Where(rate => rate.Rate is not null))
        {
            Add("Exchange rate", ExportText.Rate(rate, figures.Currency));
        }

        foreach (var supplier in figures.Items.Where(item => item.SupplierCode is not null).DistinctBy(item => item.SupplierId).OrderBy(item => item.SupplierCode, StringComparer.OrdinalIgnoreCase))
        {
            Add("Supplier", ManufacturerLabel.Of(supplier.SupplierCode!, supplier.SupplierName ?? string.Empty));
        }

        foreach (var note in figures.Notes)
        {
            Add("Pointed out", note.Message);
        }

        foreach (var item in figures.Items.Where(item => item.NotLowest))
        {
            Add($"Not the lowest price, item {Whole(item.Number)}", item.Reason);
        }

        foreach (var problem in figures.Problems)
        {
            Add("Still to do", problem.Message);
        }

        Add("Remarks", sheet.Remarks);
        Add("Branch", sheet.BranchName);
        Add("Created by", $"{sheet.CreatedByName}, {ExportText.Date(sheet.CreatedAt)}");
        if (sheet.SubmittedByName is not null && sheet.SubmittedAt is { } submitted)
        {
            Add("Submitted by", $"{sheet.SubmittedByName}, {ExportText.Date(submitted)}");
        }

        if (sheet.ApprovedByName is not null && sheet.ApprovedAt is { } approved)
        {
            Add("Approved by", $"{sheet.ApprovedByName}, {ExportText.Date(approved)}");
        }

        Add("Returned because", sheet.ReturnReason);
        return facts;
    }

    /// <summary>"Shipping, sea freight: EUR 225.00 = USD 243.00", or "Customs duty: 5% = USD 121.50".</summary>
    private static string Charge(CostChargeDetail charge, CostSheetFigures figures)
    {
        var given = charge.Basis == "percentage" ? $"{ExportText.Number(charge.Value)}%" : $"{charge.Currency} {ExportText.Amount(charge.Value, charge.Decimals)}";
        var worth = charge.Amount is { } amount ? $"{figures.Currency} {ExportText.Amount(amount, figures.Decimals)}" : "not counted";
        return $"{string.Join(", ", new[] { charge.ChargeTypeName, charge.Description }.Where(part => !string.IsNullOrWhiteSpace(part)))}: {(given == worth ? given : $"{given} = {worth}")}";
    }

    private static List<string> Notes(CostSheetDetail sheet)
    {
        var notes = new List<string> { "For internal use. It shows costs and profit: do not send it to a customer or a supplier." };
        if (sheet.IsChangeable)
        {
            notes.Add("Not submitted yet: the costs are what the price comparison says now.");
        }
        else if (sheet.Status == "submitted")
        {
            notes.Add("Waiting for approval: these prices have not been approved.");
        }

        return notes;
    }
}
