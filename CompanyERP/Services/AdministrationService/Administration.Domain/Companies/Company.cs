using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Companies;

/// <summary>What a company says about itself: everything an administrator types in the form, as typed. The entity tidies it (see <see cref="OrgText"/>).</summary>
public sealed record CompanyProfile(
    string Code,
    string Name,
    string? LegalName = null,
    string? RegistrationNumber = null,
    string? TaxNumber = null,
    string? Email = null,
    string? Phone = null,
    string? Website = null,
    string? AddressLine1 = null,
    string? AddressLine2 = null,
    string? City = null,
    string? State = null,
    string? PostalCode = null,
    string? CountryCode = null,
    string? TimeZone = null);

/// <summary>
/// A company of the group: global master data, so it carries no company of its own (it <em>is</em> the company). Identity keeps a copy of its code, name and
/// state for the people assigned to it, fed by an event that is written whenever it changes. Switching it on or off is recorded by the entity itself,
/// as a named activity, so a status can never change without its entry in the activity log.
/// </summary>
[ActivityScope("Administration", "Basic")]
public sealed class Company : AuditableEntity, IHasAuditLabel, ICompanyRecord
{
    private Company()
    {
    }

    /// <summary>The short identifier people recognise it by, as typed. Unique among live companies, whatever the case.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>The code in the form used for uniqueness and lookups (upper-case). Derived from <see cref="Code"/>, so it is never news in the activity log.</summary>
    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? LegalName { get; private set; }

    public string? RegistrationNumber { get; private set; }

    public string? TaxNumber { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public string? Website { get; private set; }

    public string? AddressLine1 { get; private set; }

    public string? AddressLine2 { get; private set; }

    public string? City { get; private set; }

    public string? State { get; private set; }

    public string? PostalCode { get; private set; }

    /// <summary>ISO 3166-1 alpha-2, in capitals.</summary>
    public string? CountryCode { get; private set; }

    /// <summary>An IANA time zone identifier. Null means UTC until one is set.</summary>
    public string? TimeZone { get; private set; }

    /// <summary>Whether the company may be worked in. Changed only by <see cref="Activate"/> and <see cref="Deactivate"/>, which record it.</summary>
    [RecordedByActivity]
    public bool IsActive { get; private set; }

    public string AuditLabel => Name;

    /// <exception cref="DomainException">The code or the name is not acceptable. The validators judge them first, so this is a bug, never a user's mistake.</exception>
    public static Company Create(CompanyProfile profile, bool isActive = true)
    {
        var company = new Company { IsActive = isActive };
        company.Apply(profile);
        return company;
    }

    /// <summary>Replaces what the company says about itself. Values that are the same as before change nothing, and so write nothing.</summary>
    /// <exception cref="DomainException">The code or the name is not acceptable.</exception>
    public void Update(CompanyProfile profile) => Apply(profile);

    /// <summary>Switches the company on. Returns false, and records nothing, when it already was.</summary>
    public bool Activate() => ChangeStatus(true);

    /// <summary>Switches the company off. Returns false, and records nothing, when it already was.</summary>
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
            $"{(active ? "Activated" : "Deactivated")} Company '{Name}'",
            oldValues: new { isActive = !active },
            newValues: new { isActive = active });
        return true;
    }

    private void Apply(CompanyProfile profile)
    {
        var code = OrgText.CleanRequired(profile.Code);
        var name = OrgText.CleanRequired(profile.Name);

        if (!OrgText.IsCode(code))
        {
            throw new DomainException("company.invalid_code", "A company code is 1 to 30 letters, digits, hyphens or underscores.");
        }

        if (name.Length == 0)
        {
            throw new DomainException("company.invalid_name", "A company needs a name.");
        }

        Code = code;
        NormalizedCode = OrgText.NormalizeCode(code);
        Name = name;
        LegalName = OrgText.Clean(profile.LegalName);
        RegistrationNumber = OrgText.Clean(profile.RegistrationNumber);
        TaxNumber = OrgText.Clean(profile.TaxNumber);
        Email = OrgText.Clean(profile.Email);
        Phone = OrgText.Clean(profile.Phone);
        Website = OrgText.Clean(profile.Website);
        AddressLine1 = OrgText.Clean(profile.AddressLine1);
        AddressLine2 = OrgText.Clean(profile.AddressLine2);
        City = OrgText.Clean(profile.City);
        State = OrgText.Clean(profile.State);
        PostalCode = OrgText.Clean(profile.PostalCode);
        CountryCode = OrgText.CleanCountryCode(profile.CountryCode);
        TimeZone = OrgText.Clean(profile.TimeZone);
    }
}
