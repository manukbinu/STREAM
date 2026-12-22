using System.Globalization;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>One item as the supplier was asked about it in one version.</summary>
/// <param name="Number">Its number on the supplier's own sheet, which stays the same over all versions.</param>
/// <param name="RfqLineId">The RFQ's line it is; null for an item that only a revision asks for.</param>
public sealed record QuotationLineAsked(
    int Number,
    long? RfqLineId,
    long? ItemId,
    string? ItemCode,
    string Description,
    string? Specification,
    string? ManufacturerName,
    string? PartNumber,
    decimal Quantity,
    long? UnitId,
    string? UnitCode,
    DateOnly? RequiredDate);

/// <summary>What the supplier answers about one item. Everything is as the supplier says it; nothing is worked out.</summary>
public sealed record QuotationLineAnswer(
    decimal? UnitPrice = null,
    string? Currency = null,
    int? DeliveryDays = null,
    string? CountryOfOrigin = null,
    string? OfferedManufacturer = null,
    string? OfferedPartNumber = null,
    string? Remarks = null)
{
    public static QuotationLineAnswer None { get; } = new();

    /// <summary>The same answer as it is kept: text without the spaces around it, nothing where there is nothing.</summary>
    public QuotationLineAnswer Tidy() => new(
        UnitPrice,
        Currencies.Clean(Currency),
        DeliveryDays,
        OrgText.Clean(CountryOfOrigin),
        OrgText.Clean(OfferedManufacturer),
        OrgText.Clean(OfferedPartNumber),
        string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.ReplaceLineEndings("\n").Trim());

    /// <summary>Whether the supplier says anything about the item. A currency alone is not an answer: the form puts it there.</summary>
    public bool SaysSomething =>
        UnitPrice is not null
        || DeliveryDays is not null
        || !string.IsNullOrWhiteSpace(CountryOfOrigin)
        || !string.IsNullOrWhiteSpace(OfferedManufacturer)
        || !string.IsNullOrWhiteSpace(OfferedPartNumber)
        || !string.IsNullOrWhiteSpace(Remarks);
}

/// <summary>
/// One item of one version of a supplier's quotation: what was asked, kept as it was when it was asked (the item's ID, the unit and the words are copies, so that a later change of the item changes nothing
/// here), and what the supplier answers. Changes are logged as changes of the quotation, without the prices.
/// </summary>
[NotAudited]
public sealed class SupplierQuotationLine : CompanyEntity
{
    public const int MaxDescription = RfqLine.MaxDescription;
    public const int MaxSpecification = RfqLine.MaxSpecification;
    public const int MaxManufacturerName = RfqLine.MaxManufacturerName;
    public const int MaxPartNumber = RfqLine.MaxPartNumber;
    public const int MaxCountryOfOrigin = 100;
    public const int MaxRemarks = 2000;
    public const int MaxDeliveryDays = 3650;

    /// <summary>The most items one version can have.</summary>
    public const int MaxLines = 2000;

    /// <summary>The most a price can be. It is far more than anything costs, in any currency, and small enough that a total can always be worked out.</summary>
    public const decimal MaxUnitPrice = 999_999_999_999.9999m;

    private SupplierQuotationLine()
    {
    }

    public long RevisionId { get; private set; }

    /// <summary>Its number on the supplier's own sheet, from 1. It stays the same over all versions; one that is left out is not given to another item.</summary>
    public int Number { get; private set; }

    public long? RfqLineId { get; private set; }

    // ---- As asked --------------------------------------------------------------------------------------------------------------

    public long? ItemId { get; private set; }

    /// <summary>The item's ID as the supplier was given it.</summary>
    public string? ItemCode { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public string? Specification { get; private set; }

    public string? ManufacturerName { get; private set; }

    public string? PartNumber { get; private set; }

    public decimal Quantity { get; private set; }

    public long? UnitId { get; private set; }

    public string? UnitCode { get; private set; }

    public DateOnly? RequiredDate { get; private set; }

    // ---- As answered -----------------------------------------------------------------------------------------------------------

    public decimal? UnitPrice { get; private set; }

    public string? Currency { get; private set; }

    /// <summary>How many days the supplier needs to deliver.</summary>
    public int? DeliveryDays { get; private set; }

    public string? CountryOfOrigin { get; private set; }

    public string? OfferedManufacturer { get; private set; }

    public string? OfferedPartNumber { get; private set; }

    /// <summary>In what the offer differs from what was asked, and anything else the supplier says about the item.</summary>
    public string? Remarks { get; private set; }

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static SupplierQuotationLine Create(SupplierQuotationRevision revision, QuotationLineAsked asked)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(asked);
        var description = OrgText.CleanRequired(asked.Description);
        if (asked.Number < 1 || description.Length is 0 or > MaxDescription)
        {
            throw new DomainException("supplier_quotation_line.invalid_description", $"An item needs a description of at most {MaxDescription} characters.");
        }

        if (asked.Quantity <= 0 || asked.Quantity > RfqLine.MaxQuantity)
        {
            throw new DomainException("supplier_quotation_line.invalid_quantity", "An item needs a quantity greater than zero.");
        }

        return new SupplierQuotationLine
        {
            RevisionId = revision.Id,
            Number = asked.Number,
            RfqLineId = asked.RfqLineId,
            ItemId = asked.ItemId,
            ItemCode = OrgText.Clean(asked.ItemCode),
            Description = description,
            Specification = OrgText.Clean(asked.Specification),
            ManufacturerName = OrgText.Clean(asked.ManufacturerName),
            PartNumber = OrgText.Clean(asked.PartNumber),
            Quantity = asked.Quantity,
            UnitId = asked.UnitId,
            UnitCode = OrgText.Clean(asked.UnitCode),
            RequiredDate = asked.RequiredDate,
        };
    }

    public QuotationLineAsked Asked() =>
        new(Number, RfqLineId, ItemId, ItemCode, Description, Specification, ManufacturerName, PartNumber, Quantity, UnitId, UnitCode, RequiredDate);

    public QuotationLineAnswer Answered() =>
        new(UnitPrice, Currency, DeliveryDays, CountryOfOrigin, OfferedManufacturer, OfferedPartNumber, Remarks);

    /// <summary>Puts in what the supplier answers.</summary>
    /// <returns>Whether that changed anything.</returns>
    /// <exception cref="DomainException">A part is not acceptable. The validators, or the reader of the sheet, judge them first.</exception>
    public bool Answer(QuotationLineAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var tidy = answer.Tidy();
        if (tidy.UnitPrice is < 0 or > MaxUnitPrice)
        {
            throw new DomainException("supplier_quotation_line.invalid_price", "A price is zero or more.");
        }

        if (tidy.DeliveryDays is < 0 or > MaxDeliveryDays)
        {
            throw new DomainException("supplier_quotation_line.invalid_delivery", $"The delivery time is from 0 to {MaxDeliveryDays.ToString(CultureInfo.InvariantCulture)} days.");
        }

        if (tidy == Answered())
        {
            return false;
        }

        UnitPrice = tidy.UnitPrice;
        Currency = tidy.Currency;
        DeliveryDays = tidy.DeliveryDays;
        CountryOfOrigin = tidy.CountryOfOrigin;
        OfferedManufacturer = tidy.OfferedManufacturer;
        OfferedPartNumber = tidy.OfferedPartNumber;
        Remarks = tidy.Remarks;
        return true;
    }
}
