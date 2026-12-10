using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Branches;

/// <summary>What a branch says about itself: everything an administrator types in the form, as typed. The entity tidies it (see <see cref="OrgText"/>).</summary>
public sealed record BranchProfile(
    string Code,
    string Name,
    string? Email = null,
    string? Phone = null,
    string? AddressLine1 = null,
    string? AddressLine2 = null,
    string? City = null,
    string? State = null,
    string? PostalCode = null,
    string? CountryCode = null);

/// <summary>
/// A place a company works from. It belongs to one company, stamped by the platform from the working context when the row is inserted and never
/// changed after (it is a <see cref="CompanyEntity"/>); it is also the table that branch-scoped rows of this service refer to. Identity keeps a
/// copy of its code, name and state, fed by an event written whenever it changes. Switching it on or off is recorded by the entity itself.
/// </summary>
[ActivityScope("Administration", "Basic")]
public sealed class Branch : CompanyEntity, IHasAuditLabel, IBranchRecord
{
    private Branch()
    {
    }

    /// <summary>The short identifier people recognise it by, as typed. Unique within its company among live branches, whatever the case.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>The code in the form used for uniqueness and lookups (upper-case). Derived from <see cref="Code"/>, so it is never news in the activity log.</summary>
    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public string? AddressLine1 { get; private set; }

    public string? AddressLine2 { get; private set; }

    public string? City { get; private set; }

    public string? State { get; private set; }

    public string? PostalCode { get; private set; }

    /// <summary>ISO 3166-1 alpha-2, in capitals.</summary>
    public string? CountryCode { get; private set; }

    /// <summary>Whether the branch may be worked in. Changed only by <see cref="Activate"/> and <see cref="Deactivate"/>, which record it.</summary>
    [RecordedByActivity]
    public bool IsActive { get; private set; }

    public string AuditLabel => Name;

    /// <summary>A new branch. Its company is not named here: the platform stamps it with the working company when the row is saved.</summary>
    /// <exception cref="DomainException">The code or the name is not acceptable. The validators judge them first, so this is a bug, never a user's mistake.</exception>
    public static Branch Create(BranchProfile profile, bool isActive = true)
    {
        var branch = new Branch { IsActive = isActive };
        branch.Apply(profile);
        return branch;
    }

    /// <summary>Replaces what the branch says about itself. Values that are the same as before change nothing, and so write nothing.</summary>
    /// <exception cref="DomainException">The code or the name is not acceptable.</exception>
    public void Update(BranchProfile profile) => Apply(profile);

    /// <summary>Switches the branch on. Returns false, and records nothing, when it already was.</summary>
    public bool Activate() => ChangeStatus(true);

    /// <summary>Switches the branch off. Returns false, and records nothing, when it already was.</summary>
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
            $"{(active ? "Activated" : "Deactivated")} Branch '{Name}'",
            oldValues: new { isActive = !active },
            newValues: new { isActive = active });
        return true;
    }

    private void Apply(BranchProfile profile)
    {
        var code = OrgText.CleanRequired(profile.Code);
        var name = OrgText.CleanRequired(profile.Name);

        if (!OrgText.IsCode(code))
        {
            throw new DomainException("branch.invalid_code", "A branch code is 1 to 30 letters, digits, hyphens or underscores.");
        }

        if (name.Length == 0)
        {
            throw new DomainException("branch.invalid_name", "A branch needs a name.");
        }

        Code = code;
        NormalizedCode = OrgText.NormalizeCode(code);
        Name = name;
        Email = OrgText.Clean(profile.Email);
        Phone = OrgText.Clean(profile.Phone);
        AddressLine1 = OrgText.Clean(profile.AddressLine1);
        AddressLine2 = OrgText.Clean(profile.AddressLine2);
        City = OrgText.Clean(profile.City);
        State = OrgText.Clean(profile.State);
        PostalCode = OrgText.Clean(profile.PostalCode);
        CountryCode = OrgText.CleanCountryCode(profile.CountryCode);
    }
}
