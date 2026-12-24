using System.Text.Json;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>What a person says about one item of a comparison: how many of it, per what unit, which supplier, and why if it is not the cheapest.</summary>
public sealed record ComparisonDecision(decimal Quantity, long? UnitId, string? UnitCode, ComparisonChoice Choice, long? ChosenSupplierId, string? Reason);

/// <summary>
/// One item of one version of a price comparison. What it is, is a copy: of the RFQ's line, or of what a supplier was asked for in a revision when the RFQ does not have it. How many and per what unit start
/// from there and can be changed. What the suppliers offer for it is not kept while the comparison is a draft. Changes are logged as changes of the comparison.
/// </summary>
[NotAudited]
public sealed class PriceComparisonLine : CompanyEntity
{
    public const int MaxReason = 500;

    private PriceComparisonLine()
    {
    }

    public long RevisionId { get; private set; }

    /// <summary>Its number in the comparison, from 1. It stays the same over all versions.</summary>
    public int Number { get; private set; }

    /// <summary>What it is found by in the suppliers' quotations (<see cref="ComparisonKeys"/>). Unique in a version.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>The RFQ's line it is; null for an item that only a revision asks for.</summary>
    public long? RfqLineId { get; private set; }

    public long? ItemId { get; private set; }

    /// <summary>The item's ID as the suppliers were given it.</summary>
    public string? ItemCode { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public string? Specification { get; private set; }

    public string? ManufacturerName { get; private set; }

    public string? PartNumber { get; private set; }

    public DateOnly? RequiredDate { get; private set; }

    public decimal Quantity { get; private set; }

    public long? UnitId { get; private set; }

    public string? UnitCode { get; private set; }

    /// <summary>What a person said about it; <see cref="ComparisonChoice.Lowest"/> while nobody has said anything.</summary>
    public ComparisonChoice Choice { get; private set; }

    /// <summary>The supplier a person chose; null unless <see cref="Choice"/> says that one was.</summary>
    public long? ChosenSupplierId { get; private set; }

    /// <summary>Why the supplier with the lowest price is not the one that is selected.</summary>
    public string? Reason { get; private set; }

    /// <summary>What became of it when the comparison was completed; null while it is a draft. Which supplier was selected is said by its offers.</summary>
    public ComparisonOutcome? Outcome { get; private set; }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public static PriceComparisonLine Create(PriceComparisonRevision revision, int number, string key, QuotationLineAsked asked)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(asked);
        var description = OrgText.CleanRequired(asked.Description);
        if (number < 1 || key.Length is 0 or > ComparisonKeys.MaxLength || description.Length is 0 or > RfqLine.MaxDescription)
        {
            throw new DomainException("price_comparison_line.invalid", "An item of a comparison needs a number, a key and a description.");
        }

        var line = new PriceComparisonLine
        {
            RevisionId = revision.Id,
            Number = number,
            Key = key,
            RfqLineId = asked.RfqLineId,
            ItemId = asked.ItemId,
            ItemCode = OrgText.Clean(asked.ItemCode),
            Description = description,
            Specification = OrgText.Clean(asked.Specification),
            ManufacturerName = OrgText.Clean(asked.ManufacturerName),
            PartNumber = OrgText.Clean(asked.PartNumber),
            RequiredDate = asked.RequiredDate,
        };
        line.Decide(new ComparisonDecision(asked.Quantity, asked.UnitId, asked.UnitCode, ComparisonChoice.Lowest, null, null));
        return line;
    }

    /// <summary>What a person says about it now.</summary>
    public ComparisonDecision Decided() => new(Quantity, UnitId, UnitCode, Choice, ChosenSupplierId, Reason);

    /// <summary>Puts in what a person says about it.</summary>
    /// <returns>Whether that changed anything.</returns>
    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public bool Decide(ComparisonDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (decision.Quantity <= 0 || decision.Quantity > RfqLine.MaxQuantity)
        {
            throw new DomainException("price_comparison_line.invalid_quantity", "An item needs a quantity greater than zero.");
        }

        if (decision.Choice == ComparisonChoice.Supplier != decision.ChosenSupplierId is not null)
        {
            throw new DomainException("price_comparison_line.invalid_choice", "A supplier is named exactly when one is chosen.");
        }

        var tidy = decision with { UnitCode = OrgText.Clean(decision.UnitCode), Reason = string.IsNullOrWhiteSpace(decision.Reason) ? null : decision.Reason.ReplaceLineEndings("\n").Trim() };
        if (tidy == Decided())
        {
            return false;
        }

        Quantity = tidy.Quantity;
        UnitId = tidy.UnitId;
        UnitCode = tidy.UnitCode;
        Choice = tidy.Choice;
        ChosenSupplierId = tidy.ChosenSupplierId;
        Reason = tidy.Reason;
        return true;
    }

    /// <summary>What it is, as it was asked for, with how many and per what unit a person has said since.</summary>
    public QuotationLineAsked Asked() => new(Number, RfqLineId, ItemId, ItemCode, Description, Specification, ManufacturerName, PartNumber, Quantity, UnitId, UnitCode, RequiredDate);

