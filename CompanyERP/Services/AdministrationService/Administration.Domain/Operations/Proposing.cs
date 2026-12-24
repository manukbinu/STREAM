using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CompanyERP.Administration.Domain.Organization;

namespace CompanyERP.Administration.Domain.Operations;

// ---- What a proposal is made from --------------------------------------------------------------------------------------------------

/// <summary>
/// One item as the steps before leave it: what the customer asked for, in the customer's own references, what is offered for it, and the approved price. Who sells it to the company, and for how much, is not
/// said: a proposal does not know it.
/// </summary>
/// <param name="Key">What the item is told by in the price comparison (<see cref="ComparisonKeys"/>).</param>
/// <param name="Number">The number it has there, the same in every version.</param>
/// <param name="CustomerLineReference">What the customer calls the line in its RFQ.</param>
/// <param name="Manufacturer">The make that is offered; what was asked for, when nothing else is offered.</param>
/// <param name="IsOffered">Whether there is a price for it. One without is shown to the customer as Not quoted.</param>
/// <param name="UnitPrice">The approved unit price; null while the cost sheet is not approved, and for an item without one.</param>
/// <param name="HoldsUntil">Until when what it costs the company is certain; null when nobody said.</param>
public sealed record ProposalBasisItem(
    string Key,
    int Number,
    string? CustomerLineReference,
    string? MaterialNumber,
    string Description,
    string? Specification,
    string? Manufacturer,
    string? PartNumber,
    decimal Quantity,
    string? UnitCode,
    int? DeliveryDays,
    bool IsOffered,
    decimal? UnitPrice,
    decimal? Amount,
    DateOnly? HoldsUntil);

/// <summary>What a proposal goes on from.</summary>
/// <param name="IsApproved">The cost sheet is approved, so there are prices. While it is being changed there are none.</param>
public sealed record ProposalBasis(bool IsApproved, string? Currency, IReadOnlyList<ProposalBasisItem> Items);

/// <summary>What of an item a person can put in words of their own. The price and the quantity are decided in the steps before.</summary>
public enum ProposalItemField
{
    Description = 0,
    Specification = 1,
    Manufacturer = 2,
    PartNumber = 3,
    DeliveryDays = 4,
}

/// <summary>One thing a person has put in for one item.</summary>
/// <param name="Value">What the customer is to read; null to say nothing.</param>
/// <param name="Instead">
/// What stood there when the person changed it. It holds only as long as that is still so: when another offer is taken for the item afterwards, a make that was typed for the first must not be promised with the
/// second.
/// </param>
public sealed record ProposalItemWords(string Key, ProposalItemField Field, string? Value, string? Instead);

/// <summary>What people decide in a proposal that the figures depend on.</summary>
/// <param name="ValidityDays">How many days it is valid, from the day it is sent; null to say nothing about it.</param>
/// <param name="VatPercent">The VAT that comes on top; null for no VAT line.</param>
public sealed record ProposalOffering(int? ValidityDays, decimal? VatPercent, IReadOnlyList<ProposalItemWords> Words);

// ---- What comes of it --------------------------------------------------------------------------------------------------------------

/// <summary>Something a person is told in a proposal: a stable code, and words they can act on.</summary>
public sealed record ProposalNote(string Code, string Message);

/// <summary>How such words are kept beside a mail.</summary>
internal static class ProposalNotes
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Write(IReadOnlyList<ProposalNote> notes) => JsonSerializer.Serialize(notes, Json);

    public static IReadOnlyList<ProposalNote> Read(string json) => JsonSerializer.Deserialize<List<ProposalNote>>(json, Json) ?? [];
}

/// <summary>One item as the customer reads it.</summary>
public sealed record ProposedItem(
    string Key,
    int Number,
    string? CustomerLineReference,
    string? MaterialNumber,
    string Description,
    string? Specification,
    string? Manufacturer,
    string? PartNumber,
    decimal Quantity,
    string? UnitCode,
    int? DeliveryDays,
    bool IsOffered,
    decimal? UnitPrice,
    decimal? Amount);

/// <summary>A proposal worked out: what the customer reads if it is sent on that day.</summary>
/// <param name="Total">What all items come to, without VAT; null while there are no approved prices.</param>
/// <param name="VatAmount">The VAT on that; null when there is no VAT line, or no price.</param>
/// <param name="TotalWithVat">What the customer pays; without a VAT line the same as <paramref name="Total"/>.</param>
/// <param name="Words">The words of their own that people put in and that still hold.</param>
/// <param name="Problems">What has to be put right before it can go to the customer.</param>
/// <param name="Warnings">What somebody has to have read, and said yes to, before it goes.</param>
/// <param name="Notes">What is good to know.</param>
/// <param name="Stamp">Another one as soon as the approved cost sheet says anything else that the customer would read: who sends it has seen these prices.</param>
public sealed record ProposalResult(
    IReadOnlyList<ProposedItem> Items,
    int OfferedCount,
    string? Currency,
    decimal? Total,
    decimal? VatPercent,
    decimal? VatAmount,
    decimal? TotalWithVat,
    DateOnly Day,
    int? ValidityDays,
    DateOnly? ValidUntil,
    IReadOnlyList<ProposalItemWords> Words,
    IReadOnlyList<ProposalNote> Problems,
    IReadOnlyList<ProposalNote> Warnings,
    IReadOnlyList<ProposalNote> Notes,
    string Stamp);

