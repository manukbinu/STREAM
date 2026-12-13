using System.Text.Json;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>One extra fact the customer gave about a line that has no column of its own: a tag number, a plant, an OEM, as the customer labelled it.</summary>
public sealed record RfqLineExtra(string Label, string Value);

/// <summary>What a person types about one line of an RFQ, as typed. The entity tidies it.</summary>
public sealed record RfqLineProfile(
    string Description,
    decimal Quantity,
    string? CustomerLineReference = null,
    long? ItemId = null,
    string? CustomerMaterialNumber = null,
    long? UnitId = null,
    DateOnly? RequiredDate = null,
    string? Specification = null,
    string? ManufacturerName = null,
    string? PartNumber = null,
    IReadOnlyList<RfqLineExtra>? Extras = null);

/// <summary>
/// One thing a customer asks for in an RFQ: what it is called, how many, in what unit, by when, and the specification as the customer wrote it. A line names the company's item
/// once the person has matched it to one (or has had one made for it); until then it stands on its own words. Changes are logged as changes of the RFQ.
/// </summary>
[NotAudited]
public sealed class RfqLine : CompanyEntity
{
    public const int MaxDescription = 300;
    public const int MaxCustomerLineReference = 20;
    public const int MaxMaterialNumber = 50;
    public const int MaxSpecification = 4000;
    public const int MaxManufacturerName = 200;
    public const int MaxPartNumber = 100;
    public const int MaxDetails = 30;
    public const int MaxDetailLabel = 100;
    public const int MaxDetailValue = 1000;

    /// <summary>The most a quantity can be: the column holds 18 digits, three of them after the point.</summary>
    public const decimal MaxQuantity = 999_999_999_999_999.999m;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private RfqLine()
    {
    }

    public long RfqId { get; private set; }

    /// <summary>Where the line stands among the RFQ's lines, from 0. A line's number is its place plus one.</summary>
    public int SortOrder { get; private set; }

    /// <summary>The line's number in the customer's own document (<c>00010</c>), as the customer wrote it.</summary>
    public string? CustomerLineReference { get; private set; }

    /// <summary>The company's item this line is, once it has been matched or made; null until then.</summary>
    public long? ItemId { get; private set; }

    /// <summary>The number the customer calls the thing by (<c>120013161910</c>), which is how the next RFQ finds the item by itself.</summary>
    public string? CustomerMaterialNumber { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    public long? UnitId { get; private set; }

    public DateOnly? RequiredDate { get; private set; }

    /// <summary>The specification as the customer wrote it. It goes to the suppliers as it is.</summary>
    public string? Specification { get; private set; }

    /// <summary>The manufacturer as the customer named it, which need not be one of the company's.</summary>
    public string? ManufacturerName { get; private set; }

    public string? PartNumber { get; private set; }

    /// <summary>The extra facts, as a JSON list of <c>{ label, value }</c>; empty when there are none.</summary>
    public string DetailsJson { get; private set; } = "[]";

    public static RfqLine Create(Rfq rfq, RfqLineProfile profile, int sortOrder)
    {
        var line = new RfqLine { RfqId = rfq.Id, CompanyId = rfq.CompanyId };
        line.Update(profile, sortOrder);
        return line;
    }

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public void Update(RfqLineProfile profile, int sortOrder)
    {
        var description = OrgText.CleanRequired(profile.Description);
        if (description.Length is 0 or > MaxDescription)
        {
            throw new DomainException("rfq_line.invalid_description", $"A line needs a description of at most {MaxDescription} characters.");
        }

        if (profile.Quantity <= 0 || profile.Quantity > MaxQuantity)
        {
            throw new DomainException("rfq_line.invalid_quantity", "A line needs a quantity greater than zero.");
        }

        SortOrder = sortOrder;
        CustomerLineReference = OrgText.Clean(profile.CustomerLineReference);
        ItemId = profile.ItemId;
        CustomerMaterialNumber = OrgText.Clean(profile.CustomerMaterialNumber);
        Description = description;
        Quantity = profile.Quantity;
        UnitId = profile.UnitId;
        RequiredDate = profile.RequiredDate;
        Specification = OrgText.Clean(profile.Specification);
        ManufacturerName = OrgText.Clean(profile.ManufacturerName);
        PartNumber = OrgText.Clean(profile.PartNumber);
        DetailsJson = Serialize(profile.Extras);
    }

    /// <summary>Matches the line to an item, or takes that away.</summary>
    public void SetItem(long? itemId) => ItemId = itemId;

    /// <summary>Whether saving this would change nothing but the place of the line.</summary>
    public bool Says(RfqLineProfile profile) =>
        CustomerLineReference == OrgText.Clean(profile.CustomerLineReference)
        && ItemId == profile.ItemId
        && CustomerMaterialNumber == OrgText.Clean(profile.CustomerMaterialNumber)
        && Description == OrgText.CleanRequired(profile.Description)
        && Quantity == profile.Quantity
        && UnitId == profile.UnitId
        && RequiredDate == profile.RequiredDate
        && Specification == OrgText.Clean(profile.Specification)
        && ManufacturerName == OrgText.Clean(profile.ManufacturerName)
        && PartNumber == OrgText.Clean(profile.PartNumber)
        && DetailsJson == Serialize(profile.Extras);

    /// <summary>The extra facts the customer gave about the line, in the order they were given.</summary>
    public IReadOnlyList<RfqLineExtra> Extras() =>
        JsonSerializer.Deserialize<List<RfqLineExtra>>(DetailsJson, Json) ?? [];

    private static string Serialize(IReadOnlyList<RfqLineExtra>? extras) =>
        JsonSerializer.Serialize(
            (extras ?? [])
                .Select(extra => new RfqLineExtra(OrgText.CleanRequired(extra.Label), OrgText.CleanRequired(extra.Value)))
                .Where(extra => extra.Label.Length > 0 || extra.Value.Length > 0)
                .ToList(),
            Json);
}
