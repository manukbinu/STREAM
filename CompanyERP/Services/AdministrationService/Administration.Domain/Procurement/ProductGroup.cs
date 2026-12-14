using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>What a product group is: a main group, a sub group (which sits under a main group) or a product group (which sits under a sub group).</summary>
public enum ProductGroupLevel
{
    Main = 0,
    Sub = 1,
    Product = 2,
}

/// <summary>The words the three levels go by: on the wire and on a screen.</summary>
public static class ProductGroupLevels
{
    /// <summary>The word the API and the screens' addresses use: <c>main</c>, <c>sub</c> or <c>product</c>.</summary>
    public static string Word(ProductGroupLevel level) => level switch
    {
        ProductGroupLevel.Main => "main",
        ProductGroupLevel.Sub => "sub",
        _ => "product",
    };

    /// <summary>What the level is called in a sentence: "Main group", "Sub group", "Product group".</summary>
    public static string Name(ProductGroupLevel level) => level switch
    {
        ProductGroupLevel.Main => "Main group",
        ProductGroupLevel.Sub => "Sub group",
        _ => "Product group",
    };

    /// <summary>Reads <c>main</c>, <c>sub</c> or <c>product</c>, whatever its case and the spaces around it.</summary>
    public static bool TryParse(string? word, out ProductGroupLevel level)
    {
        switch (word?.Trim().ToLowerInvariant())
        {
            case "main":
                level = ProductGroupLevel.Main;
                return true;
            case "sub":
                level = ProductGroupLevel.Sub;
                return true;
            case "product":
                level = ProductGroupLevel.Product;
                return true;
            default:
                level = ProductGroupLevel.Product;
                return false;
        }
    }

    /// <summary>The level a group of this level sits under: a sub group under a main group, a product group under a sub group. A main group sits under nothing (null).</summary>
    public static ProductGroupLevel? ParentOf(ProductGroupLevel level) => level switch
    {
        ProductGroupLevel.Sub => ProductGroupLevel.Main,
        ProductGroupLevel.Product => ProductGroupLevel.Sub,
        _ => null,
    };
}

/// <summary>The group another sits under, as far as the rules need to know it: which one, and what kind it is.</summary>
public readonly record struct ProductGroupParent(long Id, ProductGroupLevel Level)
{
    public static ProductGroupParent? Of(ProductGroup? group) => group is null ? null : new ProductGroupParent(group.Id, group.Level);
}

/// <summary>
/// One entry of the list a customer sorts what it buys into: a main group (12), a sub group of a main group (1220) or a product group of a sub group (122010). All three kinds are
/// one list with one number each, which is how the customer's own list names them, so a number is held once in the company whatever its kind. What an entry is never changes after it
/// is made; where it sits can. An item is listed under a main group or a sub group, and a supplier is linked to the main groups and sub groups it deals in; the third level is the
/// list of the products, which are the items, so no item or supplier is tied to an entry of it.
/// </summary>
[ActivityScope("Procurement", "Basic")]
public sealed class ProductGroup : ProcurementEntry
{
    public const int MaxNumber = 20;
    public const int MaxDescription = 500;

    private ProductGroup()
    {
    }

    public ProductGroupLevel Level { get; private set; }

    public string Number { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedNumber { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    /// <summary>The group this one sits under: a sub group's main group, a product group's sub group. A main group has none.</summary>
    public long? ParentId { get; private set; }

    public override string AuditLabel => $"{Number} {Description}";

    protected override string Noun => ProductGroupLevels.Name(Level);

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static ProductGroup Create(ProductGroupLevel level, string number, string description, ProductGroupParent? parent, bool isActive = true)
    {
        var group = new ProductGroup { Level = level, IsActive = isActive };
        group.Update(number, description);
        group.Place(parent);
        return group;
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(string number, string description)
    {
        var cleanNumber = ProcurementText.TidyRequired(number);
        if (cleanNumber.Length is 0 or > MaxNumber)
        {
            throw new DomainException("product_group.invalid_number", $"A product group needs a number of at most {MaxNumber} characters.");
        }

        var cleanDescription = ProcurementText.TidyRequired(description);
        if (cleanDescription.Length is 0 or > MaxDescription)
        {
            throw new DomainException("product_group.invalid_description", $"A product group needs a description of at most {MaxDescription} characters.");
        }

        Number = cleanNumber;
        NormalizedNumber = ProcurementText.Normalize(cleanNumber);
        Description = cleanDescription;
    }

    /// <summary>Puts the group under another of the right kind. Nothing happens if it is under it already.</summary>
    /// <exception cref="DomainException">The group is not of the kind this one sits under.</exception>
    public void MoveUnder(ProductGroupParent? parent)
    {
        if (ParentId == parent?.Id)
        {
            return;
        }

        Place(parent);
    }

    private void Place(ProductGroupParent? parent)
    {
        var wanted = ProductGroupLevels.ParentOf(Level);
        if (wanted is null)
        {
            if (parent is not null)
            {
                throw new DomainException("product_group.invalid_parent", "A main group sits under no other group.");
            }

            ParentId = null;
            return;
        }

        if (parent is not { } above || above.Level != wanted)
        {
            throw new DomainException("product_group.invalid_parent", $"A {ProductGroupLevels.Name(Level).ToLowerInvariant()} sits under a {ProductGroupLevels.Name(wanted.Value).ToLowerInvariant()}.");
        }

        ParentId = above.Id;
    }
}
