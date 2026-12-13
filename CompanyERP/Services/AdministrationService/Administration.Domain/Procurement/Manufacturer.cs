using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>
/// Who makes an item (COMEM, Expo Technologies). The other names a document calls it by ("COMEM S.p.A.", "Expo Technologies United Kingdom") are its aliases, rows of their own
/// that name it, so that a customer's RFQ finds the manufacturer however it writes it. A supplier is linked to the manufacturers it deals in.
/// </summary>
[ActivityScope("Procurement", "Basic")]
public sealed class Manufacturer : ProcurementEntry
{
    public const int MaxName = 200;

    private Manufacturer()
    {
    }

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

    public override string AuditLabel => Name;

    protected override string Noun => "Manufacturer";

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static Manufacturer Create(string name, string? countryCode, bool isActive = true, string? emirateCode = null)
    {
        var manufacturer = new Manufacturer { IsActive = isActive };
        manufacturer.Update(name, countryCode, emirateCode);
        return manufacturer;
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
