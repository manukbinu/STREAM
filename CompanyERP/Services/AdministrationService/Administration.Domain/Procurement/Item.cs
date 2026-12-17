using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>What a person types about an item, as typed. The entity tidies it.</summary>
public sealed record ItemProfile(
    string Code,
    string Name,
    string? Specification = null,
    long? ProductGroupId = null,
    long? UnitId = null,
    string? ProductGroupCode = null,
    string? AdnocMaterialNumber = null);

/// <summary>
/// A thing the company buys and sells, as it is known in the company: the item ID people say, a name, its specification as a manufacturer would read it, the main group and sub group
/// it is listed under, how it is counted and who makes it. It belongs to the company, so a customer's RFQ read in any branch finds it. What belongs to it (the material numbers customers call
/// it by, the manufacturers it may come from, and the suppliers named for it) are rows of their own that name it; a change to them is written in the log as a change of the item, and moves its
/// version.
/// </summary>
[ActivityScope("Procurement", "Basic")]
public sealed class Item : ProcurementEntry
{
    public const int MaxName = 200;
    public const int MaxSpecification = 4000;
    public const int MaxProductGroupCode = 30;
    public const int MaxAdnocMaterialNumber = 100;

    private Item()
    {
    }

    /// <summary>The item ID as the company writes it, such as ITM-00012. Unique in the company among live items.</summary>
    public string Code { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    /// <summary>
    /// The product group ID the customer's list gave the item (the number of its third-level group, such as 122010). It is a fact the item carries, not its ID: the item ID is
    /// the company's own. It may be empty.
    /// </summary>
    public string? ProductGroupCode { get; private set; }

    /// <summary>ADNOC's material number for the item, as a plain text field. It may be empty.</summary>
    public string? AdnocMaterialNumber { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>The description a manufacturer would quote from: sizes, materials, ratings. It goes to suppliers as it is written.</summary>
    public string? Specification { get; private set; }

    /// <summary>
    /// The group of the product group list the item is listed under: its sub group, or its main group when it has no sub group. Never a product group of the third level: that
    /// level is the list of the products themselves, which are the items.
    /// </summary>
    public long? ProductGroupId { get; private set; }

    public long? UnitId { get; private set; }

    /// <summary>Goes up when only the customers' material numbers or the suppliers change, so that the row's version moves with them.</summary>
    [OperationalData]
    public int Revision { get; private set; }

    public override string AuditLabel => Name;

    protected override string Noun => "Item";

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static Item Create(ItemProfile profile, bool isActive = true)
    {
        var item = new Item { IsActive = isActive };
        item.Update(profile);
        return item;
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(ItemProfile profile)
    {
        var code = OrgText.CleanRequired(profile.Code);
        var name = ProcurementText.TidyRequired(profile.Name);
        var specification = OrgText.Clean(profile.Specification);
        var groupCode = ProcurementText.Tidy(profile.ProductGroupCode);
        var adnocNumber = ProcurementText.Tidy(profile.AdnocMaterialNumber);

        if (!OrgText.IsCode(code))
        {
            throw new DomainException("item.invalid_code", "An item ID is 1 to 30 letters, digits, hyphens or underscores.");
        }

        if (name.Length is 0 or > MaxName)
        {
            throw new DomainException("item.invalid_name", $"An item needs a name of at most {MaxName} characters.");
        }

        if (specification is { Length: > MaxSpecification })
        {
            throw new DomainException("item.invalid_specification", $"The specification can have at most {MaxSpecification} characters.");
        }

        if (groupCode is { Length: > MaxProductGroupCode })
        {
            throw new DomainException("item.invalid_product_group_code", $"The product group ID can have at most {MaxProductGroupCode} characters.");
        }

        if (adnocNumber is { Length: > MaxAdnocMaterialNumber })
        {
            throw new DomainException("item.invalid_adnoc_material_number", $"The ADNOC material number can have at most {MaxAdnocMaterialNumber} characters.");
        }

        Code = code;
        NormalizedCode = OrgText.NormalizeCode(code);
        ProductGroupCode = groupCode;
        AdnocMaterialNumber = adnocNumber;
        Name = name;
        Specification = specification;
        ProductGroupId = profile.ProductGroupId;
        UnitId = profile.UnitId;
    }

    /// <summary>Says in the log what changed among the rows that belong to the item, and moves its version.</summary>
    public void RecordRelatedChange(string description, object? oldValues, object? newValues)
    {
        Revision++;
        Raise(ActivityNames.Update, description, oldValues, newValues);
    }
}

/// <summary>The number a customer calls an item by (ADNOC's material number 120013162014). Changes are logged as changes of the item.</summary>
[NotAudited]
public sealed class ItemCustomerCode : CompanyEntity
{
    public const int MaxMaterialNumber = 100;

    private ItemCustomerCode()
    {
    }

    public long ItemId { get; private set; }

    public long CustomerId { get; private set; }

    public string MaterialNumber { get; private set; } = string.Empty;

    public string NormalizedMaterialNumber { get; private set; } = string.Empty;

    public static ItemCustomerCode Create(Item item, long customerId, string materialNumber) => new()
    {
        ItemId = item.Id,
        CompanyId = item.CompanyId,
        CustomerId = customerId,
        MaterialNumber = ProcurementText.TidyRequired(materialNumber),
        NormalizedMaterialNumber = ProcurementText.Normalize(materialNumber),
    };

    /// <summary>The form a material number is judged and looked up by.</summary>
    public static string Normalized(string? materialNumber) => ProcurementText.Normalize(materialNumber);
}

/// <summary>That a supplier is named for an item: the first place an enquiry for the item looks. Changes are logged as changes of the item.</summary>
[NotAudited]
public sealed class ItemSupplier : CompanyEntity
{
    private ItemSupplier()
    {
    }

    public long ItemId { get; private set; }

    public long SupplierId { get; private set; }

    public static ItemSupplier Create(Item item, long supplierId) => new() { ItemId = item.Id, CompanyId = item.CompanyId, SupplierId = supplierId };

    /// <summary>
    /// A link made from the two ids alone, for loading many at once. It names no company: the platform stamps the working company when the row is saved, as it does for every new row
    /// (a row that names one is looked for among the rows saved with it, which for tens of thousands of rows is what makes a load slow).
    /// </summary>
    public static ItemSupplier Link(long itemId, long supplierId) => new() { ItemId = itemId, SupplierId = supplierId };
}

/// <summary>
/// That an item may come from a manufacturer: one of the manufacturers of the item (an approved vendor list names several for most items), with the numbers that manufacturer knows the item
/// by (<see cref="ItemNumbers"/>: its part number, and the model, serial, drawing, position, tag and assembly numbers). It is the item's own list, apart from what each supplier is approved
/// for. <see cref="ManufacturerId"/> is the id of a supplier of the company's Manufacturer category (docs/adr/0063). Changes are logged as changes of the item.
/// </summary>
[NotAudited]
public sealed class ItemManufacturer : CompanyEntity
{
    public const int MaxNumber = ItemNumbers.Max;

    private ItemManufacturer()
    {
    }

    public long ItemId { get; private set; }

    public long ManufacturerId { get; private set; }

    /// <summary>The number this manufacturer gives the item (EC2DA). Each manufacturer of an item has its own. It may be empty, as each of the numbers below.</summary>
    public string? PartNumber { get; private set; }

    public string? ModelNumber { get; private set; }

    public string? SerialNumber { get; private set; }

    public string? DrawingNumber { get; private set; }

    public string? PositionNumber { get; private set; }

    public string? TagNumber { get; private set; }

    public string? AssemblyNumber { get; private set; }

    /// <summary>All of its numbers together.</summary>
    public ItemNumbers Numbers => new(PartNumber, ModelNumber, SerialNumber, DrawingNumber, PositionNumber, TagNumber, AssemblyNumber);

    /// <exception cref="DomainException">A number is too long. The validators judge it first.</exception>
    public static ItemManufacturer Create(Item item, long manufacturerId, ItemNumbers? numbers = null)
    {
        var link = new ItemManufacturer { ItemId = item.Id, CompanyId = item.CompanyId, ManufacturerId = manufacturerId };
        link.SetNumbers(numbers ?? ItemNumbers.None);
        return link;
    }

    /// <summary>A link made from the two ids alone, for loading many at once (see <see cref="ItemSupplier.Link"/>). It has no numbers.</summary>
    public static ItemManufacturer Link(long itemId, long manufacturerId) => new() { ItemId = itemId, ManufacturerId = manufacturerId };

    /// <exception cref="DomainException">A number is too long.</exception>
    public void SetNumbers(ItemNumbers numbers)
    {
        var clean = numbers.Checked();
        PartNumber = clean.PartNumber;
        ModelNumber = clean.ModelNumber;
        SerialNumber = clean.SerialNumber;
        DrawingNumber = clean.DrawingNumber;
        PositionNumber = clean.PositionNumber;
        TagNumber = clean.TagNumber;
        AssemblyNumber = clean.AssemblyNumber;
    }
}

/// <summary>
/// What a supplier is approved for on an item: one manufacturer's goods, or the supplier's own make ("local manufacture", no manufacturer), and what the list that says so remarks about it.
/// The manufacturer is one the supplier deals in, or the supplier itself when it is a manufacturer (it sells its own make, which it needs no row for). Changes are logged as changes of the item.
/// </summary>
[NotAudited]
public sealed class ItemSupplierApproval : CompanyEntity
{
    public const int MaxRemarks = 500;

    private ItemSupplierApproval()
    {
    }

    /// <summary>The link of the item to the supplier this belongs to (<see cref="ItemSupplier"/>).</summary>
    public long ItemSupplierId { get; private set; }

    /// <summary>The manufacturer; null is local manufacture.</summary>
    public long? ManufacturerId { get; private set; }

    public string? Remarks { get; private set; }

    public bool IsLocal => ManufacturerId is null;

    /// <summary>A row made from the ids alone (the platform stamps the company when it is saved).</summary>
    /// <exception cref="DomainException">The remarks are too long. The validators judge them first.</exception>
    public static ItemSupplierApproval Create(long itemSupplierId, long? manufacturerId, string? remarks)
    {
        var approval = new ItemSupplierApproval { ItemSupplierId = itemSupplierId, ManufacturerId = manufacturerId };
        approval.SetRemarks(remarks);
        return approval;
    }

    /// <exception cref="DomainException">The remarks are too long.</exception>
    public void SetRemarks(string? remarks)
    {
        var clean = OrgText.Clean(remarks);
        if (clean is { Length: > MaxRemarks })
        {
            throw new DomainException("item.invalid_approval_remarks", $"The remarks can have at most {MaxRemarks} characters.");
        }

        Remarks = clean;
    }
}

/// <summary>
/// That a supplier deals in a manufacturer's goods: another make than its own, for a supplier that is a manufacturer itself (it sells its own make directly and is never in its own list).
/// Changes are logged as changes of the supplier.
/// </summary>
[NotAudited]
public sealed class SupplierManufacturer : CompanyEntity
{
    private SupplierManufacturer()
    {
    }

    public long SupplierId { get; private set; }

    public long ManufacturerId { get; private set; }

    public static SupplierManufacturer Create(Supplier supplier, long manufacturerId) =>
        new() { SupplierId = supplier.Id, CompanyId = supplier.CompanyId, ManufacturerId = manufacturerId };

    /// <summary>A link made from the two ids alone, for loading many at once (see <see cref="ItemSupplier.Link"/>).</summary>
    public static SupplierManufacturer Link(long supplierId, long manufacturerId) => new() { SupplierId = supplierId, ManufacturerId = manufacturerId };
}

/// <summary>
/// That a supplier deals in the items of a main group or of a sub group. Changes are logged as changes of the supplier. A supplier that deals in a main group deals in the items of
/// every sub group under it.
/// </summary>
[NotAudited]
public sealed class SupplierProductGroup : CompanyEntity
{
    private SupplierProductGroup()
    {
    }

    public long SupplierId { get; private set; }

    public long ProductGroupId { get; private set; }

    public static SupplierProductGroup Create(Supplier supplier, long productGroupId) =>
        new() { SupplierId = supplier.Id, CompanyId = supplier.CompanyId, ProductGroupId = productGroupId };

    /// <summary>A link made from the two ids alone, for loading many at once (see <see cref="ItemSupplier.Link"/>).</summary>
    public static SupplierProductGroup Link(long supplierId, long productGroupId) => new() { SupplierId = supplierId, ProductGroupId = productGroupId };
}
