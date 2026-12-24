using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

// The suppliers' prices for an RFQ side by side, as the API speaks of them (docs/adr/0069). A supplier is shown by its ID and name; its e-mail address, telephone number and contacts are never in an answer.
// Every figure is worked out here: the window shows what it is told, also while a person is still trying things out (the preview).

/// <summary>One comparison in the list. The figures of a draft are what the quotations say now; those of a completed one are what was kept.</summary>
/// <param name="Status"><c>draft</c>, <c>completed</c>, or how its proposal ended: <c>finalised</c> or <c>not_accepted</c>.</param>
/// <param name="Revision">The number of the latest version: 0 for the original.</param>
/// <param name="ItemCount">How many items there are, without the ones that are left out.</param>
/// <param name="OfferedCount">For how many of them a supplier is selected.</param>
/// <param name="SelectedTotal">What the selected prices come to in <paramref name="Currency"/>; null while the currency is still to be chosen.</param>
/// <param name="Decimals">How many decimals an amount of the currency is written with.</param>
public sealed record PriceComparisonSummary(
    long Id,
    string Number,
    int Revision,
    long RfqId,
    string RfqNumber,
    string? RfqTitle,
    long CustomerId,
    string CustomerCode,
    string CustomerName,
    string Status,
    int ItemCount,
    int OfferedCount,
    decimal? SelectedTotal,
    string? Currency,
    int Decimals,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    DateTimeOffset? CompletedAt,
    string? CompletedByName,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    uint Version);

/// <summary>The rate of one currency that is quoted in.</summary>
/// <param name="Rate">What one unit of it is worth in the currency of the comparison; null when nobody knows it, and then its prices are not compared.</param>
/// <param name="ByHand">A person typed it.</param>
/// <param name="AsOf">When the source last changed the rate that is used; null for one that was typed.</param>
/// <param name="Todays">What the source says now; null when it cannot be reached or does not know the currency.</param>
public sealed record ComparisonRateDetail(string Currency, decimal? Rate, bool ByHand, DateTimeOffset? AsOf, decimal? Todays);

/// <summary>One supplier that has given prices: a column.</summary>
/// <param name="Version">The version of its quotation whose prices count: 0 for the original.</param>
/// <param name="DeliveryTerms">What it was asked for in that version.</param>
/// <param name="Remarks">What it says there about the quotation as a whole: that it quotes on other terms, or what comes on top.</param>
/// <param name="ItemsPriced">For how many of the items it has a price that can be compared.</param>
/// <param name="Total">What those come to.</param>
public sealed record ComparisonSupplierDetail(
    long SupplierId,
    string Code,
    string Name,
    long QuotationId,
    string QuotationNumber,
    int Version,
    DateOnly? ValidUntil,
    string? DeliveryTerms,
    string? Remarks,
    int ItemsPriced,
    decimal Total,
    IReadOnlyList<ComparisonNote> Notes);

/// <summary>A supplier that was asked for the RFQ and has given no price yet.</summary>
/// <param name="QuotationId">The quotation it has, if there is one.</param>
public sealed record ComparisonSilentSupplier(long SupplierId, string Code, string Name, long? QuotationId, string? QuotationNumber);

/// <summary>What one supplier says about one item: a cell. A supplier without a cell was not asked for the item; one whose <paramref name="UnitPrice"/> is null was, and gave no price.</summary>
/// <param name="UnitPrice">The price as the supplier gave it, in <paramref name="Currency"/>.</param>
/// <param name="Decimals">How many decimals an amount of <paramref name="Currency"/> is written with.</param>
/// <param name="Price">The same in the currency of the comparison; null when it cannot be compared, and the notes say why.</param>
/// <param name="Amount">What the whole quantity costs.</param>
public sealed record ComparisonOfferDetail(
    long SupplierId,
    int Version,
    decimal? UnitPrice,
    string? Currency,
    int Decimals,
    decimal? Rate,
    decimal? Price,
    decimal? Amount,
    int? DeliveryDays,
    DateOnly? ValidUntil,
    string? CountryOfOrigin,
    string? OfferedManufacturer,
    string? OfferedPartNumber,
    string? Remarks,
    bool IsLowest,
    bool CanBeSelected,
    IReadOnlyList<ComparisonNote> Notes);

