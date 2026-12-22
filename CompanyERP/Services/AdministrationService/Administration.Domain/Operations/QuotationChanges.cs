using System.Globalization;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>What one version asks differently of one item, in words for a person: "Quantity was 10".</summary>
public sealed record QuotationLineChange(int Number, bool IsNew, IReadOnlyList<string> Words);

/// <summary>
/// What a revision changes, worked out in one place for the window, for the sheet the supplier gets (where the changed items are marked) and for the log. It compares what was asked, never what was answered.
/// </summary>
/// <remarks>
/// The words say what was asked before. In the sheet that can be the very thing a revision takes out: earlier words that name the customer. The sheet therefore says which of them are not to be repeated
/// (<c>untold</c>), and then only that they changed.
/// </remarks>
public static class QuotationChanges
{
    /// <summary>What is asked differently of an item. Nothing for one that is asked as before.</summary>
    /// <param name="untold">Which earlier words are not repeated; none when it is left out.</param>
    public static QuotationLineChange? Of(QuotationLineAsked? before, QuotationLineAsked now, Func<string, bool>? untold = null)
    {
        ArgumentNullException.ThrowIfNull(now);
        if (before is null)
        {
            return new QuotationLineChange(now.Number, true, ["New item"]);
        }

        var words = new List<string>();
        if (before.Quantity != now.Quantity)
        {
            words.Add($"Quantity was {Number(before.Quantity)}");
        }

        if (!Same(before.UnitCode, now.UnitCode))
        {
            words.Add($"Unit was {Or(before.UnitCode)}");
        }

        if (before.RequiredDate != now.RequiredDate)
        {
            words.Add($"Needed by was {Or(before.RequiredDate?.ToString("d MMM yyyy", CultureInfo.InvariantCulture))}");
        }

        if (!Same(before.Description, now.Description))
        {
            words.Add("Description changed");
        }

        if (!Same(before.Specification, now.Specification))
        {
            words.Add("Specification changed");
        }

        if (!Same(before.ManufacturerName, now.ManufacturerName))
        {
            words.Add(Was("Manufacturer", "was", before.ManufacturerName, untold));
        }

        if (!Same(before.PartNumber, now.PartNumber))
        {
            words.Add(Was("Part number", "was", before.PartNumber, untold));
        }

        return words.Count == 0 ? null : new QuotationLineChange(now.Number, false, words);
    }

    /// <summary>What each item of a version is asked differently, by its number; only the ones that are.</summary>
    /// <param name="untold">Which earlier words are not repeated; none when it is left out.</param>
    public static IReadOnlyDictionary<int, QuotationLineChange> Between(IEnumerable<QuotationLineAsked> before, IEnumerable<QuotationLineAsked> now, Func<string, bool>? untold = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(now);
        var earlier = before.ToDictionary(line => line.Number);
        return now.Select(line => Of(earlier.GetValueOrDefault(line.Number), line, untold)).OfType<QuotationLineChange>().ToDictionary(change => change.Number);
    }

