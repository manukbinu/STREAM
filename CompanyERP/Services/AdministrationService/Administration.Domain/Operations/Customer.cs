using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>What a person types about a customer, as typed. The entity tidies it.</summary>
public sealed record CustomerProfile(
    string Code,
    string Name,
    string? TaxNumber = null,
    string? CountryCode = null,
    string? EmirateCode = null,
    long? PaymentScheduleId = null,
    string? AccountNumber = null,
    string? Phone = null,
    string? Mobile = null,
    string? Fax = null,
    string? Email = null,
    string? Website = null,
    string? PoBox = null,
    string? Address = null);

/// <summary>
/// A customer of the company. It is added in a branch and stays that branch's; whether the other branches see it is the company's choice
/// (<see cref="OperationsSettings"/>). Its contacts, terms, documents and files are rows of their own that name it; a change to them is
/// written in the log as a change of the customer, and moves its version.
/// </summary>
[ActivityScope("Operations", "Basic")]
public sealed class Customer : BranchEntity, IHasAuditLabel
{
    public const int MaxName = 200;
    public const int MaxTaxNumber = 30;
    public const int MaxAccountNumber = 50;
    public const int MaxPhone = 40;
    public const int MaxEmail = 254;
    public const int MaxWebsite = 200;
    public const int MaxPoBox = 20;
    public const int MaxAddress = 500;
    public const int MaxReason = 500;

    /// <summary>The one country whose customers name an emirate.</summary>
    public const string UnitedArabEmirates = "AE";

    private Customer()
    {
    }

    /// <summary>The customer ID as the company writes it, such as SED-C001. Unique in the company among live customers.</summary>
    public string Code { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    [RecordedByActivity]
    public bool IsActive { get; private set; }

    /// <summary>Why the customer is not active; null while it is.</summary>
    [RecordedByActivity]
    public string? InactiveReason { get; private set; }

    /// <summary>The tax registration number (TRN). Not unique: the companies of a tax group share one.</summary>
    public string? TaxNumber { get; private set; }

    public string? CountryCode { get; private set; }

    /// <summary>Only for a customer in the United Arab Emirates.</summary>
    public string? EmirateCode { get; private set; }

    public long? PaymentScheduleId { get; private set; }

    public string? AccountNumber { get; private set; }

    /// <summary>The telephone number.</summary>
    public string? Phone { get; private set; }

    public string? Mobile { get; private set; }

    public string? Fax { get; private set; }

    public string? Email { get; private set; }

    public string? Website { get; private set; }

    public string? PoBox { get; private set; }

    public string? Address { get; private set; }

    /// <summary>The customer's picture among its files, if it has one.</summary>
    [OperationalData]
    public long? PictureFileId { get; private set; }

    /// <summary>Goes up when only the contacts, terms, documents or picture change, so that the row's version moves with them.</summary>
    [OperationalData]
    public int Revision { get; private set; }

    public string AuditLabel => Name;

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static Customer Create(CustomerProfile profile, bool isActive = true, string? inactiveReason = null)
    {
        var customer = new Customer { IsActive = isActive, InactiveReason = isActive ? null : RequiredReason(inactiveReason) };
        customer.Update(profile);
        return customer;
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(CustomerProfile profile)
    {
        var code = OrgText.CleanRequired(profile.Code);
        var name = OrgText.CleanRequired(profile.Name);

        if (!OrgText.IsCode(code))
        {
            throw new DomainException("customer.invalid_code", "A customer ID is 1 to 30 letters, digits, hyphens or underscores.");
        }

        if (name.Length is 0 or > MaxName)
        {
            throw new DomainException("customer.invalid_name", $"A customer needs a name of at most {MaxName} characters.");
        }

        Code = code;
        NormalizedCode = OrgText.NormalizeCode(code);
        Name = name;
        TaxNumber = OrgText.Clean(profile.TaxNumber);
        CountryCode = OrgText.CleanCountryCode(profile.CountryCode);
        EmirateCode = CountryCode == UnitedArabEmirates ? OrgText.Clean(profile.EmirateCode)?.ToUpperInvariant() : null;
        PaymentScheduleId = profile.PaymentScheduleId;
        AccountNumber = OrgText.Clean(profile.AccountNumber);
        Phone = OrgText.Clean(profile.Phone);
        Mobile = OrgText.Clean(profile.Mobile);
        Fax = OrgText.Clean(profile.Fax);
        Email = OrgText.Clean(profile.Email);
        Website = OrgText.Clean(profile.Website);
        PoBox = OrgText.Clean(profile.PoBox);
        Address = OrgText.Clean(profile.Address);
    }

    /// <summary>Switches the customer on, and forgets why it was off.</summary>
    /// <returns>Whether anything changed.</returns>
    public bool Activate()
    {
        if (IsActive)
        {
            return false;
        }

        var reason = InactiveReason;
        IsActive = true;
        InactiveReason = null;
        Raise(
            ActivityNames.ChangeStatus,
            $"Activated Customer '{Name}'",
            oldValues: new { isActive = false, inactiveReason = reason },
            newValues: new { isActive = true });
        return true;
    }

    /// <summary>Switches the customer off for a reason, or changes the reason it is off for.</summary>
    /// <returns>Whether anything changed.</returns>
    /// <exception cref="DomainException">No reason was given.</exception>
    public bool Deactivate(string? reason)
    {
        var why = RequiredReason(reason);
        if (!IsActive && InactiveReason == why)
        {
            return false;
        }

        var wasActive = IsActive;
        var before = InactiveReason;
        IsActive = false;
        InactiveReason = why;
        Raise(
            ActivityNames.ChangeStatus,
            wasActive ? $"Deactivated Customer '{Name}'" : $"Changed why Customer '{Name}' is inactive",
            oldValues: new { isActive = wasActive, inactiveReason = before },
            newValues: new { isActive = false, inactiveReason = why });
        return true;
    }

    /// <summary>Says in the log what changed among the rows that belong to the customer, and moves its version.</summary>
    public void RecordRelatedChange(string description, object? oldValues, object? newValues)
    {
        Revision++;
        Raise(ActivityNames.Update, description, oldValues, newValues);
    }

    public void SetPicture(long? fileId) => PictureFileId = fileId;

    private static string RequiredReason(string? reason)
    {
        var why = OrgText.CleanRequired(reason);
        return why.Length is > 0 and <= MaxReason
            ? why
            : throw new DomainException("customer.inactive_reason_required", $"Say why the customer is not active, in at most {MaxReason} characters.");
    }
}