/// <summary>
/// Works out what the customer reads from the approved cost sheet and from what people have put in (docs/adr/0071): the wording of every item, the total, the VAT and the last day it is valid. It works on what
/// it is given and reads nothing, so the window, the preview and the document that is sent say the same.
/// </summary>
public static class Proposing
{
    public const decimal MaxVatPercent = 100m;

    /// <summary>How many decimals the VAT percentage can have.</summary>
    public const int VatDecimals = 3;

    // What has to be put right, and what has to be read, as the codes a window can tell apart.
    public const string CostSheetOpen = "cost_sheet_open";
    public const string NothingOffered = "nothing_offered";
    public const string NoValidity = "no_validity";
    public const string HoldsShorter = "holds_shorter";
    public const string ZeroPrice = "zero_price";
    public const string WordsNotUsed = "words_not_used";
    public const string NotQuoted = "not_quoted";
    public const string NoDeliveryTime = "no_delivery_time";

    /// <param name="day">The day it is worked out for, which is the day it is sent if it is sent now.</param>
    public static ProposalResult Work(ProposalBasis basis, ProposalOffering offering, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(offering);

        var source = basis.Items.OrderBy(item => item.Number).ToList();
        var words = offering.Words.ToLookup(word => word.Key, StringComparer.Ordinal);
        var used = new List<ProposalItemWords>();
        var unused = new List<(int Number, ProposalItemField Field)>();
        var items = source.ConvertAll(item => Item(item, [.. words[item.Key]], used, unused));

        decimal? total = basis.IsApproved && items.Exists(item => item.IsOffered) ? items.Sum(item => item.Amount ?? 0) : null;
        decimal? vat = total is { } sum && offering.VatPercent is { } percent ? decimal.Round(sum * percent / 100m, Currencies.DecimalsOf(basis.Currency), MidpointRounding.AwayFromZero) : null;
        DateOnly? validUntil = offering.ValidityDays is { } days ? day.AddDays(days) : null;
        return new ProposalResult(
            items,
            items.Count(item => item.IsOffered),
            basis.Currency,
            total,
            offering.VatPercent,
            vat,
            total + (vat ?? 0),
            day,
            offering.ValidityDays,
            validUntil,
            used,
            Problems(basis, items),
            Warnings(source, items, validUntil, unused),
            Notes(items),
            Stamp(basis));
    }

    /// <summary>
    /// The make and the part number that are offered for an item: what the selected supplier says, else what was asked for. A supplier that names another make and no part number leaves the part number open: the
    /// one that was asked for is of the other make.
    /// </summary>
    public static (string? Manufacturer, string? PartNumber) Offered(string? askedMake, string? askedPart, string? offeredMake, string? offeredPart)
    {
        var (asked, part) = (OrgText.Clean(askedMake), OrgText.Clean(askedPart));
        var (make, own) = (OrgText.Clean(offeredMake), OrgText.Clean(offeredPart));
        var isOther = make is not null && asked is not null && !string.Equals(make, asked, StringComparison.OrdinalIgnoreCase);
        return (make ?? asked, own ?? (isOther ? null : part));
    }