/// <summary>One item with everybody's offer for it: a row.</summary>
/// <param name="Key">What an answer names it by. It does not change.</param>
/// <param name="Choice"><c>lowest</c> while nobody has chosen, <c>supplier</c>, <c>not_quoted</c> or <c>left_out</c>.</param>
/// <param name="ChosenSupplierId">The supplier a person chose.</param>
/// <param name="LowestSupplierId">Whose price is selected when nobody chooses.</param>
/// <param name="SelectedSupplierId">Whose price is selected.</param>
/// <param name="Outcome"><c>offered</c>, <c>not_quoted</c> or <c>left_out</c>; null while it is still to be decided.</param>
/// <param name="NeedsReason">A lower price is not selected, so it has to be said why.</param>
/// <param name="IsAdded">The RFQ does not ask for it: a revision of a supplier's quotation does.</param>
public sealed record ComparisonItemDetail(
    string Key,
    int Number,
    string? CustomerLineReference,
    string? CustomerMaterialNumber,
    long? ItemId,
    string? ItemCode,
    string Description,
    string? Specification,
    string? ManufacturerName,
    string? PartNumber,
    DateOnly? RequiredDate,
    decimal Quantity,
    long? UnitId,
    string? UnitCode,
    string Choice,
    long? ChosenSupplierId,
    string? Reason,
    long? LowestSupplierId,
    long? SelectedSupplierId,
    string? Outcome,
    bool NeedsReason,
    bool IsAdded,
    IReadOnlyList<ComparisonOfferDetail> Offers);

/// <summary>Everything that is worked out: what the window draws, of what is saved or of what a person is trying out.</summary>
/// <param name="Currency">The currency the prices are compared in; null while a person has to choose it.</param>
/// <param name="Problems">What has to be put right before the comparison can be completed.</param>
/// <param name="ToConfirm">What a person has to have read before it can be completed; of a completed one, what they had read.</param>
/// <param name="Stamp">Another one as soon as anything the suppliers offer is another. It is sent back when the comparison is completed, so that nobody completes one with prices they have not seen.</param>
public sealed record ComparisonFigures(
    string? Currency,
    int Decimals,
    IReadOnlyList<ComparisonRateDetail> Rates,
    IReadOnlyList<ComparisonSupplierDetail> Suppliers,
    IReadOnlyList<ComparisonSilentSupplier> WithoutPrices,
    IReadOnlyList<ComparisonItemDetail> Items,
    int ItemCount,
    int OfferedCount,
    decimal? SelectedTotal,
    IReadOnlyList<ComparisonNote> Problems,
    IReadOnlyList<ComparisonNote> ToConfirm,
    string Stamp);

/// <summary>One comparison as its window shows it, with one of its versions.</summary>
/// <param name="Revision">The number of the version that is shown.</param>
/// <param name="Status">Where the comparison stands; of a version before the latest, always <c>completed</c>.</param>
/// <param name="LatestRevision">The number of the latest version. One before it stays as it was completed.</param>
/// <param name="Versions">All of them, the latest first.</param>
/// <param name="Chain">The records that belong together with it, as far as the person may see them.</param>
public sealed record PriceComparisonDetail(
    long Id,
    string Number,
    int Revision,
    string Status,
    int LatestRevision,
    IReadOnlyList<RecordVersion> Versions,
    long RfqId,
    string RfqNumber,
    string? RfqTitle,
    long CustomerId,
    string CustomerCode,
    string CustomerName,
    string? CustomerRfqNumber,
    string? Remarks,
    ComparisonFigures Figures,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    DateTimeOffset? CompletedAt,
    string? CompletedByName,
    IReadOnlyList<RecordStep> Chain,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    uint Version);

/// <summary>An RFQ whose prices can be compared: approved or sent, and at least one supplier has given a price.</summary>
/// <param name="SuppliersWithPrices">How many suppliers have given prices. An RFQ that is asked for by its id is answered whether or not there are any.</param>
/// <param name="ComparisonId">The comparison it already has: there is one for an RFQ.</param>
/// <param name="ComparisonStatus">Where that one stands, in the words of the list.</param>
public sealed record ComparisonRfqOption(
    long Id,
    string Number,
    string? Title,
    string CustomerCode,
    string CustomerName,
    int SuppliersWithPrices,
    long? ComparisonId,
    string? ComparisonNumber,
    string? ComparisonStatus);

// ---- What a person puts in --------------------------------------------------------------------------------------------------------

public sealed record CreatePriceComparisonInput
{
    public long? RfqId { get; init; }
}

public sealed record ComparisonRateInput
{
    public string? Currency { get; init; }

    /// <summary>Null takes the day's rate, if there is one.</summary>
    public decimal? Rate { get; init; }
}

/// <summary>What a person says about one item, as a whole.</summary>
public sealed record ComparisonLineInput
{
    public string? Key { get; init; }

    public decimal? Quantity { get; init; }

    public long? UnitId { get; init; }

