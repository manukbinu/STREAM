using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CompanyERP.Administration.Domain.Operations;

// ---- What is compared -------------------------------------------------------------------------------------------------------------

/// <summary>What a person says about one item of a comparison.</summary>
public enum ComparisonChoice
{
    /// <summary>Nothing of their own: the supplier with the lowest price is selected, and when prices change it can be another.</summary>
    Lowest = 0,

    /// <summary>One supplier, chosen by the person.</summary>
    Supplier = 1,

    /// <summary>No supplier: the customer is told that there is no price for the item.</summary>
    NotQuoted = 2,

    /// <summary>The item is no part of what is offered.</summary>
    LeftOut = 3,
}

/// <summary>What becomes of one item.</summary>
public enum ComparisonOutcome
{
    /// <summary>A supplier is selected for it.</summary>
    Offered = 0,

    NotQuoted = 1,

    LeftOut = 2,
}

/// <summary>One item as one version of a supplier's quotation has it: what was asked, and what was answered.</summary>
public sealed record QuotedItem(QuotationLineAsked Asked, QuotationLineAnswer Answer);

/// <summary>One version of a supplier's quotation, as a comparison reads it.</summary>
/// <param name="DeliveryTerms">What the supplier was asked for. When it quotes on other terms, that stands in <paramref name="Remarks"/>.</param>
/// <param name="Remarks">What the supplier says about the quotation as a whole.</param>
public sealed record QuotedVersion(int Number, DateOnly? ValidUntil, string? DeliveryTerms, IReadOnlyList<QuotedItem> Items, string? Remarks = null)
{
    public bool HasPrices => Items.Any(item => item.Answer.UnitPrice is not null);
}

/// <summary>One supplier's quotation for the RFQ, with all its versions.</summary>
/// <param name="IsChecked">Whether somebody has looked at what came in last.</param>
public sealed record QuotedBy(long SupplierId, string SupplierCode, long QuotationId, string QuotationNumber, bool IsChecked, IReadOnlyList<QuotedVersion> Versions)
{
    /// <summary>The version whose prices count: the latest that has any. Null while the supplier has given none.</summary>
    public QuotedVersion? Counting => Versions.Where(version => version.HasPrices).MaxBy(version => version.Number);

    public int LatestNumber => Versions.Count == 0 ? SupplierQuotationRevision.Original : Versions.Max(version => version.Number);
}

/// <summary>One item of a comparison: what it is, how many of it and per what unit, and what a person has said about it.</summary>
/// <param name="Key">What it is found by in the suppliers' quotations (<see cref="ComparisonKeys"/>).</param>
public sealed record ComparedLine(
    int Number,
    string Key,
    string Description,
    string? Specification,
    string? ManufacturerName,
    string? PartNumber,
    decimal Quantity,
    long? UnitId,
    string? UnitCode,
    ComparisonChoice Choice = ComparisonChoice.Lowest,
    long? ChosenSupplierId = null,
    string? Reason = null);

/// <summary>What the prices are compared in, and on what day.</summary>
/// <param name="Currency">The currency of the comparison; null while nobody has chosen it, and then no price can be compared.</param>
/// <param name="Rates">What one unit of each other currency is worth in it.</param>
public sealed record ComparisonTerms(string? Currency, IReadOnlyDictionary<string, decimal> Rates, DateOnly Today)
{
    public decimal? RateOf(string currency) =>
        string.Equals(currency, Currency, StringComparison.Ordinal) ? 1m : Rates.TryGetValue(currency, out var rate) ? rate : null;
}

// ---- What comes of it -------------------------------------------------------------------------------------------------------------

/// <summary>Something a person is told in a comparison: a stable code, and words they can act on.</summary>
/// <param name="Blocks">It keeps a price from being compared, so that it cannot be selected.</param>
public sealed record ComparisonNote(string Code, string Message, bool Blocks = false);

