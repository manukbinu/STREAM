using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// A kind of supplier the company deals with (Manufacturer, Stockist, Local supplier). It belongs to the company, not to a branch, so that every branch's
/// suppliers are sorted by the same list. A category that is not wanted any more is switched off.
/// </summary>
[ActivityScope("Operations", "Basic")]
public sealed class SupplierCategory : CompanyEntity, IHasAuditLabel
{
    public const int MaxCode = 20;
    public const int MaxName = 100;
    public const int MaxRemarks = 500;

    /// <summary>
    /// The code of the category whose suppliers are the company's manufacturers (docs/adr/0063): a manufacturer is a supplier of this category. It is the one place the code is written; a company's
    /// category of this code can be neither deleted, nor switched off, nor given another code.
    /// </summary>
    public const string ManufacturerCode = "MANUFACTURER";

    private SupplierCategory()
    {
    }

    public string Code { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    public string? Remarks { get; private set; }

    /// <summary>Whether the type is offered when a supplier is sorted. Changed only by <see cref="Activate"/> and <see cref="Deactivate"/>, which record it.</summary>
    [RecordedByActivity]
    public bool IsActive { get; private set; }

    public string AuditLabel => Name;

    /// <summary>Whether this is the company's Manufacturer category (<see cref="ManufacturerCode"/>): the one every manufacturer belongs to.</summary>
    public bool IsManufacturer => NormalizedCode == ManufacturerCode;

    /// <summary>A code is 1 to <see cref="MaxCode"/> letters, digits, hyphens or underscores.</summary>
    public static bool IsCode(string? value)
    {
        var code = OrgText.CleanRequired(value);
        return code.Length is >= 1 and <= MaxCode && code.All(character => character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_');
    }

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static SupplierCategory Create(string code, string name, string? remarks, bool isActive = true)
    {
        var type = new SupplierCategory { IsActive = isActive };
        type.Update(code, name, remarks);
        return type;
    }

    /// <summary>The categories a company starts with: made by the seed, which names the company because there is no working context to stamp it from.</summary>
    public static SupplierCategory CreateForCompany(long companyId, string code, string name, string? remarks)
    {
        var type = Create(code, name, remarks);
        type.CompanyId = companyId;
        return type;
    }

    /// <summary>What every company starts with (code, name, remarks).</summary>
    public static IReadOnlyList<(string Code, string Name, string Remarks)> Defaults { get; } =
    [
        (ManufacturerCode, "Manufacturer", "Makes the goods it sells."),
        ("EXCLUSIVE", "Exclusive", "The only supplier that may sell a make in the region."),
        ("STOCKIST", "Stockist", "Keeps the goods in stock and sells them on."),
        ("DISTRIBUTOR", "Distributer", "Buys from manufacturers and distributes to others."),
        ("LOCAL", "Local supplier", "A supplier in the country, for goods bought locally."),
    ];

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(string code, string name, string? remarks)
    {
        var cleanCode = OrgText.CleanRequired(code);
        var cleanName = OrgText.CleanRequired(name);
        var cleanRemarks = OrgText.Clean(remarks);

        if (!IsCode(cleanCode))
        {
            throw new DomainException("supplier_category.invalid_code", $"A supplier category code is 1 to {MaxCode} letters, digits, hyphens or underscores.");
        }

        if (cleanName.Length is 0 or > MaxName)
        {
            throw new DomainException("supplier_category.invalid_name", $"A supplier category needs a name of at most {MaxName} characters.");
        }

        if (cleanRemarks is { Length: > MaxRemarks })
        {
            throw new DomainException("supplier_category.invalid_remarks", $"The remarks can have at most {MaxRemarks} characters.");
        }

        Code = cleanCode;
        NormalizedCode = OrgText.NormalizeCode(cleanCode);
        Name = cleanName;
        NormalizedName = OrgText.NormalizeCode(cleanName);
        Remarks = cleanRemarks;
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
            $"{(active ? "Activated" : "Deactivated")} supplier category '{Name}'",
            oldValues: new { isActive = !active },
            newValues: new { isActive = active });
        return true;
    }
}