    /// <summary><c>lowest</c>, <c>supplier</c>, <c>not_quoted</c> or <c>left_out</c>.</summary>
    public string? Choice { get; init; }

    /// <summary>The supplier, when one is chosen.</summary>
    public long? SupplierId { get; init; }

    public string? Reason { get; init; }
}

/// <summary>What a person has put in, whether to look what comes of it, to save it, or to complete the comparison with it. It is the same for all three.</summary>
public record ComparisonInput
{
    public string? Currency { get; init; }

    /// <summary>The rates the person sees. One that is left out stays what it is; with another currency than before, it is the day's.</summary>
    public IReadOnlyList<ComparisonRateInput>? Rates { get; init; }

    /// <summary>Take the day's rate for every currency, whatever was typed. If the source cannot be reached, the rates stay.</summary>
    public bool TodaysRates { get; init; }

    public string? Remarks { get; init; }

    /// <summary>The items the person has decided about. One that is left out stays as it is.</summary>
    public IReadOnlyList<ComparisonLineInput>? Lines { get; init; }
}

public sealed record SavePriceComparisonInput : ComparisonInput
{
    public uint? Version { get; init; }
}

public sealed record CompletePriceComparisonInput : ComparisonInput
{
    public uint? Version { get; init; }

    /// <summary>The stamp of the figures the person was looking at.</summary>
    public string? Stamp { get; init; }

    /// <summary>The person has read what was pointed out.</summary>
    public bool Acknowledged { get; init; }
}

// ---- Requests ---------------------------------------------------------------------------------------------------------------------

public sealed record ListPriceComparisonsQuery(PageRequest Page, string? Status, long? RfqId, long? CustomerId) : IQuery<PagedResult<PriceComparisonSummary>>;

/// <param name="Revision">The version to show; the latest when it is left out.</param>
public sealed record GetPriceComparisonQuery(long Id, bool IncludeDeleted, int? Revision = null) : IQuery<PriceComparisonDetail>;

/// <param name="Compared">Search the RFQs that have a comparison, to filter the list by one, instead of those that can be given one.</param>
public sealed record ListComparisonRfqOptionsQuery(string? Search, IReadOnlyList<long>? Ids, int? Take, bool Compared = false) : IQuery<IReadOnlyList<ComparisonRfqOption>>;

public sealed record CreatePriceComparisonCommand(CreatePriceComparisonInput Input) : ICommand<PriceComparisonDetail>;

/// <summary>What would come of this input. Nothing is saved.</summary>
public sealed record PreviewPriceComparisonQuery(long Id, ComparisonInput Input) : IQuery<ComparisonFigures>;

public sealed record SavePriceComparisonCommand(long Id, SavePriceComparisonInput Input) : ICommand<PriceComparisonDetail>;

/// <summary>Saves the input and completes the comparison with it. It saves itself, and starts over when a quotation is changed at the same moment.</summary>
public sealed record CompletePriceComparisonCommand(long Id, CompletePriceComparisonInput Input) : IRequest<PriceComparisonDetail>;

/// <summary>Takes a completed comparison back, to change it.</summary>
public sealed record ReopenPriceComparisonCommand(long Id) : IRequest<PriceComparisonDetail>;

public sealed record DeletePriceComparisonCommand(long Id) : IRequest<Unit>;

public sealed record RestorePriceComparisonCommand(long Id) : IRequest<PriceComparisonDetail>;

/// <summary>The words the API speaks, in one place.</summary>
internal static class ComparisonWire
{
    /// <param name="closedAs">How its proposal ended, if it has: that is what counts then.</param>
    public static string Of(PriceComparisonStatus status, ProposalOutcome? closedAs) =>
        closedAs is { } outcome ? ProposalWire.Of(outcome) : status == PriceComparisonStatus.Completed ? Completed : "draft";

    public const string Completed = "completed";

    public static string Of(ComparisonChoice choice) => choice switch
    {
        ComparisonChoice.Supplier => "supplier",
        ComparisonChoice.NotQuoted => "not_quoted",
        ComparisonChoice.LeftOut => "left_out",
        _ => "lowest",
    };

    public static ComparisonChoice? ChoiceOf(string? word) => word switch
    {
        "lowest" => ComparisonChoice.Lowest,
        "supplier" => ComparisonChoice.Supplier,
        "not_quoted" => ComparisonChoice.NotQuoted,
        "left_out" => ComparisonChoice.LeftOut,
        _ => null,
    };

    public static string? Of(ComparisonOutcome? outcome) => outcome switch
    {
        ComparisonOutcome.Offered => "offered",
        ComparisonOutcome.NotQuoted => "not_quoted",
        ComparisonOutcome.LeftOut => "left_out",
        _ => null,
    };
}

