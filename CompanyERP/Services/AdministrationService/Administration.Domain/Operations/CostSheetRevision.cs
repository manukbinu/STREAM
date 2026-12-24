using System.Text.Json;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>The profit percentage that one item has for itself.</summary>
/// <param name="Key">The item, as the price comparison tells it (<see cref="ComparisonKeys"/>).</param>
public sealed record CostItemProfit(string Key, decimal Percent);

/// <summary>
/// One version of a cost sheet: the original (0), or a revision (1, 2 and so on) that was made because the customer asked for a change. It has the number of the version of the price comparison it goes on
/// from. It keeps the profit percentages, the exchange rates of the charges and the remarks; and from the moment it is submitted, what the sheet came to and what was pointed out. Changes are logged as changes
/// of the cost sheet.
/// </summary>
[NotAudited]
public sealed class CostSheetRevision : CompanyEntity
{
    public const int MaxRevisions = SupplierQuotationRevision.MaxRevisions;
    public const int MaxRemarks = 2000;
    public const int MaxName = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private CostSheetRevision()
    {
    }

    public long CostSheetId { get; private set; }

    /// <summary>0 for the original, then 1, 2 and so on.</summary>
    public int Number { get; private set; }

    /// <summary>The currency the sheet was last saved in, which is what <see cref="Rates"/> are in. It is the comparison's: when that changes, the rates start again.</summary>
    public string? Currency { get; private set; }

    /// <summary>The profit on cost and charges together, for every item without one of its own; null while nobody has entered it.</summary>
    public decimal? ProfitPercent { get; private set; }

    /// <summary>The items that have a profit percentage of their own, as a JSON list of <see cref="CostItemProfit"/>.</summary>
    public string ItemProfitsJson { get; private set; } = "[]";

    /// <summary>What one unit of each other currency a charge is in is worth in <see cref="Currency"/>, as a JSON list of <see cref="ComparisonRate"/>.</summary>
    public string RatesJson { get; private set; } = "[]";

    /// <summary>The company's own words about the sheet as a whole. The customer never sees them.</summary>
    public string? Remarks { get; private set; }

    // ---- As it stood when it was submitted -------------------------------------------------------------------------------------

    public DateTimeOffset? SubmittedAt { get; private set; }

    public long? SubmittedBy { get; private set; }

    public string? SubmittedByName { get; private set; }

    /// <summary>How many items there are, without the ones the comparison leaves out.</summary>
    public int? ItemCount { get; private set; }

    /// <summary>How many of them have a price.</summary>
    public int? OfferedCount { get; private set; }

    public decimal? CostTotal { get; private set; }

    public decimal? ChargesTotal { get; private set; }

    public decimal? ProfitTotal { get; private set; }

    /// <summary>What the customer is asked for everything: cost, charges and profit together.</summary>
    public decimal? Total { get; private set; }

    /// <summary>What whoever approves it was told, as a JSON list of <see cref="CostNote"/>.</summary>
    public string NotesJson { get; private set; } = "[]";

    // ---- And who approved it ---------------------------------------------------------------------------------------------------

    public DateTimeOffset? ApprovedAt { get; private set; }

    public long? ApprovedBy { get; private set; }

    public string? ApprovedByName { get; private set; }

