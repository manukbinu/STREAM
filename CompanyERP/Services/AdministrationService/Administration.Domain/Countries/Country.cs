using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Countries;

/// <summary>What an administrator types about a country, as typed. The entity tidies it.</summary>
public sealed record CountryProfile(
    string Code,
    string Name,
    string? Alpha3Code = null,
    string? DialingCode = null,
    string? CurrencyCode = null);

/// <summary>
/// A country: global master data, the list every country dropdown reads. A company and a branch keep its two-letter code, so the code
/// is fixed once the country is made; everything else may change.
/// </summary>
[ActivityScope("Administration", "Basic")]
public sealed class Country : AuditableEntity, IHasAuditLabel
{
    public const int MaxName = 100;
    public const int Alpha3Length = 3;
    public const int MaxDialingCode = 10;
    public const int CurrencyLength = 3;

    private Country()
    {
    }

    /// <summary>ISO 3166-1 alpha-2, in capitals. Unique among live countries.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>ISO 3166-1 alpha-3, in capitals.</summary>
    public string? Alpha3Code { get; private set; }

    /// <summary>The international dialing code, such as +971.</summary>
    public string? DialingCode { get; private set; }

    /// <summary>ISO 4217, in capitals.</summary>
    public string? CurrencyCode { get; private set; }

    /// <summary>Whether the country is offered in dropdowns. Changed only by <see cref="Activate"/> and <see cref="Deactivate"/>, which record it.</summary>
    [RecordedByActivity]
    public bool IsActive { get; private set; }

    public string AuditLabel => Name;

    /// <exception cref="DomainException">The code or the name is not acceptable. The validators judge them first.</exception>
    public static Country Create(CountryProfile profile, bool isActive = true)
    {
        if (!OrgText.IsCountryCode(profile.Code))
        {
            throw new DomainException("country.invalid_code", "A country code is two letters.");
        }

        var country = new Country { IsActive = isActive, Code = OrgText.CleanCountryCode(profile.Code)! };
        country.Update(profile);
        return country;
    }

    /// <summary>Replaces the details. The code in the profile is not read: a country keeps the code it was made with.</summary>
    /// <exception cref="DomainException">The name is not acceptable.</exception>
    public void Update(CountryProfile profile)
    {
        var name = OrgText.CleanRequired(profile.Name);
        if (name.Length == 0)
        {
            throw new DomainException("country.invalid_name", "A country needs a name.");
        }

        Name = name;
        Alpha3Code = OrgText.Clean(profile.Alpha3Code)?.ToUpperInvariant();
        DialingCode = OrgText.Clean(profile.DialingCode);
        CurrencyCode = OrgText.Clean(profile.CurrencyCode)?.ToUpperInvariant();
    }

    public bool Activate() => ChangeStatus(true);

    public bool Deactivate() => ChangeStatus(false);

    private bool ChangeStatus(bool active)
    {
        if (IsActive == active)
        {
            return false;
        }

        IsActive = active;
        Raise(
            ActivityNames.ChangeStatus,
            $"{(active ? "Activated" : "Deactivated")} Country '{Name}'",
            oldValues: new { isActive = !active },
            newValues: new { isActive = active });
        return true;
    }
}
