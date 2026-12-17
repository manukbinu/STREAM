using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>What a person types about a supplier, as typed. The entity tidies it.</summary>
public sealed record SupplierProfile(
    string Code,
    string Name,
    DateOnly ActiveFrom,
    string? TaxNumber = null,
    string? TradeLicenceNumber = null,
    string? CountryCode = null,
    string? EmirateCode = null,
    long? PaymentScheduleId = null,
    string? Location = null,
    string? PoBox = null,
    string? Mobile = null,
    string? Phone = null,
    string? Email = null,
    string? Website = null,
    string? Fax = null,
    string? Address = null,
    long? SupplierCategoryId = null);

/// <summary>
/// A supplier of the company. It is added in a branch and stays that branch's; whether the other branches see it is the company's choice
/// (<see cref="OperationsSettings"/>). Its bank accounts, contacts, terms, documents and files are rows of their own that name it; a change to
/// them is written in the log as a change of the supplier, and moves its version.
/// </summary>
[ActivityScope("Operations", "Basic")]
public sealed class Supplier : BranchEntity, IHasAuditLabel
{
    public const int MaxName = 200;
    public const int MaxTaxNumber = 30;
    public const int MaxTradeLicenceNumber = 50;
    public const int MaxLocation = 100;
    public const int MaxPoBox = 20;
    public const int MaxPhone = 40;
    public const int MaxEmail = 254;
    public const int MaxWebsite = 200;
    public const int MaxAddress = 500;
    public const int MaxReason = 500;

    private Supplier()
    {
    }

    /// <summary>The supplier ID as the company writes it, such as SED-S001. Unique in the company among live suppliers.</summary>
    public string Code { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// The name the way <see cref="ProcurementText.Normalize"/> writes it (tidied and upper-cased): how a manufacturer is found by what a customer's file calls it, and told from another of the same name.
    /// Set whenever the name is.
    /// </summary>
    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    [RecordedByActivity]
    public bool IsActive { get; private set; }

    /// <summary>Why the supplier is not active; null while it is.</summary>
    [RecordedByActivity]
    public string? InactiveReason { get; private set; }

    /// <summary>The day the supplier counts as active from. Information only: nothing is refused because of it.</summary>
    public DateOnly ActiveFrom { get; private set; }

    /// <summary>The tax registration number (TRN). Not unique: the companies of a tax group share one.</summary>
    public string? TaxNumber { get; private set; }

    public string? TradeLicenceNumber { get; private set; }

    public string? CountryCode { get; private set; }

    /// <summary>Only for a supplier in the United Arab Emirates.</summary>
    public string? EmirateCode { get; private set; }

    public long? PaymentScheduleId { get; private set; }

    /// <summary>The kind of supplier it is, from the company's list of supplier categories; none for one never given a category.</summary>
    public long? SupplierCategoryId { get; private set; }

    /// <summary>Where the supplier is, in words: a district or a landmark.</summary>
    public string? Location { get; private set; }

    public string? PoBox { get; private set; }

    public string? Mobile { get; private set; }

    /// <summary>The telephone number.</summary>
    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? Website { get; private set; }

    public string? Fax { get; private set; }

    public string? Address { get; private set; }

    /// <summary>The supplier's picture among its files, if it has one.</summary>
    [OperationalData]
    public long? PictureFileId { get; private set; }

    /// <summary>Goes up when only the bank accounts, contacts, terms, documents or picture change, so that the row's version moves with them.</summary>
    [OperationalData]
    public int Revision { get; private set; }

    public string AuditLabel => Name;

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static Supplier Create(SupplierProfile profile, bool isActive = true, string? inactiveReason = null)
    {
        var supplier = new Supplier { IsActive = isActive, InactiveReason = isActive ? null : RequiredReason(inactiveReason) };
        supplier.Update(profile);
        return supplier;
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(SupplierProfile profile)
    {
        var code = OrgText.CleanRequired(profile.Code);
        var name = OrgText.CleanRequired(profile.Name);

        if (!OrgText.IsCode(code))
        {
            throw new DomainException("supplier.invalid_code", "A supplier ID is 1 to 30 letters, digits, hyphens or underscores.");
        }

        if (name.Length is 0 or > MaxName)
        {
            throw new DomainException("supplier.invalid_name", $"A supplier needs a name of at most {MaxName} characters.");
        }

        Code = code;
        NormalizedCode = OrgText.NormalizeCode(code);
        Name = name;
        NormalizedName = ProcurementText.Normalize(name);
        ActiveFrom = profile.ActiveFrom;
        TaxNumber = OrgText.Clean(profile.TaxNumber);
        TradeLicenceNumber = OrgText.Clean(profile.TradeLicenceNumber);
        CountryCode = OrgText.CleanCountryCode(profile.CountryCode);
        EmirateCode = Emirate.CodeFor(CountryCode, profile.EmirateCode);
        PaymentScheduleId = profile.PaymentScheduleId;
        SupplierCategoryId = profile.SupplierCategoryId is > 0 ? profile.SupplierCategoryId : null;
        Location = OrgText.Clean(profile.Location);
        PoBox = OrgText.Clean(profile.PoBox);
        Mobile = OrgText.Clean(profile.Mobile);
        Phone = OrgText.Clean(profile.Phone);
        Email = OrgText.Clean(profile.Email);
        Website = OrgText.Clean(profile.Website);
        Fax = OrgText.Clean(profile.Fax);
        Address = OrgText.Clean(profile.Address);
    }

    /// <summary>Switches the supplier on, and forgets why it was off.</summary>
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
            $"Activated Supplier '{Name}'",
            oldValues: new { isActive = false, inactiveReason = reason },
            newValues: new { isActive = true });
        return true;
    }

    /// <summary>Switches the supplier off for a reason, or changes the reason it is off for.</summary>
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
            wasActive ? $"Deactivated Supplier '{Name}'" : $"Changed why Supplier '{Name}' is inactive",
            oldValues: new { isActive = wasActive, inactiveReason = before },
            newValues: new { isActive = false, inactiveReason = why });
        return true;
    }

    /// <summary>Says in the log what changed among the rows that belong to the supplier, and moves its version.</summary>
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
            : throw new DomainException("supplier.inactive_reason_required", $"Say why the supplier is not active, in at most {MaxReason} characters.");
    }
}
