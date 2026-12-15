namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>The most that the windows of a supplier and of an item hold, which an import holds as well.</summary>
public static class SupplyLimits
{
    public const int MaxItemsPerSupplier = 500;
    public const int MaxManufacturersPerSupplier = 500;
    public const int MaxSuppliersPerItem = 200;
    public const int MaxManufacturersPerItem = 500;
    public const int MaxProductGroupsPerSupplier = 500;
}