    /// <summary>The same item in the next version, with everything that was decided about it.</summary>
    public PriceComparisonLine CopyTo(PriceComparisonRevision next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return new PriceComparisonLine
        {
            RevisionId = next.Id,
            Number = Number,
            Key = Key,
            RfqLineId = RfqLineId,
            ItemId = ItemId,
            ItemCode = ItemCode,
            Description = Description,
            Specification = Specification,
            ManufacturerName = ManufacturerName,
            PartNumber = PartNumber,
            RequiredDate = RequiredDate,
            Quantity = Quantity,
            UnitId = UnitId,
            UnitCode = UnitCode,
            Choice = Choice,
            ChosenSupplierId = ChosenSupplierId,
            Reason = Reason,
            Outcome = Outcome,
        };
    }

    /// <summary>The comparison is completed, and this is what becomes of the item.</summary>
    public void Settle(ComparisonOutcome outcome) => Outcome = outcome;

    /// <summary>The comparison is worked on again.</summary>
    public void Unsettle() => Outcome = null;
}

/// <summary>
/// What one supplier offered for one item when the comparison was completed: a copy of its price with everything beside it, and what it came to in the comparison's currency. The offers of all suppliers are
/// kept, not only the selected ones, so that whoever looks later sees what was chosen from.
/// </summary>
[NotAudited]
public sealed class PriceComparisonOffer : CompanyEntity
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private PriceComparisonOffer()
    {
    }

    public long LineId { get; private set; }

    public long SupplierId { get; private set; }

    public long QuotationId { get; private set; }

    /// <summary>The version of the quotation the price is of, and the number of the item in it.</summary>
    public int QuotationRevision { get; private set; }

    public int QuotationLineNumber { get; private set; }

    /// <summary>The price as the supplier gave it; null when it was asked for the item and gave none.</summary>
    public decimal? UnitPrice { get; private set; }

    public string? Currency { get; private set; }

    /// <summary>What one unit of that currency was worth in the comparison's.</summary>
    public decimal? Rate { get; private set; }

    /// <summary>The unit price in the comparison's currency.</summary>
    public decimal? Price { get; private set; }

    /// <summary>What the whole quantity costs at that price.</summary>
    public decimal? Amount { get; private set; }

    public int? DeliveryDays { get; private set; }

    public DateOnly? ValidUntil { get; private set; }

    public string? CountryOfOrigin { get; private set; }

    public string? OfferedManufacturer { get; private set; }

    public string? OfferedPartNumber { get; private set; }

    /// <summary>What the supplier says about the item.</summary>
    public string? Remarks { get; private set; }

    public bool IsLowest { get; private set; }

    /// <summary>The supplier is the one that is selected for the item. At most one of an item's offers is.</summary>
    public bool IsSelected { get; private set; }

    /// <summary>What was pointed out about it, as a JSON list of <see cref="ComparisonNote"/>.</summary>
    public string NotesJson { get; private set; } = "[]";

    public static PriceComparisonOffer Create(PriceComparisonLine line, ComparedOffer offer, bool isSelected)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(offer);
        return new PriceComparisonOffer
        {
            LineId = line.Id,
            SupplierId = offer.SupplierId,
            QuotationId = offer.QuotationId,
            QuotationRevision = offer.Version,
            QuotationLineNumber = offer.LineNumber,
            UnitPrice = offer.UnitPrice,
            Currency = offer.Currency,
            Rate = offer.Rate,
            Price = offer.Price,
            Amount = offer.Amount,
            DeliveryDays = offer.DeliveryDays,
            ValidUntil = offer.ValidUntil,
            CountryOfOrigin = offer.CountryOfOrigin,
            OfferedManufacturer = offer.OfferedManufacturer,
            OfferedPartNumber = offer.OfferedPartNumber,
            Remarks = offer.Remarks,
            IsLowest = offer.IsLowest,
            IsSelected = isSelected,
            NotesJson = JsonSerializer.Serialize(offer.Notes, Json),
        };
    }

    /// <summary>The same offer for the item of the next version.</summary>
    public PriceComparisonOffer CopyTo(PriceComparisonLine next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return new PriceComparisonOffer
        {
            LineId = next.Id,
            SupplierId = SupplierId,
            QuotationId = QuotationId,
            QuotationRevision = QuotationRevision,
            QuotationLineNumber = QuotationLineNumber,
            UnitPrice = UnitPrice,
            Currency = Currency,
            Rate = Rate,
            Price = Price,
            Amount = Amount,
            DeliveryDays = DeliveryDays,
            ValidUntil = ValidUntil,
            CountryOfOrigin = CountryOfOrigin,
            OfferedManufacturer = OfferedManufacturer,
            OfferedPartNumber = OfferedPartNumber,
            Remarks = Remarks,
            IsLowest = IsLowest,
            IsSelected = IsSelected,
            NotesJson = NotesJson,
        };
    }

    public ComparedOffer Compared() => new(
        SupplierId,
        QuotationId,
        QuotationRevision,
        QuotationLineNumber,
        UnitPrice,
        Currency,
        Rate,
        Price,
        Amount,
        DeliveryDays,
        ValidUntil,
        CountryOfOrigin,
        OfferedManufacturer,
        OfferedPartNumber,
        Remarks,
        IsLowest,
        JsonSerializer.Deserialize<List<ComparisonNote>>(NotesJson, Json) ?? []);
}
