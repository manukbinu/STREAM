using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>
/// Who makes an item (COMEM, Expo Technologies). The other names a document calls it by ("COMEM S.p.A.", "Expo Technologies United Kingdom") are its aliases, rows of their own
/// that name it, so that a customer's RFQ finds the manufacturer however it writes it. A supplier is linked to the manufacturers it deals in. A manufacturer may have an ID, the number
/// a customer's list gives it (ADNOC's 29010420): two manufacturers may then share a name, because their IDs tell them apart.
/// </summary>
[ActivityScope("Procurement", "Basic")]
public sealed class Manufacturer : ProcurementEntry
{
    public const int MaxName = 200;

    private Manufacturer()
    {
    }

    /// <summary>The manufacturer ID as the customer or the company writes it. Optional: a manufacturer made by hand has none. Unique in the company among live manufacturers that have one.</summary>
    public string? Code { get; private set; }

    [OperationalData]
    public string? NormalizedCode { get; private set; }

    public string Name { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    /// <summary>The country the manufacturer is in, if it is known.</summary>
    public string? CountryCode { get; private set; }

    /// <summary>The emirate it is in. Only for a manufacturer in the United Arab Emirates (<see cref="Emirate.CodeFor"/>); there it is optional.</summary>
    public string? EmirateCode { get; private set; }

    /// <summary>Goes up when only the aliases change, so that the row's version moves with them.</summary>
    [OperationalData]
    public int Revision { get; private set; }

    /// <summary>How the manufacturer is told from another that goes by the same name: its ID and its name, or its name alone when it has no ID.</summary>
    public string Label => LabelOf(Code, Name);

    public override string AuditLabel => Label;

    protected override string Noun => "Manufacturer";

    /// <summary>"29010420 · COMEM S.p.A.", or just the name when there is no ID: the one form a manufacturer is named in wherever the name alone would not tell two apart.</summary>
    public static string LabelOf(string? code, string name) => string.IsNullOrEmpty(code) ? name : $"{code} · {name}";

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static Manufacturer Create(string name, string? countryCode, bool isActive = true, string? emirateCode = null, string? code = null)
    {
        var manufacturer = new Manufacturer { IsActive = isActive };
        manufacturer.Update(name, countryCode, emirateCode);
        manufacturer.SetCode(code);
        return manufacturer;
    }

    /// <summary>Gives the manufacturer an ID, or takes it away (blank).</summary>
    /// <exception cref="DomainException">The ID is not 1 to 30 letters, digits, hyphens or underscores.</exception>
    public void SetCode(string? code)
    {
        var clean = OrgText.Clean(code);
        if (clean is not null && !OrgText.IsCode(clean))
        {
            throw new DomainException("manufacturer.invalid_code", "A manufacturer ID is 1 to 30 letters, digits, hyphens or underscores, with no spaces.");
        }

        Code = clean;
        NormalizedCode = clean is null ? null : OrgText.NormalizeCode(clean);
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(string name, string? countryCode, string? emirateCode = null)
    {
        var cleanName = ProcurementText.TidyRequired(name);

        if (cleanName.Length is 0 or > MaxName)
        {
            throw new DomainException("manufacturer.invalid_name", $"A manufacturer needs a name of at most {MaxName} characters.");
        }

        Name = cleanName;
        NormalizedName = ProcurementText.Normalize(cleanName);
        CountryCode = OrgText.CleanCountryCode(countryCode);

        // An emirate is kept only with the United Arab Emirates: change the country and it goes.
        EmirateCode = Emirate.CodeFor(CountryCode, emirateCode);
    }

    /// <summary>Says in the log what changed among the rows that belong to the manufacturer, and moves its version.</summary>
    public void RecordRelatedChange(string description, object? oldValues, object? newValues)
    {
        Revision++;
        Raise(ActivityNames.Update, description, oldValues, newValues);
    }
}

/// <summary>Another name for a manufacturer. Changes are logged as changes of the manufacturer.</summary>
[NotAudited]
public sealed class ManufacturerAlias : CompanyEntity
{
    private ManufacturerAlias()
    {
    }

    public long ManufacturerId { get; private set; }

    public string Alias { get; private set; } = string.Empty;

    public string NormalizedAlias { get; private set; } = string.Empty;

    public static ManufacturerAlias Create(Manufacturer manufacturer, string alias) => new()
    {
        ManufacturerId = manufacturer.Id,
        CompanyId = manufacturer.CompanyId,
        Alias = ProcurementText.TidyRequired(alias),
        NormalizedAlias = ProcurementText.Normalize(alias),
    };
}