/// <summary>What one supplier says about one item. Without a price it was asked for the item and gave none.</summary>
/// <param name="Version">The version of its quotation that this is from.</param>
/// <param name="LineNumber">The number of the item in that quotation.</param>
/// <param name="Rate">What one unit of the supplier's currency is worth in the comparison's.</param>
/// <param name="Price">The unit price in the comparison's currency.</param>
/// <param name="Amount">What the whole quantity costs at that price, in the decimals the currency has.</param>
/// <param name="IsLowest">Nobody's price that can be compared is lower. Suppliers with the same price all have it.</param>
public sealed record ComparedOffer(
    long SupplierId,
    long QuotationId,
    int Version,
    int LineNumber,
    decimal? UnitPrice,
    string? Currency,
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
    IReadOnlyList<ComparisonNote> Notes)
{
    /// <summary>Whether it can be selected: there is a price, and nothing keeps it from being compared.</summary>
    public bool CanBeSelected => UnitPrice is not null && Amount is not null && !Notes.Any(note => note.Blocks);
}

/// <summary>One item with everybody's offer for it.</summary>
/// <param name="LowestSupplierId">Whose price is selected when nobody chooses; null when there is none above 0 that can be compared.</param>
/// <param name="SelectedSupplierId">Whose price is selected.</param>
/// <param name="Outcome">What becomes of the item; null while that is still to be decided.</param>
/// <param name="NeedsReason">Another supplier is selected although one has a lower price, so it has to be said why.</param>
public sealed record ComparedItem(ComparedLine Line, IReadOnlyList<ComparedOffer> Offers, long? LowestSupplierId, long? SelectedSupplierId, ComparisonOutcome? Outcome, bool NeedsReason)
{
    public ComparedOffer? Selected => SelectedSupplierId is { } id ? Offers.FirstOrDefault(offer => offer.SupplierId == id) : null;
}

/// <summary>One supplier that has given prices, beside the others.</summary>
/// <param name="Version">The version of its quotation whose prices count.</param>
/// <param name="DeliveryTerms">What it was asked for in that version.</param>
/// <param name="Remarks">What it says there about the quotation as a whole: other terms, a cost that comes on top.</param>
/// <param name="ItemsPriced">For how many of the items it has a price that can be compared: <paramref name="Total"/> is the amount of those.</param>
public sealed record ComparedSupplier(
    long SupplierId,
    string Code,
    long QuotationId,
    string QuotationNumber,
    int Version,
    DateOnly? ValidUntil,
    string? DeliveryTerms,
    int ItemsPriced,
    decimal Total,
    IReadOnlyList<ComparisonNote> Notes,
    string? Remarks = null);

/// <summary>The prices of an RFQ side by side.</summary>
/// <param name="ItemCount">How many items there are, without the ones that are left out.</param>
/// <param name="OfferedCount">For how many of them a supplier is selected.</param>
/// <param name="SelectedTotal">What the selected prices come to; null while the currency is still to be chosen.</param>
/// <param name="Problems">What has to be put right before the comparison can be completed.</param>
/// <param name="ToConfirm">What a person has to have read before it can be completed: what is unusual about the prices that are selected.</param>
/// <param name="Stamp">Changes with everything the suppliers offer, and with nothing a person chooses: who sends it back has seen these prices.</param>
public sealed record ComparisonResult(
    IReadOnlyList<ComparedSupplier> Suppliers,
    IReadOnlyList<ComparedItem> Items,
    int ItemCount,
    int OfferedCount,
    decimal? SelectedTotal,
    IReadOnlyList<ComparisonNote> Problems,
    IReadOnlyList<ComparisonNote> ToConfirm,
    string Stamp);

/// <summary>
/// What an item is found by in every supplier's quotation: the RFQ's line; for something that only revisions ask for, the company's item; and for what is neither, exactly the same words (its description,
/// manufacturer and part number, as <see cref="QuotationChanges.CarryOver"/> tells two suppliers' items to be the same). Never by likeness: what is not surely the same thing stands in a row of its own.
/// </summary>
public static class ComparisonKeys
{
    public const int MaxLength = 40;

