using System.Text.Json;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>What one unit of a currency is worth in the currency of the comparison.</summary>
/// <param name="ByHand">A person typed it. Otherwise it is the rate of the day the source gave (<paramref name="AsOf"/>).</param>
public sealed record ComparisonRate(string Currency, decimal Rate, bool ByHand, DateTimeOffset? AsOf);

/// <summary>
/// One version of a price comparison: the original (0), or a revision (1, 2 and so on) that was made because the customer asked for a change. It keeps the currency and the exchange rates; and once it is
/// completed, the suppliers as they stood beside each other, what was pointed out about them, and what the selected prices come to. Changes are logged as changes of the comparison.
/// </summary>
[NotAudited]
public sealed class PriceComparisonRevision : CompanyEntity
{
    /// <summary>The number of the first version.</summary>
    public const int Original = SupplierQuotationRevision.Original;

    public const int MaxRevisions = SupplierQuotationRevision.MaxRevisions;
    public const int MaxRemarks = 2000;
    public const int MaxName = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private PriceComparisonRevision()
    {
    }

    public long ComparisonId { get; private set; }

    /// <summary>0 for the original, then 1, 2 and so on.</summary>
    public int Number { get; private set; }

    /// <summary>The currency the prices are compared in, three letters; null while a person has not chosen it.</summary>
    public string? Currency { get; private set; }

    /// <summary>What one unit of each other currency is worth in it, as a JSON list of <see cref="ComparisonRate"/>.</summary>
    public string RatesJson { get; private set; } = "[]";

    /// <summary>The company's own words about the comparison as a whole.</summary>
    public string? Remarks { get; private set; }

    // ---- As it stood when it was completed -------------------------------------------------------------------------------------

    public DateTimeOffset? CompletedAt { get; private set; }

    public long? CompletedBy { get; private set; }

    public string? CompletedByName { get; private set; }

    /// <summary>The suppliers beside each other, as a JSON list of <see cref="ComparedSupplier"/>.</summary>
    public string SuppliersJson { get; private set; } = "[]";

    /// <summary>What was pointed out and read before it was completed, as a JSON list of <see cref="ComparisonNote"/>.</summary>
    public string NotesJson { get; private set; } = "[]";

    /// <summary>How many items there are, without the ones that are left out.</summary>
    public int? ItemCount { get; private set; }

    /// <summary>For how many of them a supplier is selected.</summary>
    public int? OfferedCount { get; private set; }

    /// <summary>What the selected prices come to, in <see cref="Currency"/>.</summary>
    public decimal? SelectedTotal { get; private set; }

    public static PriceComparisonRevision FirstOf(PriceComparison comparison, string? currency)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        return new PriceComparisonRevision { ComparisonId = comparison.Id, Number = Original, Currency = Currencies.Clean(currency) };
    }

    /// <summary>The next version: a copy of the one before it, with everything that was kept when that was completed.</summary>
    public static PriceComparisonRevision NextOf(PriceComparison comparison, PriceComparisonRevision before)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(before);
        return new PriceComparisonRevision
        {
            ComparisonId = comparison.Id,
            Number = comparison.LatestRevision,
            Currency = before.Currency,
            RatesJson = before.RatesJson,
            Remarks = before.Remarks,
            CompletedAt = before.CompletedAt,
            CompletedBy = before.CompletedBy,
            CompletedByName = before.CompletedByName,
            SuppliersJson = before.SuppliersJson,
            NotesJson = before.NotesJson,
            ItemCount = before.ItemCount,
            OfferedCount = before.OfferedCount,
            SelectedTotal = before.SelectedTotal,
        };
    }

    public IReadOnlyList<ComparisonRate> Rates() => JsonSerializer.Deserialize<List<ComparisonRate>>(RatesJson, Json) ?? [];

    public IReadOnlyList<ComparedSupplier> Suppliers() => JsonSerializer.Deserialize<List<ComparedSupplier>>(SuppliersJson, Json) ?? [];

    public IReadOnlyList<ComparisonNote> Notes() => JsonSerializer.Deserialize<List<ComparisonNote>>(NotesJson, Json) ?? [];

    /// <summary>Puts in the currency, the rates and the remarks.</summary>
    /// <returns>Which of them changed, in words for the log.</returns>
    /// <exception cref="DomainException">A rate is not acceptable. The validators judge them first.</exception>
    public IReadOnlyList<string> Change(string? currency, IReadOnlyList<ComparisonRate> rates, string? remarks)
    {
        ArgumentNullException.ThrowIfNull(rates);
        if (rates.Any(rate => rate.Rate is <= 0 or > PriceComparing.MaxRate))
        {
            throw new DomainException("price_comparison.invalid_rate", "An exchange rate is greater than zero.");
        }

        var changed = new List<string>();
        var newCurrency = Currencies.Clean(currency);
        if (Currency != newCurrency)
        {
            Currency = newCurrency;
            changed.Add("the currency");
        }

        var newRates = rates.OrderBy(rate => rate.Currency, StringComparer.Ordinal).ToList();
        if (!Rates().SequenceEqual(newRates))
        {
            RatesJson = JsonSerializer.Serialize(newRates, Json);
            changed.Add("the exchange rates");
        }

        var newRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.ReplaceLineEndings("\n").Trim();
        if (Remarks != newRemarks)
        {
            Remarks = newRemarks;
            changed.Add("the remarks");
        }

        return changed;
    }

    /// <summary>Keeps the comparison as it stands. The items and the offers are rows of their own.</summary>
    public void Complete(ComparisonResult result, StatusChange by)
    {
        ArgumentNullException.ThrowIfNull(result);
        SuppliersJson = JsonSerializer.Serialize(result.Suppliers, Json);
        NotesJson = JsonSerializer.Serialize(result.ToConfirm, Json);
        ItemCount = result.ItemCount;
        OfferedCount = result.OfferedCount;
        SelectedTotal = result.SelectedTotal;
        var name = OrgText.CleanRequired(by.ByName);
        CompletedAt = by.At;
        CompletedBy = by.By;
        CompletedByName = name.Length <= MaxName ? name : name[..MaxName];
    }

    /// <summary>It is worked on again: what was kept on completing is no longer what it says.</summary>
    public void Reopen()
    {
        SuppliersJson = "[]";
        NotesJson = "[]";
        ItemCount = null;
        OfferedCount = null;
        SelectedTotal = null;
        CompletedAt = null;
        CompletedBy = null;
        CompletedByName = null;
    }
}
