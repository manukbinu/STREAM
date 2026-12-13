using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>
/// What kind of thing an item is (relief valve, breather, thermometer). A supplier is linked to the categories it deals in, which is how an item no supplier is named for yet
/// still finds the suppliers to ask.
/// </summary>
[ActivityScope("Procurement", "Basic")]
public sealed class ItemCategory : ProcurementEntry
{
    public const int MaxName = 100;

    private ItemCategory()
    {
    }

    public string Name { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    public override string AuditLabel => Name;

    protected override string Noun => "Item category";

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static ItemCategory Create(string name, bool isActive = true)
    {
        var category = new ItemCategory { IsActive = isActive };
        category.Update(name);
        return category;
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(string name)
    {
        var cleanName = ProcurementText.TidyRequired(name);

        if (cleanName.Length is 0 or > MaxName)
        {
            throw new DomainException("item_category.invalid_name", $"An item category needs a name of at most {MaxName} characters.");
        }

        Name = cleanName;
        NormalizedName = ProcurementText.Normalize(cleanName);
    }
}
