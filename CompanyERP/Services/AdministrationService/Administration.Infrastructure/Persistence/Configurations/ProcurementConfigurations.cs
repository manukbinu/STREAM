using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// Procurement's basic data belongs to the company, not to a branch: company_id and its foreign key and filter come from the platform. Each entry has the key (id, company_id), so
// what refers to it can say it is one of its own company. A unit, a product group, a manufacturer or an item is unique in the company among live rows. What belongs to an entry
// (aliases, customers' material numbers, suppliers) refers to it by (parent_id, company_id), so no row can belong to another company's entry. A name or a number that must also be
// unique across the entries (an alias against another unit's code, a material number against another item's) is judged by the handlers, over live entries only: a deleted
// entry's rows stay where they are, and must not keep a name from a new one.

internal sealed class UnitOfMeasureConfiguration : IEntityTypeConfiguration<UnitOfMeasure>
{
    public void Configure(EntityTypeBuilder<UnitOfMeasure> builder)
    {
        builder.ToTable("units_of_measure");

        builder.Property(unit => unit.Code).HasMaxLength(UnitOfMeasure.MaxCode).IsRequired();
        builder.Property(unit => unit.NormalizedCode).HasMaxLength(UnitOfMeasure.MaxCode).IsRequired();
        builder.Property(unit => unit.Name).HasMaxLength(UnitOfMeasure.MaxName).IsRequired();
        builder.Property(unit => unit.NormalizedName).HasMaxLength(UnitOfMeasure.MaxName).IsRequired();
        builder.Property(unit => unit.IsActive).IsRequired();
        builder.Property(unit => unit.Revision).IsRequired();

        builder.HasAlternateKey(unit => new { unit.Id, unit.CompanyId });

        builder.HasIndex(unit => new { unit.CompanyId, unit.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_units_of_measure_company_code")
            .HasFilter("is_deleted = false");

        builder.HasIndex(unit => new { unit.CompanyId, unit.NormalizedName })
            .IsUnique()
            .HasDatabaseName("ux_units_of_measure_company_name")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class UnitAliasConfiguration : IEntityTypeConfiguration<UnitAlias>
{
    public void Configure(EntityTypeBuilder<UnitAlias> builder)
    {
        builder.ToTable("unit_aliases");

        builder.Property(alias => alias.UnitOfMeasureId).IsRequired();
        builder.Property(alias => alias.Alias).HasMaxLength(ProcurementText.MaxAlias).IsRequired();
        builder.Property(alias => alias.NormalizedAlias).HasMaxLength(ProcurementText.MaxAlias).IsRequired();

        builder.HasOne<UnitOfMeasure>()
            .WithMany()
            .HasForeignKey(alias => new { alias.UnitOfMeasureId, alias.CompanyId })
            .HasPrincipalKey(unit => new { unit.Id, unit.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(alias => new { alias.UnitOfMeasureId, alias.NormalizedAlias })
            .IsUnique()
            .HasDatabaseName("ux_unit_aliases_unit_alias")
            .HasFilter("is_deleted = false");

        // What a customer's document is matched against.
        builder.HasIndex(alias => new { alias.CompanyId, alias.NormalizedAlias }).HasDatabaseName("ix_unit_aliases_company_alias");
    }
}

internal sealed class ProductGroupConfiguration : IEntityTypeConfiguration<ProductGroup>
{
    public void Configure(EntityTypeBuilder<ProductGroup> builder)
    {
        // Only a main group sits under nothing. That a sub group sits under a main group and a product group under a sub group is another row's fact, so the handlers judge it.
        builder.ToTable(
            "product_groups",
            table =>
            {
                table.HasCheckConstraint("ck_product_groups_level", "\"level\" IN ('Main', 'Sub', 'Product')");
                table.HasCheckConstraint("ck_product_groups_parent", "(\"level\" = 'Main') = (parent_id IS NULL)");
            });

        builder.Property(group => group.Level).HasConversion<string>().HasMaxLength(8).IsRequired();
        builder.Property(group => group.Number).HasMaxLength(ProductGroup.MaxNumber).IsRequired();
        builder.Property(group => group.NormalizedNumber).HasMaxLength(ProductGroup.MaxNumber).IsRequired();
        builder.Property(group => group.Description).HasMaxLength(ProductGroup.MaxDescription).IsRequired();
        builder.Property(group => group.IsActive).IsRequired();

        builder.HasAlternateKey(group => new { group.Id, group.CompanyId });

        // The group a group sits under is one of the same company.
        builder.HasOne<ProductGroup>()
            .WithMany()
            .HasForeignKey(group => new { group.ParentId, group.CompanyId })
            .HasPrincipalKey(group => new { group.Id, group.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // A number is one group of the company, whatever its kind, among the live ones.
        builder.HasIndex(group => new { group.CompanyId, group.NormalizedNumber })
            .IsUnique()
            .HasDatabaseName("ux_product_groups_company_number")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class ManufacturerConfiguration : IEntityTypeConfiguration<Manufacturer>
{
    public void Configure(EntityTypeBuilder<Manufacturer> builder)
    {
        builder.ToTable("manufacturers");

        builder.Property(manufacturer => manufacturer.Code).HasMaxLength(OrgText.MaxCode);
        builder.Property(manufacturer => manufacturer.NormalizedCode).HasMaxLength(OrgText.MaxCode);
        builder.Property(manufacturer => manufacturer.Name).HasMaxLength(Manufacturer.MaxName).IsRequired();
        builder.Property(manufacturer => manufacturer.NormalizedName).HasMaxLength(Manufacturer.MaxName).IsRequired();
        builder.Property(manufacturer => manufacturer.CountryCode).HasMaxLength(OrgText.CountryCodeLength);
        builder.Property(manufacturer => manufacturer.EmirateCode).HasMaxLength(Emirate.MaxCode);
        builder.Property(manufacturer => manufacturer.IsActive).IsRequired();
        builder.Property(manufacturer => manufacturer.Revision).IsRequired();

        builder.HasAlternateKey(manufacturer => new { manufacturer.Id, manufacturer.CompanyId });

        // A manufacturer that has an ID is told from another of the same name by it, so a name is unique only among those that have none. (That a name may be shared only when both have an ID is
        // a fact about two rows; the handlers judge it, aliases included.)
        builder.HasIndex(manufacturer => new { manufacturer.CompanyId, manufacturer.NormalizedName })
            .IsUnique()
            .HasDatabaseName("ux_manufacturers_company_name")
            .HasFilter("is_deleted = false AND normalized_code IS NULL");

        builder.HasIndex(manufacturer => new { manufacturer.CompanyId, manufacturer.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_manufacturers_company_code")
            .HasFilter("is_deleted = false AND normalized_code IS NOT NULL");

        // What a name is looked up by (a second index over the same columns, so it has a name of its own).
        builder.HasIndex(manufacturer => new { manufacturer.CompanyId, manufacturer.NormalizedName }, "ix_manufacturers_company_name_lookup");
    }
}

internal sealed class ManufacturerAliasConfiguration : IEntityTypeConfiguration<ManufacturerAlias>
{
    public void Configure(EntityTypeBuilder<ManufacturerAlias> builder)
    {
        builder.ToTable("manufacturer_aliases");

        builder.Property(alias => alias.ManufacturerId).IsRequired();
        builder.Property(alias => alias.Alias).HasMaxLength(ProcurementText.MaxAlias).IsRequired();
        builder.Property(alias => alias.NormalizedAlias).HasMaxLength(ProcurementText.MaxAlias).IsRequired();

        builder.HasOne<Manufacturer>()
            .WithMany()
            .HasForeignKey(alias => new { alias.ManufacturerId, alias.CompanyId })
            .HasPrincipalKey(manufacturer => new { manufacturer.Id, manufacturer.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(alias => new { alias.ManufacturerId, alias.NormalizedAlias })
            .IsUnique()
            .HasDatabaseName("ux_manufacturer_aliases_manufacturer_alias")
            .HasFilter("is_deleted = false");

        builder.HasIndex(alias => new { alias.CompanyId, alias.NormalizedAlias }).HasDatabaseName("ix_manufacturer_aliases_company_alias");
    }
}

internal sealed class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> builder)
    {
        builder.ToTable("items");

        builder.Property(item => item.Code).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(item => item.NormalizedCode).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(item => item.ProductGroupCode).HasMaxLength(Item.MaxProductGroupCode);
        builder.Property(item => item.AdnocMaterialNumber).HasMaxLength(Item.MaxAdnocMaterialNumber);
        builder.Property(item => item.Name).HasMaxLength(Item.MaxName).IsRequired();
        builder.Property(item => item.Specification).HasMaxLength(Item.MaxSpecification);
        builder.Property(item => item.IsActive).IsRequired();
        builder.Property(item => item.Revision).IsRequired();

        builder.HasAlternateKey(item => new { item.Id, item.CompanyId });

        // The group an item is listed under is one of the same company. That it is a main group or a sub group is a fact about another row, so the handlers judge it.
        builder.HasOne<ProductGroup>()
            .WithMany()
            .HasForeignKey(item => new { item.ProductGroupId, item.CompanyId })
            .HasPrincipalKey(group => new { group.Id, group.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<UnitOfMeasure>()
            .WithMany()
            .HasForeignKey(item => new { item.UnitId, item.CompanyId })
            .HasPrincipalKey(unit => new { unit.Id, unit.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // The item ID is unique within the company, so a person never meets two items with one ID.
        builder.HasIndex(item => new { item.CompanyId, item.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_items_company_code")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class ItemCustomerCodeConfiguration : IEntityTypeConfiguration<ItemCustomerCode>
{
    public void Configure(EntityTypeBuilder<ItemCustomerCode> builder)
    {
        builder.ToTable("item_customer_codes");

        builder.Property(code => code.ItemId).IsRequired();
        builder.Property(code => code.CustomerId).IsRequired();
        builder.Property(code => code.MaterialNumber).HasMaxLength(ItemCustomerCode.MaxMaterialNumber).IsRequired();
        builder.Property(code => code.NormalizedMaterialNumber).HasMaxLength(ItemCustomerCode.MaxMaterialNumber).IsRequired();

        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(code => new { code.ItemId, code.CompanyId })
            .HasPrincipalKey(item => new { item.Id, item.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(code => new { code.CustomerId, code.CompanyId })
            .HasPrincipalKey(customer => new { customer.Id, customer.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(code => new { code.ItemId, code.CustomerId, code.NormalizedMaterialNumber })
            .IsUnique()
            .HasDatabaseName("ux_item_customer_codes_item_customer_number")
            .HasFilter("is_deleted = false");

        // What a customer's RFQ line is matched against.
        builder.HasIndex(code => new { code.CompanyId, code.CustomerId, code.NormalizedMaterialNumber }).HasDatabaseName("ix_item_customer_codes_customer_number");
    }
}

internal sealed class ItemSupplierConfiguration : IEntityTypeConfiguration<ItemSupplier>
{
    public void Configure(EntityTypeBuilder<ItemSupplier> builder)
    {
        builder.ToTable("item_suppliers");

        builder.Property(link => link.ItemId).IsRequired();
        builder.Property(link => link.SupplierId).IsRequired();

        builder.HasAlternateKey(link => new { link.Id, link.CompanyId });

        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(link => new { link.ItemId, link.CompanyId })
            .HasPrincipalKey(item => new { item.Id, item.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(link => new { link.SupplierId, link.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(link => new { link.ItemId, link.SupplierId })
            .IsUnique()
            .HasDatabaseName("ux_item_suppliers_item_supplier")
            .HasFilter("is_deleted = false");

        builder.HasIndex(link => link.SupplierId).HasDatabaseName("ix_item_suppliers_supplier");
    }
}

internal sealed class ItemManufacturerConfiguration : IEntityTypeConfiguration<ItemManufacturer>
{
    public void Configure(EntityTypeBuilder<ItemManufacturer> builder)
    {
        builder.ToTable("item_manufacturers");

        builder.Property(link => link.ItemId).IsRequired();
        builder.Property(link => link.ManufacturerId).IsRequired();
        builder.Property(link => link.PartNumber).HasMaxLength(ItemManufacturer.MaxNumber);
        builder.Property(link => link.ModelNumber).HasMaxLength(ItemManufacturer.MaxNumber);
        builder.Property(link => link.SerialNumber).HasMaxLength(ItemManufacturer.MaxNumber);
        builder.Property(link => link.DrawingNumber).HasMaxLength(ItemManufacturer.MaxNumber);
        builder.Property(link => link.PositionNumber).HasMaxLength(ItemManufacturer.MaxNumber);
        builder.Property(link => link.TagNumber).HasMaxLength(ItemManufacturer.MaxNumber);
        builder.Property(link => link.AssemblyNumber).HasMaxLength(ItemManufacturer.MaxNumber);

        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(link => new { link.ItemId, link.CompanyId })
            .HasPrincipalKey(item => new { item.Id, item.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Manufacturer>()
            .WithMany()
            .HasForeignKey(link => new { link.ManufacturerId, link.CompanyId })
            .HasPrincipalKey(manufacturer => new { manufacturer.Id, manufacturer.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(link => new { link.ItemId, link.ManufacturerId })
            .IsUnique()
            .HasDatabaseName("ux_item_manufacturers_item_manufacturer")
            .HasFilter("is_deleted = false");

        builder.HasIndex(link => link.ManufacturerId).HasDatabaseName("ix_item_manufacturers_manufacturer");
    }
}

internal sealed class SupplierManufacturerConfiguration : IEntityTypeConfiguration<SupplierManufacturer>
{
    public void Configure(EntityTypeBuilder<SupplierManufacturer> builder)
    {
        builder.ToTable("supplier_manufacturers");

        builder.Property(link => link.SupplierId).IsRequired();
        builder.Property(link => link.ManufacturerId).IsRequired();

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(link => new { link.SupplierId, link.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Manufacturer>()
            .WithMany()
            .HasForeignKey(link => new { link.ManufacturerId, link.CompanyId })
            .HasPrincipalKey(manufacturer => new { manufacturer.Id, manufacturer.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(link => new { link.SupplierId, link.ManufacturerId })
            .IsUnique()
            .HasDatabaseName("ux_supplier_manufacturers_supplier_manufacturer")
            .HasFilter("is_deleted = false");

        builder.HasIndex(link => link.ManufacturerId).HasDatabaseName("ix_supplier_manufacturers_manufacturer");
    }
}

internal sealed class SupplierProductGroupConfiguration : IEntityTypeConfiguration<SupplierProductGroup>
{
    public void Configure(EntityTypeBuilder<SupplierProductGroup> builder)
    {
        builder.ToTable("supplier_product_groups");

        builder.Property(link => link.SupplierId).IsRequired();
        builder.Property(link => link.ProductGroupId).IsRequired();

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(link => new { link.SupplierId, link.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductGroup>()
            .WithMany()
            .HasForeignKey(link => new { link.ProductGroupId, link.CompanyId })
            .HasPrincipalKey(group => new { group.Id, group.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(link => new { link.SupplierId, link.ProductGroupId })
            .IsUnique()
            .HasDatabaseName("ux_supplier_product_groups_supplier_group")
            .HasFilter("is_deleted = false");

        builder.HasIndex(link => link.ProductGroupId).HasDatabaseName("ix_supplier_product_groups_group");
    }
}

internal sealed class ItemSupplierApprovalConfiguration : IEntityTypeConfiguration<ItemSupplierApproval>
{
    public void Configure(EntityTypeBuilder<ItemSupplierApproval> builder)
    {
        builder.ToTable("item_supplier_approvals");

        builder.Property(approval => approval.ItemSupplierId).IsRequired();
        builder.Property(approval => approval.Remarks).HasMaxLength(ItemSupplierApproval.MaxRemarks);

        builder.HasOne<ItemSupplier>()
            .WithMany()
            .HasForeignKey(approval => new { approval.ItemSupplierId, approval.CompanyId })
            .HasPrincipalKey(link => new { link.Id, link.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // No manufacturer is local manufacture: the foreign key is not checked while one of its columns is null.
        builder.HasOne<Manufacturer>()
            .WithMany()
            .HasForeignKey(approval => new { approval.ManufacturerId, approval.CompanyId })
            .HasPrincipalKey(manufacturer => new { manufacturer.Id, manufacturer.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // A manufacturer is named once for a supplier on an item, and local manufacture once.
        builder.HasIndex(approval => new { approval.ItemSupplierId, approval.ManufacturerId })
            .IsUnique()
            .HasDatabaseName("ux_item_supplier_approvals_link_manufacturer")
            .HasFilter("is_deleted = false AND manufacturer_id IS NOT NULL");

        builder.HasIndex(approval => approval.ItemSupplierId)
            .IsUnique()
            .HasDatabaseName("ux_item_supplier_approvals_link_local")
            .HasFilter("is_deleted = false AND manufacturer_id IS NULL");

        builder.HasIndex(approval => approval.ManufacturerId).HasDatabaseName("ix_item_supplier_approvals_manufacturer");
    }
}