/// <summary>Which comparisons a list shows. <c>All</c> is everything that is not deleted.</summary>
internal enum ComparisonStatusFilter
{
    All,
    Draft,
    Completed,
    Finalised,
    NotAccepted,
    Deleted,
}

internal static class ComparisonStatusFilters
{
    /// <summary>Nothing, blank and "all" mean everything not deleted. The words are not case-sensitive. Anything else is not a status.</summary>
    public static bool TryParse(string? value, out ComparisonStatusFilter filter)
    {
        (var known, filter) = value?.Trim().ToLowerInvariant() switch
        {
            null or "" or "all" => (true, ComparisonStatusFilter.All),
            "draft" => (true, ComparisonStatusFilter.Draft),
            "completed" => (true, ComparisonStatusFilter.Completed),
            "finalised" => (true, ComparisonStatusFilter.Finalised),
            "not_accepted" => (true, ComparisonStatusFilter.NotAccepted),
            "deleted" => (true, ComparisonStatusFilter.Deleted),
            _ => (false, ComparisonStatusFilter.All),
        };
        return known;
    }

    public static ComparisonStatusFilter Of(string? value) => TryParse(value, out var filter) ? filter : ComparisonStatusFilter.All;
}

internal static class ComparisonErrorsOf
{
    public static readonly Error NotFound = Error.NotFound("price_comparison.not_found", "The price comparison was not found.");

    public static readonly Error VersionNotFound = Error.NotFound("price_comparison.version_not_found", "This price comparison has no such version.");

    public static readonly Error RfqUnavailable = OnField("price_comparison.rfq_unavailable", "rfqId", "Choose an RFQ that is approved or has been sent.");

    public static readonly Error NoPrices = OnField("price_comparison.no_prices", "rfqId", "No supplier has given a price for this RFQ yet. Put the prices into a supplier quotation first.");

    /// <summary>An RFQ has one comparison: it is opened, not made again.</summary>
    public static Error AlreadyThere(string rfqNumber, string number) =>
        CommonErrors.ConflictOnField("price_comparison.already_there", "rfqId", $"{rfqNumber} already has price comparison {number}. Open that one.");

    public static Error AlreadyThere() =>
        CommonErrors.ConflictOnField("price_comparison.already_there", "rfqId", "This RFQ already has a price comparison. Open that one.");

    public static readonly Error LineNotFound = OnField("price_comparison.line_not_found", "lines", "One of the items is no longer in this comparison. Reload it and try again.");

    public static readonly Error UnitUnavailable = OnField("price_comparison.unit_unavailable", "lines", "One of the units of measure is no longer offered. Choose another.");

    public static readonly Error SupplierUnavailable = OnField("price_comparison.supplier_unavailable", "lines", "One of the suppliers has no quotation for this RFQ any more. Reload the comparison and select again.");

    /// <summary>What the person was looking at is not what the suppliers offer now: they look again before they complete it.</summary>
    public static readonly Error PricesChanged = Error.Conflict(
        "price_comparison.prices_changed",
        "The prices have changed since you opened this comparison. They are shown as they are now: look at them, and complete it again.");

    public static Error NotReady(IReadOnlyList<ComparisonNote> problems) =>
        Error.BusinessRule("price_comparison.not_ready", string.Join(' ', problems.Select(problem => problem.Message)));

    public static Error NeedsAcknowledgement(int count) =>
        Error.Conflict("price_comparison.needs_acknowledgement", $"{(count == 1 ? "One thing about the selected prices was" : $"{count} things about the selected prices were")} pointed out. Read it and confirm to complete the comparison.");

    /// <summary>The prices of this comparison are what is being approved, or was: they stay until the cost sheet is taken back.</summary>
    public static Error CostedAlready(string number, string costSheetNumber) =>
        Error.Conflict("price_comparison.cost_sheet_submitted", $"Cost sheet {costSheetNumber} was submitted with the prices of {number}. Take the cost sheet back first, with Change again there.");

    /// <summary>A cost sheet, even one that is only a draft, stands on its comparison.</summary>
    public static Error HasCostSheet(string number, string costSheetNumber) =>
        Error.Conflict("price_comparison.in_use", $"Cost sheet {costSheetNumber} was made from {number}. Delete the cost sheet first.");

    public static Error TooManySuppliersForPdf(int count) =>
        Error.BusinessRule("price_comparison.too_many_suppliers", $"The prices of {count} suppliers do not fit beside each other on a page. Choose Excel instead.");

    private static Error OnField(string code, string field, string message) => Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });
}