    /// <summary>The numbers of the items that are no longer asked for, in order.</summary>
    public static IReadOnlyList<int> LeftOut(IEnumerable<QuotationLineAsked> before, IEnumerable<QuotationLineAsked> now)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(now);
        var kept = now.Select(line => line.Number).ToHashSet();
        return [.. before.Select(line => line.Number).Where(number => !kept.Contains(number)).Order()];
    }

    /// <summary>What is asked differently beside the items: the day to reply by, the currency, the delivery terms. The message is not among them: each version has its own.</summary>
    /// <param name="untold">Which earlier words are not repeated; none when it is left out.</param>
    public static IReadOnlyList<string> Terms(QuotationAsked before, QuotationAsked now, Func<string, bool>? untold = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(now);
        var words = new List<string>();
        if (before.ReplyBy != now.ReplyBy)
        {
            words.Add($"Reply by was {Or(before.ReplyBy?.ToString("d MMM yyyy", CultureInfo.InvariantCulture))}");
        }

        if (!Same(before.Currency, now.Currency))
        {
            words.Add($"Currency was {Or(before.Currency)}");
        }

        if (!Same(before.DeliveryTerms, now.DeliveryTerms))
        {
            words.Add(Was("Delivery terms", "were", before.DeliveryTerms, untold));
        }

        return words;
    }

    /// <summary>The same changes for the log: which items, and in what, without repeating their words.</summary>
    public static IReadOnlyList<string> Summary(IReadOnlyDictionary<int, QuotationLineChange> changed, IReadOnlyList<int> leftOut, IReadOnlyList<string> terms)
    {
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(leftOut);
        ArgumentNullException.ThrowIfNull(terms);
        return
        [
            .. terms,
            .. changed.Values.OrderBy(change => change.Number).Select(change => $"Item {change.Number.ToString(CultureInfo.InvariantCulture)}: {string.Join(", ", change.Words)}"),
            .. leftOut.Select(number => $"Item {number.ToString(CultureInfo.InvariantCulture)}: left out"),
        ];
    }

    /// <summary>
    /// The same changes, made to what another supplier was asked. It gets only what this revision changes: an item that both were asked about is changed in the same way (what the other was asked
    /// differently before stays different), one that is left out is left out, and one that is added is added under that supplier's own next number. Items it was never asked about stay out. One that is new to
    /// the first supplier and not to the other is not added: the other would be asked for it twice.
    /// </summary>
    /// <param name="before">What the first supplier was asked last.</param>
    /// <param name="after">What it is asked now.</param>
    /// <param name="theirs">What the other supplier was asked last.</param>
    /// <param name="nextNumber">The first number the other supplier's sheet has never used.</param>
    public static IReadOnlyList<QuotationLineAsked> CarryOver(IReadOnlyList<QuotationLineAsked> before, IReadOnlyList<QuotationLineAsked> after, IReadOnlyList<QuotationLineAsked> theirs, int nextNumber)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(theirs);
        var earlier = before.ToDictionary(line => line.Number);
        var now = after.ToDictionary(line => line.Number);
        var result = new List<QuotationLineAsked>();
        foreach (var line in theirs)
        {
            if (before.FirstOrDefault(candidate => IsSameItem(candidate, line)) is not { } was)
            {
                result.Add(line);
            }
            else if (now.TryGetValue(was.Number, out var changed))
            {
                result.Add(Apply(line, was, changed));
            }
        }

        foreach (var added in after.Where(line => !earlier.ContainsKey(line.Number)))
        {
            // A second line for what the first supplier was asked about already is meant as a second line, and is one for the other too.
            if (before.Any(line => IsSameThing(line, added)) || !theirs.Any(line => IsSameThing(line, added)))
            {
                result.Add(added with { Number = nextNumber++ });
            }
        }

        return result;
    }

    /// <summary>Whether two suppliers were asked by the same line: the same line of the RFQ; or, for something that only revisions asked for, the same item or the same words.</summary>
    private static bool IsSameItem(QuotationLineAsked one, QuotationLineAsked other) =>
        one.RfqLineId is not null || other.RfqLineId is not null ? one.RfqLineId == other.RfqLineId : IsSameThing(one, other);

    /// <summary>Whether two lines ask for the same thing, whichever way each came to be: the same item of the company; or, when neither is one, the same words.</summary>
    private static bool IsSameThing(QuotationLineAsked one, QuotationLineAsked other) =>
        one.ItemId is not null || other.ItemId is not null
            ? one.ItemId == other.ItemId
            : Same(one.Description, other.Description) && Same(one.ManufacturerName, other.ManufacturerName) && Same(one.PartNumber, other.PartNumber);

    private static QuotationLineAsked Apply(QuotationLineAsked theirs, QuotationLineAsked was, QuotationLineAsked now) => theirs with
    {
        Description = Same(was.Description, now.Description) ? theirs.Description : now.Description,
        Specification = Same(was.Specification, now.Specification) ? theirs.Specification : now.Specification,
        ManufacturerName = Same(was.ManufacturerName, now.ManufacturerName) ? theirs.ManufacturerName : now.ManufacturerName,
        PartNumber = Same(was.PartNumber, now.PartNumber) ? theirs.PartNumber : now.PartNumber,
        Quantity = was.Quantity == now.Quantity ? theirs.Quantity : now.Quantity,
        UnitId = was.UnitId == now.UnitId ? theirs.UnitId : now.UnitId,
        UnitCode = was.UnitId == now.UnitId ? theirs.UnitCode : now.UnitCode,
        RequiredDate = was.RequiredDate == now.RequiredDate ? theirs.RequiredDate : now.RequiredDate,
    };

    private static bool Same(string? one, string? other) => string.Equals(one?.Trim() ?? string.Empty, other?.Trim() ?? string.Empty, StringComparison.Ordinal);

    private static string Was(string what, string was, string? before, Func<string, bool>? untold) =>
        before is not null && untold?.Invoke(before) == true ? $"{what} changed" : $"{what} {was} {Or(before)}";

    private static string Or(string? value) => string.IsNullOrWhiteSpace(value) ? "not said" : value.Trim();

    private static string Number(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