    /// <summary>The key of each of these lines, in their order. When one thing is asked for twice, the second line is the second in every quotation.</summary>
    public static IReadOnlyList<string> Of(IEnumerable<QuotationLineAsked> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var keys = new List<string>();
        foreach (var line in lines)
        {
            var key = Of(line);
            var times = seen[key] = seen.GetValueOrDefault(key) + 1;
            keys.Add(times == 1 ? key : string.Create(CultureInfo.InvariantCulture, $"{key}-{times}"));
        }

        return keys;
    }

    private static string Of(QuotationLineAsked line) =>
        line.RfqLineId is { } rfqLine ? string.Create(CultureInfo.InvariantCulture, $"rfq-{rfqLine}")
        : line.ItemId is { } item ? string.Create(CultureInfo.InvariantCulture, $"item-{item}")
        : $"words-{Hash(string.Join('\u001f', line.Description.Trim(), line.ManufacturerName?.Trim(), line.PartNumber?.Trim()))}";

    private static string Hash(string words) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(words)))[..24];
}

/// <summary>
/// Compares what the suppliers quote for an RFQ, item by item (docs/adr/0069): which price of each supplier counts, what it is in one currency, which is the lowest, which is selected, and what a person has
/// to look at. It works on what it is given and reads nothing, so the window, the list, the printed page and the completing of a comparison say the same.
/// </summary>
public static class PriceComparing
{
    /// <summary>How many decimals a price in the comparison's currency is kept with.</summary>
    public const int PriceDecimals = 6;

    /// <summary>How many decimals an exchange rate can have.</summary>
    public const int MaxRateDecimals = 12;

    public const decimal MaxRate = 1_000_000_000m;

    /// <summary>The most an amount can be. A price or an amount above it is not compared.</summary>
    public const decimal MaxAmount = 999_999_999_999_999.999m;

    private const string Day = "d MMM yyyy";

    private sealed record Column(QuotedBy Quotation, QuotedVersion Counting, IReadOnlyDictionary<string, (QuotedVersion From, QuotedItem Item)> Answers);

    /// <summary>
    /// What one unit of a currency is worth in another, from what a unit of each is worth in a third. It has six decimals, and more when it is small, so that a weak currency is not rounded away; null when
    /// it cannot be told.
    /// </summary>
    public static decimal? RateBetween(decimal valueOfOne, decimal valueOfTarget)
    {
        if (valueOfOne <= 0 || valueOfTarget <= 0)
        {
            return null;
        }

        var rate = valueOfOne / valueOfTarget;
        var decimals = PriceDecimals;
        for (var edge = 0.1m; rate < edge && decimals < MaxRateDecimals; edge /= 10)
        {
            decimals++;
        }

        rate = decimal.Round(rate, decimals, MidpointRounding.AwayFromZero);
        return rate is <= 0 or > MaxRate ? null : rate;
    }

    /// <summary>What there is to compare, each with its key: every line of the RFQ, and after them what only a revision asks for, once each, supplier by supplier in the order of their IDs.</summary>
    public static IReadOnlyList<(string Key, QuotationLineAsked Asked)> ItemsOf(IReadOnlyList<QuotationLineAsked> rfqLines, IReadOnlyList<QuotedBy> quotations)
    {
        ArgumentNullException.ThrowIfNull(rfqLines);
        ArgumentNullException.ThrowIfNull(quotations);
        var items = ComparisonKeys.Of(rfqLines).Zip(rfqLines).ToList();
        var known = items.Select(item => item.First).ToHashSet(StringComparer.Ordinal);
        foreach (var column in Columns(quotations))
        {
            var asked = column.Counting.Items.Select(item => item.Asked).OrderBy(line => line.Number).ToList();
            items.AddRange(ComparisonKeys.Of(asked).Zip(asked).Where(item => item.Second.RfqLineId is null && known.Add(item.First)));
        }

        return items;
    }