    public static CostSheetRevision FirstOf(CostSheet sheet, string? currency)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return new CostSheetRevision { CostSheetId = sheet.Id, Number = sheet.LatestRevision, Currency = Currencies.Clean(currency) };
    }

    /// <summary>The next version: everything people had set in the one before it. What it comes to is worked out again, and it is submitted and approved again.</summary>
    public static CostSheetRevision NextOf(CostSheet sheet, CostSheetRevision before)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(before);
        return new CostSheetRevision
        {
            CostSheetId = sheet.Id,
            Number = sheet.LatestRevision,
            Currency = before.Currency,
            ProfitPercent = before.ProfitPercent,
            ItemProfitsJson = before.ItemProfitsJson,
            RatesJson = before.RatesJson,
            Remarks = before.Remarks,
        };
    }

    public IReadOnlyList<CostItemProfit> ItemProfits() => JsonSerializer.Deserialize<List<CostItemProfit>>(ItemProfitsJson, Json) ?? [];

    public IReadOnlyList<ComparisonRate> Rates() => JsonSerializer.Deserialize<List<ComparisonRate>>(RatesJson, Json) ?? [];

    public IReadOnlyList<CostNote> Notes() => JsonSerializer.Deserialize<List<CostNote>>(NotesJson, Json) ?? [];

    /// <summary>Puts in the profit percentage, the rates, in the currency they are for, and the remarks.</summary>
    /// <returns>Which of them changed, in words for the log.</returns>
    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public IReadOnlyList<string> Change(string? currency, decimal? profitPercent, IReadOnlyList<ComparisonRate> rates, string? remarks)
    {
        ArgumentNullException.ThrowIfNull(rates);
        Judge(profitPercent);
        if (rates.Any(rate => rate.Rate is <= 0 or > PriceComparing.MaxRate))
        {
            throw new DomainException("cost_sheet.invalid_rate", "An exchange rate is greater than zero.");
        }

        var changed = new List<string>();
        if (ProfitPercent != profitPercent)
        {
            ProfitPercent = profitPercent;
            changed.Add("the profit percentage");
        }

        var newCurrency = Currencies.Clean(currency);
        var newRates = rates.OrderBy(rate => rate.Currency, StringComparer.Ordinal).ToList();
        if (Currency != newCurrency || !Rates().SequenceEqual(newRates))
        {
            // The currency is the comparison's, so nobody chose it here: it is worth a line only with the rates that go with it.
            if (!Rates().SequenceEqual(newRates))
            {
                changed.Add("the exchange rates");
            }

            Currency = newCurrency;
            RatesJson = JsonSerializer.Serialize(newRates, Json);
        }

        var newRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.ReplaceLineEndings("\n").Trim();
        if (Remarks != newRemarks)
        {
            Remarks = newRemarks;
            changed.Add("the remarks");
        }

        return changed;
    }

    /// <summary>Puts in the profit percentages of single items: the whole list.</summary>
    /// <returns>The keys of the items whose percentage is another one now.</returns>
    /// <exception cref="DomainException">A percentage is not acceptable. The validators judge them first.</exception>
    public IReadOnlyList<string> ChangeItemProfits(IReadOnlyList<CostItemProfit> profits)
    {
        ArgumentNullException.ThrowIfNull(profits);
        foreach (var profit in profits)
        {
            Judge(profit.Percent);
        }

        var before = ItemProfits().ToDictionary(profit => profit.Key, profit => profit.Percent, StringComparer.Ordinal);
        var after = profits.ToDictionary(profit => profit.Key, profit => profit.Percent, StringComparer.Ordinal);
        var changed = before.Keys.Union(after.Keys, StringComparer.Ordinal)
            .Where(key => before.ContainsKey(key) != after.ContainsKey(key) || before[key] != after[key])
            .ToList();
        if (changed.Count > 0)
        {
            ItemProfitsJson = JsonSerializer.Serialize(profits.OrderBy(profit => profit.Key, StringComparer.Ordinal), Json);
        }

        return changed;
    }

    /// <summary>Keeps the sheet as it stands. The items and the charges are rows of their own.</summary>
    public void Submit(CostingResult result, StatusChange by)
    {
        ArgumentNullException.ThrowIfNull(result);
        ItemCount = result.Items.Count;
        OfferedCount = result.OfferedCount;
        CostTotal = result.Cost;
        ChargesTotal = result.ChargesTotal;
        ProfitTotal = result.Profit;
        Total = result.Total;
        NotesJson = JsonSerializer.Serialize(result.Notes, Json);
        SubmittedAt = by.At;
        SubmittedBy = by.By;
        SubmittedByName = Cut(by.ByName);
    }

    public void Approve(StatusChange by)
    {
        ApprovedAt = by.At;
        ApprovedBy = by.By;
        ApprovedByName = Cut(by.ByName);
    }

    /// <summary>It is worked on again, because it was sent back or taken back: what was kept is no longer what it says.</summary>
    public void Reopen()
    {
        ItemCount = null;
        OfferedCount = null;
        CostTotal = null;
        ChargesTotal = null;
        ProfitTotal = null;
        Total = null;
        NotesJson = "[]";
        SubmittedAt = null;
        SubmittedBy = null;
        SubmittedByName = null;
        ApprovedAt = null;
        ApprovedBy = null;
        ApprovedByName = null;
    }

    private static void Judge(decimal? percent)
    {
        if (percent is < 0 or > Costing.MaxPercent)
        {
            throw new DomainException("cost_sheet.invalid_percentage", $"A percentage is between 0 and {Costing.MaxPercent}.");
        }
    }

    private static string Cut(string? name)
    {
        var clean = OrgText.CleanRequired(name);
        return clean.Length <= MaxName ? clean : clean[..MaxName];
    }
}
