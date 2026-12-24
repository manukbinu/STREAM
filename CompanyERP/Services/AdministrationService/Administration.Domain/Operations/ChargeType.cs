using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// A kind of cost that comes on top of the suppliers' prices (shipping, handling, customs duty): the one a person picks for each charge of a cost sheet (docs/adr/0070). It belongs to the company, not to a
/// branch, so that every branch's cost sheets pick from the same list. Once a cost sheet uses it, it is switched off rather than deleted.
/// </summary>
[ActivityScope("Operations", "Basic")]
public sealed class ChargeType : CompanyEntity, IHasAuditLabel
{
    public const int MaxCode = 20;
    public const int MaxName = 100;
    public const int MaxDescription = 500;

    private ChargeType()
    {
    }

    public string Code { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Whether the type is offered on a cost sheet. Changed only by <see cref="Activate"/> and <see cref="Deactivate"/>, which record it.</summary>
    [RecordedByActivity]
    public bool IsActive { get; private set; }

    public string AuditLabel => Name;

    /// <summary>A code is 1 to <see cref="MaxCode"/> letters, digits, hyphens or underscores.</summary>
    public static bool IsCode(string? value)
    {
        var code = OrgText.CleanRequired(value);
        return code.Length is >= 1 and <= MaxCode && code.All(character => character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_');
    }

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static ChargeType Create(string code, string name, string? description, bool isActive = true)
    {
        var type = new ChargeType { IsActive = isActive };
        type.Update(code, name, description);
        return type;
    }

    /// <summary>A type a company starts with: made with the company, or by the seed for one that has none. It names the company because there is no working context to stamp it from.</summary>
    public static ChargeType CreateForCompany(long companyId, string code, string name, string? description)
    {
        var type = Create(code, name, description);
        type.CompanyId = companyId;
        return type;
    }

    /// <summary>What every company starts with (code, name, description).</summary>
    public static IReadOnlyList<(string Code, string Name, string Description)> Defaults { get; } =
    [
        ("SHIP", "Shipping", "Freight by sea, air or road to the place of delivery."),
        ("HAND", "Handling", "Packing, loading and work in the warehouse."),
        ("DUTY", "Customs duty", "Duty and clearance when the goods enter the country."),
        ("INS", "Insurance", "Cover for the goods on the way."),
        ("BANK", "Bank charges", "Transfers, letters of credit and guarantees."),
        ("OTHER", "Other", "Anything else: say on the cost sheet what it is."),
    ];

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(string code, string name, string? description)
    {
        var cleanCode = OrgText.CleanRequired(code);
        var cleanName = OrgText.CleanRequired(name);
        var cleanDescription = OrgText.Clean(description);

        if (!IsCode(cleanCode))
        {
            throw new DomainException("charge_type.invalid_code", $"A charge type code is 1 to {MaxCode} letters, digits, hyphens or underscores.");
        }

        if (cleanName.Length is 0 or > MaxName)
        {
            throw new DomainException("charge_type.invalid_name", $"A charge type needs a name of at most {MaxName} characters.");
        }

        if (cleanDescription is { Length: > MaxDescription })
        {
            throw new DomainException("charge_type.invalid_description", $"The description can have at most {MaxDescription} characters.");
        }

        Code = cleanCode;
        NormalizedCode = OrgText.NormalizeCode(cleanCode);
        Name = cleanName;
        NormalizedName = OrgText.NormalizeCode(cleanName);
        Description = cleanDescription;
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
            $"{(active ? "Activated" : "Deactivated")} charge type '{Name}'",
            oldValues: new { isActive = !active },
            newValues: new { isActive = active });
        return true;
    }
}