    /// <summary>The currencies the prices that count are in, in alphabetical order: each of them needs a rate, but the one that is compared in.</summary>
    public static IReadOnlyList<string> CurrenciesOf(IReadOnlyList<QuotedBy> quotations)
    {
        ArgumentNullException.ThrowIfNull(quotations);
        return
        [
            .. Columns(quotations)
                .SelectMany(column => column.Answers.Values)
                .Where(answer => answer.Item.Answer.UnitPrice is not null)
                .Select(answer => answer.Item.Answer.Currency)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <param name="supplierToChoose">The numbers of the quotations for the RFQ whose supplier nobody has chosen yet: their prices are not compared, and that is said.</param>
    public static ComparisonResult Compare(ComparisonTerms terms, IReadOnlyList<ComparedLine> lines, IReadOnlyList<QuotedBy> quotations, IReadOnlyList<string> supplierToChoose)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(quotations);
        ArgumentNullException.ThrowIfNull(supplierToChoose);

        var columns = Columns(quotations);
        var items = lines.OrderBy(line => line.Number).Select(line => Item(terms, line, columns)).ToList();
        var suppliers = columns.ConvertAll(column => Supplier(terms, column, items));
        var counted = items.FindAll(item => item.Outcome != ComparisonOutcome.LeftOut);
        var selected = counted.Select(item => item.Selected).OfType<ComparedOffer>().ToList();

        return new ComparisonResult(
            suppliers,
            items,
            counted.Count,
            selected.Count,
            terms.Currency is null ? null : selected.Sum(offer => offer.Amount ?? 0),
            Problems(terms, suppliers, items),
            ToConfirm(suppliers, items, supplierToChoose),
            Stamp(terms, suppliers, items, supplierToChoose));
    }

    // ---- The offers ------------------------------------------------------------------------------------------------------------

    /// <summary>The suppliers that have given prices, in the order of their IDs, each with what it says about every item of the version that counts.</summary>
    private static List<Column> Columns(IReadOnlyList<QuotedBy> quotations) =>
    [
        .. quotations
            .Where(quotation => quotation.Counting is not null)
            .OrderBy(quotation => quotation.SupplierCode, StringComparer.OrdinalIgnoreCase).ThenBy(quotation => quotation.SupplierId)
            .Select(quotation => new Column(quotation, quotation.Counting!, AnswersOf(quotation, quotation.Counting!))),
    ];

    private static Dictionary<string, (QuotedVersion From, QuotedItem Item)> AnswersOf(QuotedBy quotation, QuotedVersion counting)
    {
        var asked = counting.Items.OrderBy(item => item.Asked.Number).ToList();
        return ComparisonKeys.Of(asked.Select(item => item.Asked)).Zip(asked).ToDictionary(pair => pair.First, pair => LastAnswer(quotation, counting, pair.Second), StringComparer.Ordinal);
    }

    /// <summary>What the supplier says about an item: in the version that counts, or, if it gives no price for it there, the last price it gave before. What was asked for that earlier price goes with it.</summary>
    private static (QuotedVersion From, QuotedItem Item) LastAnswer(QuotedBy quotation, QuotedVersion counting, QuotedItem item)
    {
        if (item.Answer.UnitPrice is not null)
        {
            return (counting, item);
        }

        foreach (var earlier in quotation.Versions.Where(version => version.Number < counting.Number).OrderByDescending(version => version.Number))
        {
            if (earlier.Items.FirstOrDefault(candidate => candidate.Asked.Number == item.Asked.Number && candidate.Answer.UnitPrice is not null) is { } priced)
            {
                return (earlier, priced);
            }
        }

        return (counting, item);
    }

    private static ComparedItem Item(ComparisonTerms terms, ComparedLine line, List<Column> columns)
    {
        var offers = new List<ComparedOffer>();
        foreach (var column in columns)
        {
            if (column.Answers.TryGetValue(line.Key, out var answer))
            {
                offers.Add(Offer(terms, line, column, answer.From, answer.Item));
            }
        }

        // The columns are in the order of the suppliers' IDs and the sort keeps it, so of two that are as cheap and as quick the first ID is taken. A price of 0 is never taken by itself.
        var lowest = offers
            .Where(offer => offer is { CanBeSelected: true, UnitPrice: > 0 })
            .OrderBy(offer => offer.Price)
            .ThenBy(offer => offer.DeliveryDays ?? int.MaxValue)
            .FirstOrDefault();
        if (lowest is not null)
        {
            offers = offers.ConvertAll(offer => offer with { IsLowest = offer is { CanBeSelected: true, UnitPrice: > 0 } && offer.Price == lowest.Price });
        }

        var chosen = line.Choice == ComparisonChoice.Supplier ? offers.Find(offer => offer.SupplierId == line.ChosenSupplierId && offer.CanBeSelected) : null;
        var selected = line.Choice == ComparisonChoice.Lowest ? lowest : chosen;
        ComparisonOutcome? outcome = line.Choice switch
        {
            ComparisonChoice.LeftOut => ComparisonOutcome.LeftOut,
            ComparisonChoice.NotQuoted => ComparisonOutcome.NotQuoted,
            _ when selected is not null => ComparisonOutcome.Offered,

            // Nobody gave a price: there is nothing to decide. If somebody did and it cannot be taken by itself, a person looks.
            ComparisonChoice.Lowest when offers.TrueForAll(offer => offer.UnitPrice is null) => ComparisonOutcome.NotQuoted,
            _ => null,
        };

        return new ComparedItem(line, offers, lowest?.SupplierId, selected?.SupplierId, outcome, selected is not null && lowest is not null && selected.Price > lowest.Price);
    }

    private static ComparedOffer Offer(ComparisonTerms terms, ComparedLine line, Column column, QuotedVersion from, QuotedItem item)
    {
        var (asked, said) = item;
        var offer = new ComparedOffer(
            column.Quotation.SupplierId,
            column.Quotation.QuotationId,
            from.Number,
            asked.Number,
            said.UnitPrice,
            said.UnitPrice is null ? null : said.Currency,
            null,
            null,
            null,
            said.DeliveryDays,
            from.ValidUntil,
            said.CountryOfOrigin,
            said.OfferedManufacturer,
            said.OfferedPartNumber,
            said.Remarks,
            false,
            []);
        if (said.UnitPrice is not { } unitPrice)
        {
            return offer;
        }

        var notes = new List<ComparisonNote>();
        decimal? rate = null;
        (decimal Price, decimal Amount)? worth = null;
        if (said.Currency is not { } currency)
        {
            notes.Add(new ComparisonNote("no_currency", "The quotation does not say in which currency this price is.", Blocks: true));
        }
        else if (terms.Currency is not { } target)
        {
            notes.Add(new ComparisonNote("currency_to_choose", "Choose the currency of the comparison first.", Blocks: true));
        }
        else if (terms.RateOf(currency) is not { } known)
        {
            notes.Add(new ComparisonNote("no_rate", $"There is no exchange rate for {currency}.", Blocks: true));
        }
        else
        {
            rate = known;
            worth = Worth(unitPrice, known, line.Quantity, target);
            if (worth is null)
            {
                notes.Add(new ComparisonNote("too_large", "The amount is too large to be compared.", Blocks: true));
            }
        }

        var sameUnit = asked.UnitId == line.UnitId;
        if (!sameUnit)
        {
            notes.Add(new ComparisonNote("other_unit", $"The price is {Per(asked.UnitCode)}, not {Per(line.UnitCode)}.", Blocks: true));
        }
        else if (asked.Quantity != line.Quantity)
        {
            notes.Add(new ComparisonNote("other_quantity", $"Asked for {Number(asked.Quantity)}{(asked.UnitCode is null ? string.Empty : $" {asked.UnitCode}")}, not {Number(line.Quantity)}."));
        }

        if (unitPrice == 0)
        {
            notes.Add(new ComparisonNote("zero_price", "The price is 0."));
        }

        if (from.Number != column.Counting.Number)
        {
            notes.Add(new ComparisonNote("earlier_price", $"The price is of {Name(from.Number)}: {Name(column.Counting.Number)} gives none for this item."));
            if (from.ValidUntil is { } until && until < terms.Today)
            {
                notes.Add(new ComparisonNote("earlier_price_expired", $"It was valid until {until.ToString(Day, CultureInfo.InvariantCulture)}."));
            }
        }

        if (OtherWords(line, asked) is { Count: > 0 } parts)
        {
            notes.Add(new ComparisonNote("asked_differently", $"Asked for with another {Listed(parts)}."));
        }

        return offer with { Rate = rate, Price = worth?.Price, Amount = sameUnit ? worth?.Amount : null, Notes = notes };
    }

    /// <summary>A price in the comparison's currency, and what the quantity costs at it. The amount is rounded once, from the exact price. Null when it is more than can be kept.</summary>
    private static (decimal Price, decimal Amount)? Worth(decimal unitPrice, decimal rate, decimal quantity, string currency)
    {
        try
        {
            var exact = unitPrice * rate;
            var price = decimal.Round(exact, PriceDecimals, MidpointRounding.AwayFromZero);
            var amount = decimal.Round(exact * quantity, Currencies.DecimalsOf(currency), MidpointRounding.AwayFromZero);
            return price > MaxAmount || amount > MaxAmount ? null : (price, amount);
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    private static List<string> OtherWords(ComparedLine line, QuotationLineAsked asked)
    {
        var parts = new List<string>();
        void Add(string part, string? here, string? there)
        {
            if (!string.Equals(here?.Trim() ?? string.Empty, there?.Trim() ?? string.Empty, StringComparison.Ordinal))
            {
                parts.Add(part);
            }
        }

        Add("description", line.Description, asked.Description);
        Add("specification", line.Specification, asked.Specification);
        Add("manufacturer", line.ManufacturerName, asked.ManufacturerName);
        Add("part number", line.PartNumber, asked.PartNumber);
        return parts;
    }

    private static ComparedSupplier Supplier(ComparisonTerms terms, Column column, List<ComparedItem> items)
    {
        var (quotation, counting, _) = column;
        var notes = new List<ComparisonNote>();
        if (!quotation.IsChecked)
        {
            notes.Add(new ComparisonNote("not_checked", "Not checked yet."));
        }

        if (counting.ValidUntil is { } until && until < terms.Today)
        {
            notes.Add(new ComparisonNote("expired", $"Valid until {until.ToString(Day, CultureInfo.InvariantCulture)}, which has passed."));
        }

        if (quotation.LatestNumber > counting.Number)
        {
            notes.Add(new ComparisonNote("later_unanswered", $"{Name(quotation.LatestNumber)} has no prices yet."));
        }

        var own = items
            .Where(item => item.Outcome != ComparisonOutcome.LeftOut)
            .Select(item => item.Offers.FirstOrDefault(offer => offer.SupplierId == quotation.SupplierId && offer.CanBeSelected))
            .OfType<ComparedOffer>()
            .ToList();
        return new ComparedSupplier(
            quotation.SupplierId,
            quotation.SupplierCode,
            quotation.QuotationId,
            quotation.QuotationNumber,
            counting.Number,
            counting.ValidUntil,
            counting.DeliveryTerms,
            own.Count,
            own.Sum(offer => offer.Amount ?? 0),
            notes,
            counting.Remarks);
    }

    // ---- What a person has to do or to read ------------------------------------------------------------------------------------

    private static List<ComparisonNote> Problems(ComparisonTerms terms, List<ComparedSupplier> suppliers, List<ComparedItem> items)
    {
        if (suppliers.Count == 0)
        {
            return [new ComparisonNote("no_prices", "No supplier has given a price yet.")];
        }

        if (terms.Currency is null)
        {
            return [new ComparisonNote("currency", "Choose the currency of the comparison.")];
        }

        var problems = new List<ComparisonNote>();
        void Add(string code, Func<ComparedItem, bool> which, Func<string, bool, string> words)
        {
            var numbers = items.Where(which).Select(item => item.Line.Number).ToList();
            if (numbers.Count > 0)
            {
                problems.Add(new ComparisonNote(code, words(Items(numbers), numbers.Count == 1)));
            }
        }

        Add(
            "undecided",
            item => item.Outcome is null && item.Line.Choice == ComparisonChoice.Lowest,
            (which, one) => $"Decide on {which}: no price above 0 can be compared. Select a supplier, or say Not quoted or Left out for {(one ? "it" : "them")}.");
        Add(
            "chosen_unavailable",
            item => item.Outcome is null && item.Line.Choice == ComparisonChoice.Supplier,
            (which, _) => $"The supplier selected for {which} has no price that can be compared any more. Select another.");
        Add(
            "reason",
            item => item.NeedsReason && string.IsNullOrWhiteSpace(item.Line.Reason),
            (which, _) => $"Say why the lowest price is not selected for {which}.");
        if (problems.Count == 0 && items.TrueForAll(item => item.Outcome != ComparisonOutcome.Offered))
        {
            problems.Add(new ComparisonNote("nothing_selected", "Select a supplier for at least one item."));
        }

        return problems;
    }

    /// <summary>What is unusual about the prices that are selected, each thing said once for a supplier, with the items it is about.</summary>
    private static List<ComparisonNote> ToConfirm(List<ComparedSupplier> suppliers, List<ComparedItem> items, IReadOnlyList<string> supplierToChoose)
    {
        var notes = new List<ComparisonNote>();
        foreach (var supplier in suppliers)
        {
            var selected = items.FindAll(item => item.SelectedSupplierId == supplier.SupplierId);
            if (selected.Count > 0)
            {
                notes.AddRange(supplier.Notes.Select(note => new ComparisonNote(note.Code, $"Supplier {supplier.Code}, quotation {supplier.QuotationNumber}: {note.Message}")));
                foreach (var found in selected.SelectMany(item => item.Selected!.Notes.Select(note => (note.Code, item.Line.Number))).GroupBy(pair => pair.Code, pair => pair.Number))
                {
                    if (Pointed(found.Key, supplier.Code, Items([.. found])) is { } words)
                    {
                        notes.Add(new ComparisonNote(found.Key, words));
                    }
                }
            }

            // A price that is not compared could be the lowest, so it is said where another is taken.
            var uncompared = items
                .Where(item => item.Outcome is ComparisonOutcome.Offered or ComparisonOutcome.NotQuoted)
                .Where(item => item.Offers.Any(offer => offer.SupplierId == supplier.SupplierId && offer.UnitPrice is not null && !offer.CanBeSelected))
                .Select(item => item.Line.Number)
                .ToList();
            if (uncompared.Count > 0)
            {
                notes.Add(new ComparisonNote("not_compared", $"The price of supplier {supplier.Code} for {Items(uncompared)} is not compared."));
            }
        }

        var nobody = items.Where(item => item is { Outcome: ComparisonOutcome.NotQuoted, Line.Choice: ComparisonChoice.Lowest }).Select(item => item.Line.Number).ToList();
        if (nobody.Count > 0)
        {
            notes.Add(new ComparisonNote("nobody_quoted", $"Nobody has given a price for {Items(nobody)}. {(nobody.Count == 1 ? "It is" : "They are")} shown as Not quoted."));
        }

        if (supplierToChoose.Count > 0)
        {
            notes.Add(SupplierToChoose(supplierToChoose));
        }

        return notes;
    }

    /// <summary>A quotation came by mail and nobody has said whose it is, so its prices are missing here.</summary>
    public static ComparisonNote SupplierToChoose(IReadOnlyList<string> numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        return new ComparisonNote(
            "supplier_to_choose",
            numbers.Count == 1
                ? $"The supplier of quotation {numbers[0]} is still to be chosen, so its prices are not compared."
                : $"The suppliers of quotations {Listed(numbers)} are still to be chosen, so their prices are not compared.");
    }

    private static string? Pointed(string code, string supplier, string items) => code switch
    {
        "zero_price" => $"Supplier {supplier} gives a price of 0 for {items}.",
        "other_quantity" => $"Supplier {supplier} was asked for another quantity of {items}.",
        "earlier_price" => $"Supplier {supplier} gives no price for {items} in its latest version, so an earlier one is used.",
        "earlier_price_expired" => $"The earlier price of supplier {supplier} for {items} is no longer valid.",
        "asked_differently" => $"Supplier {supplier} was asked for {items} in other words than here.",
        _ => null,
    };

    // ---- Words -----------------------------------------------------------------------------------------------------------------

    /// <summary>"item 3", "items 3 and 5", "items 1, 2, 3 and 14 more".</summary>
    public static string Items(IReadOnlyCollection<int> numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        const int Most = 12;
        var named = numbers.Order().Take(numbers.Count > Most ? Most - 1 : Most).Select(number => number.ToString(CultureInfo.InvariantCulture)).ToList();
        if (numbers.Count > named.Count)
        {
            named.Add($"{(numbers.Count - named.Count).ToString(CultureInfo.InvariantCulture)} more");
        }

        return $"{(numbers.Count == 1 ? "item" : "items")} {Listed(named)}";
    }

    private static string Listed(IReadOnlyList<string> parts) => parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";

    private static string Name(int version) => version == SupplierQuotationRevision.Original ? "the original" : SupplierQuotationRevision.NameOf(version);

    private static string Per(string? unit) => unit is null ? "without a unit" : $"per {unit}";

    private static string Number(decimal value) => value.ToString("#,##0.###", CultureInfo.InvariantCulture);

    // ---- The stamp -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A short text that is another one as soon as anything is another that a person decides on: a price, a rate, a day, the quantity, a supplier that is new or gone, something that is pointed out. What the
    /// person chooses is not in it, so choosing does not make it old.
    /// </summary>
    private static string Stamp(ComparisonTerms terms, List<ComparedSupplier> suppliers, List<ComparedItem> items, IReadOnlyList<string> supplierToChoose)
    {
        var text = new StringBuilder();
        void Say(params object?[] parts) =>
            text.AppendJoin('\u001f', parts.Select(part => part is decimal number ? number.ToString("0.############", CultureInfo.InvariantCulture) : Convert.ToString(part, CultureInfo.InvariantCulture))).Append('\n');

        Say(terms.Currency);
        foreach (var number in supplierToChoose.Order(StringComparer.Ordinal))
        {
            Say(number);
        }

        foreach (var supplier in suppliers)
        {
            Say(supplier.SupplierId, supplier.QuotationId, supplier.Version, supplier.ValidUntil?.DayNumber, supplier.DeliveryTerms, supplier.Remarks);
            Notes(supplier.Notes);
        }

        foreach (var item in items)
        {
            Say(item.Line.Key, item.Line.Quantity, item.Line.UnitId);
            foreach (var offer in item.Offers)
            {
                Say(
                    offer.SupplierId,
                    offer.Version,
                    offer.UnitPrice,
                    offer.Currency,
                    offer.Rate,
                    offer.DeliveryDays,
                    offer.ValidUntil?.DayNumber,
                    offer.CountryOfOrigin,
                    offer.OfferedManufacturer,
                    offer.OfferedPartNumber,
                    offer.Remarks);
                Notes(offer.Notes);
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..32];

        void Notes(IReadOnlyList<ComparisonNote> notes)
        {
            foreach (var note in notes)
            {
                Say(note.Code, note.Message);
            }
        }
    }
}