    /// <summary>What stands in a field of an item before anybody puts in words of their own. A number of days is written in digits.</summary>
    public static string? Of(ProposalBasisItem item, ProposalItemField field)
    {
        ArgumentNullException.ThrowIfNull(item);
        return field switch
        {
            ProposalItemField.Description => item.Description,
            ProposalItemField.Specification => item.Specification,
            ProposalItemField.Manufacturer => item.Manufacturer,
            ProposalItemField.PartNumber => item.PartNumber,
            _ => item.DeliveryDays?.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>What a field is called in a sentence.</summary>
    public static string NameOf(ProposalItemField field) => field switch
    {
        ProposalItemField.Description => "the description",
        ProposalItemField.Specification => "the specification",
        ProposalItemField.Manufacturer => "the make",
        ProposalItemField.PartNumber => "the part number",
        _ => "the delivery time",
    };

    private static ProposedItem Item(ProposalBasisItem item, List<ProposalItemWords> words, List<ProposalItemWords> used, List<(int Number, ProposalItemField Field)> unused)
    {
        string? Say(ProposalItemField field)
        {
            var stands = Of(item, field);
            if (words.Find(word => word.Field == field) is not { } own)
            {
                return stands;
            }

            if (!string.Equals(own.Instead, stands, StringComparison.Ordinal))
            {
                unused.Add((item.Number, field));
                return stands;
            }

            used.Add(own);
            return own.Value;
        }

        return new ProposedItem(
            item.Key,
            item.Number,
            item.CustomerLineReference,
            item.MaterialNumber,
            Say(ProposalItemField.Description) ?? item.Description,
            Say(ProposalItemField.Specification),
            Say(ProposalItemField.Manufacturer),
            Say(ProposalItemField.PartNumber),
            item.Quantity,
            item.UnitCode,
            int.TryParse(Say(ProposalItemField.DeliveryDays), NumberStyles.None, CultureInfo.InvariantCulture, out var days) ? days : null,
            item.IsOffered,
            item.IsOffered ? item.UnitPrice : null,
            item.IsOffered ? item.Amount : null);
    }

    // ---- What a person has to do or to know ------------------------------------------------------------------------------------

    private static List<ProposalNote> Problems(ProposalBasis basis, List<ProposedItem> items) =>
        !basis.IsApproved ? [new ProposalNote(CostSheetOpen, "The cost sheet is not approved. Its prices come here as soon as it is.")]
        : !items.Exists(item => item.IsOffered) ? [new ProposalNote(NothingOffered, "No item has a price, so there is nothing to offer.")]
        : [];

    private static List<ProposalNote> Warnings(List<ProposalBasisItem> source, List<ProposedItem> items, DateOnly? validUntil, List<(int Number, ProposalItemField Field)> unused)
    {
        var warnings = new List<ProposalNote>();
        foreach (var left in unused.GroupBy(one => one.Field).OrderBy(group => group.Key))
        {
            warnings.Add(new ProposalNote(
                WordsNotUsed,
                $"{Capital(NameOf(left.Key))} that was typed for {PriceComparing.Items([.. left.Select(one => one.Number)])} was for another offer, so it is not used any more. Look at what stands there now."));
        }

        if (validUntil is not { } last)
        {
            warnings.Add(new ProposalNote(NoValidity, "The proposal does not say how long it is valid."));
        }
        else
        {
            foreach (var sooner in source.Where(item => item.IsOffered && item.HoldsUntil < last).GroupBy(item => item.HoldsUntil!.Value).OrderBy(group => group.Key))
            {
                var numbers = sooner.Select(item => item.Number).ToList();
                warnings.Add(new ProposalNote(
                    HoldsShorter,
                    $"The proposal is valid until {Day(last)}, but the {(numbers.Count == 1 ? "supplier's price" : "suppliers' prices")} for {PriceComparing.Items(numbers)} only until {Day(sooner.Key)}."));
            }
        }

        var free = items.Where(item => item is { IsOffered: true, Amount: 0 }).Select(item => item.Number).ToList();
        if (free.Count > 0)
        {
            warnings.Add(new ProposalNote(ZeroPrice, $"The price of {PriceComparing.Items(free)} is 0."));
        }

        return warnings;
    }

    private static List<ProposalNote> Notes(List<ProposedItem> items)
    {
        var notes = new List<ProposalNote>();
        var without = items.Where(item => !item.IsOffered).Select(item => item.Number).ToList();
        if (without.Count > 0)
        {
            notes.Add(new ProposalNote(NotQuoted, $"There is no price for {PriceComparing.Items(without)}: the customer reads \"Not quoted\" there."));
        }

        var open = items.Where(item => item is { IsOffered: true, DeliveryDays: null }).Select(item => item.Number).ToList();
        if (open.Count > 0)
        {
            notes.Add(new ProposalNote(NoDeliveryTime, $"No delivery time is given for {PriceComparing.Items(open)}."));
        }

        return notes;
    }

    private static string Capital(string words) => char.ToUpperInvariant(words[0]) + words[1..];

    private static string Day(DateOnly day) => day.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>A short text that is another one as soon as the steps before say anything else that the customer would read.</summary>
    private static string Stamp(ProposalBasis basis)
    {
        var text = new StringBuilder();
        void Say(params object?[] parts) =>
            text.AppendJoin('\u001f', parts.Select(part => part is decimal number ? number.ToString("0.############", CultureInfo.InvariantCulture) : Convert.ToString(part, CultureInfo.InvariantCulture))).Append('\n');

        Say(basis.IsApproved, basis.Currency);
        foreach (var item in basis.Items.OrderBy(item => item.Number))
        {
            Say(
                item.Key,
                item.Number,
                item.CustomerLineReference,
                item.MaterialNumber,
                item.Description,
                item.Specification,
                item.Manufacturer,
                item.PartNumber,
                item.Quantity,
                item.UnitCode,
                item.DeliveryDays,
                item.IsOffered,
                item.UnitPrice,
                item.Amount);
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..32];
    }
}
