using System.Reflection;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Procurement;

public sealed class ProcurementDomainTests
{
    // ---- the text everything is matched by -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("  Pieces  ", "Pieces")]
    [InlineData("Relief\t valve\n  RLV36", "Relief valve RLV36")]
    [InlineData("EA", "EA")]
    public void Text_is_tidied_to_one_space_between_words_and_none_around_it(string typed, string tidy) => ProcurementText.Tidy(typed).ShouldBe(tidy);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \t ")]
    public void Blank_text_is_nothing(string? typed)
    {
        ProcurementText.Tidy(typed).ShouldBeNull();
        ProcurementText.TidyRequired(typed).ShouldBe(string.Empty);
        ProcurementText.Normalize(typed).ShouldBe(string.Empty);
    }

    [Fact]
    public void Texts_that_differ_only_in_case_or_spacing_normalize_to_one_form()
    {
        ProcurementText.Normalize(" Pieces ").ShouldBe(ProcurementText.Normalize("PIECES"));
        ProcurementText.Normalize("Expo   Technologies Ltd").ShouldBe(ProcurementText.Normalize("expo technologies ltd"));
        ProcurementText.Normalize("0029019327 -COMEM").ShouldBe("0029019327 -COMEM");
    }

    [Fact]
    public void Other_names_are_tidied_without_blanks_and_without_repeats()
    {
        ProcurementText.TidyAliases([" Pieces ", "PCS", "pieces", "", null, "  ", "Each  one"]).ShouldBe(["Pieces", "PCS", "Each one"]);
        ProcurementText.TidyAliases(null).ShouldBeEmpty();
    }

    // ---- unit of measure -------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("EA", true)]
    [InlineData("m2", true)]
    [InlineData("KG-1", true)]
    [InlineData("0123456789", true)]
    [InlineData("01234567890", false)]
    [InlineData("", false)]
    [InlineData("E A", false)]
    [InlineData("E.A", false)]
    public void A_unit_code_is_up_to_ten_letters_digits_hyphens_or_underscores(string code, bool valid) => UnitOfMeasure.IsCode(code).ShouldBe(valid);

    [Fact]
    public void A_unit_keeps_its_code_as_typed_and_looks_it_up_in_capitals()
    {
        var unit = UnitOfMeasure.Create(" ea ", "  Each ");

        unit.Code.ShouldBe("ea");
        unit.NormalizedCode.ShouldBe("EA");
        unit.Name.ShouldBe("Each");
        unit.NormalizedName.ShouldBe("EACH");
        unit.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void A_unit_without_a_proper_code_or_name_is_refused()
    {
        Should.Throw<DomainException>(() => UnitOfMeasure.Create("E A", "Each")).Code.ShouldBe("unit_of_measure.invalid_code");
        Should.Throw<DomainException>(() => UnitOfMeasure.Create("EA", "  ")).Code.ShouldBe("unit_of_measure.invalid_name");
        Should.Throw<DomainException>(() => UnitOfMeasure.Create("EA", new string('x', UnitOfMeasure.MaxName + 1))).Code.ShouldBe("unit_of_measure.invalid_name");
    }

    [Fact]
    public void A_change_of_a_units_other_names_moves_its_revision_and_is_logged_as_an_update()
    {
        var unit = UnitOfMeasure.Create("EA", "Each");

        unit.RecordRelatedChange("Updated the other names of Unit of measure 'Each'", new { aliases = new[] { "PCS" } }, new { aliases = new[] { "PCS", "Pieces" } });

        unit.Revision.ShouldBe(1);
        var raised = unit.TakeRaisedActivities().ShouldHaveSingleItem();
        raised.ActivityType.ShouldBe(ActivityNames.Update);
    }

    // ---- switching on and off --------------------------------------------------------------------------------------------------

    [Fact]
    public void Switching_an_entry_off_and_on_is_logged_once_each_and_only_when_it_changes_something()
    {
        var group = ProductGroup.Create(ProductGroupLevel.Main, "12", "Relief valve", null);

        group.Activate().ShouldBeFalse("it is on already");
        group.TakeRaisedActivities().ShouldBeEmpty();

        group.Deactivate().ShouldBeTrue();
        group.IsActive.ShouldBeFalse();
        group.TakeRaisedActivities().ShouldHaveSingleItem().ActivityType.ShouldBe(ActivityNames.ChangeStatus);

        group.Deactivate().ShouldBeFalse("it is off already");
        group.Activate().ShouldBeTrue();
        group.TakeRaisedActivities().ShouldHaveSingleItem().Description.ShouldBe("Activated Main group '12 Relief valve'");
    }

    [Fact]
    public void A_manufacturer_is_named_by_its_id_and_its_name_and_by_its_name_alone_when_it_has_no_id()
    {
        ManufacturerLabel.Of("29010420", "COMEM S.p.A.").ShouldBe("29010420 · COMEM S.p.A.");
        ManufacturerLabel.Of(null, "COMEM").ShouldBe("COMEM");
        ManufacturerLabel.Of("", "COMEM").ShouldBe("COMEM");
    }

    [Fact]
    public void Another_name_of_a_manufacturer_names_the_supplier_it_is_the_manufacturer_of_and_is_kept_tidied_and_in_capitals()
    {
        var supplier = Supplier.Create(new SupplierProfile("SED-V921", "COMEM S.p.A.", new DateOnly(2026, 3, 1), CountryCode: "IT"));
        typeof(Supplier).GetProperty(nameof(Supplier.Id))!.GetSetMethod(nonPublic: true)!.Invoke(supplier, [41L]);

        var alias = ManufacturerAlias.Create(supplier, "  Comem   Spa ");

        alias.ManufacturerId.ShouldBe(41);
        alias.Alias.ShouldBe("Comem Spa");
        alias.NormalizedAlias.ShouldBe("COMEM SPA");
        typeof(ManufacturerAlias).IsDefined(typeof(NotAuditedAttribute), inherit: false).ShouldBeTrue("changes are logged as changes of the supplier");
    }

    [Fact]
    public void What_a_supplier_is_approved_for_is_a_manufacturer_or_local_manufacture_with_tidy_remarks()
    {
        var named = ItemSupplierApproval.Create(7, 11, "  Migrated  ");
        named.ItemSupplierId.ShouldBe(7);
        named.ManufacturerId.ShouldBe(11);
        named.IsLocal.ShouldBeFalse();
        named.Remarks.ShouldBe("Migrated");

        var local = ItemSupplierApproval.Create(7, null, "   ");
        local.IsLocal.ShouldBeTrue();
        local.Remarks.ShouldBeNull();

        named.SetRemarks(new string('x', ItemSupplierApproval.MaxRemarks));
        named.Remarks!.Length.ShouldBe(ItemSupplierApproval.MaxRemarks);
        Should.Throw<DomainException>(() => named.SetRemarks(new string('x', ItemSupplierApproval.MaxRemarks + 1))).Code.ShouldBe("item.invalid_approval_remarks");
    }

    [Fact]
    public void Links_made_from_ids_alone_name_no_company_so_that_the_platform_stamps_it()
    {
        var itemLink = ItemSupplier.Link(3, 4);
        (itemLink.ItemId, itemLink.SupplierId, itemLink.CompanyId).ShouldBe((3L, 4L, 0L));
        var supplierLink = SupplierManufacturer.Link(4, 5);
        (supplierLink.SupplierId, supplierLink.ManufacturerId, supplierLink.CompanyId).ShouldBe((4L, 5L, 0L));
        var itemMaker = ItemManufacturer.Link(3, 5);
        (itemMaker.ItemId, itemMaker.ManufacturerId, itemMaker.CompanyId).ShouldBe((3L, 5L, 0L));
        var supplierGroup = SupplierProductGroup.Link(4, 12);
        (supplierGroup.SupplierId, supplierGroup.ProductGroupId, supplierGroup.CompanyId).ShouldBe((4L, 12L, 0L));
    }

    // ---- item ------------------------------------------------------------------------------------------------------------------

    private static ItemProfile Profile(string code = "ITM-0001", string name = "Breather, OLTC, silica gel") =>
        new(code, name, "  FILTER MEDIA: SILICA GEL\nMATERIAL: ALUMINIUM ALLOY ", ProductGroupId: 7, UnitId: 3);

    [Fact]
    public void An_item_keeps_what_is_typed_tidied_and_its_id_is_looked_up_in_capitals()
    {
        var item = Item.Create(Profile("itm-0001"));

        item.Code.ShouldBe("itm-0001");
        item.NormalizedCode.ShouldBe("ITM-0001");
        item.Name.ShouldBe("Breather, OLTC, silica gel");
        item.Specification.ShouldBe("FILTER MEDIA: SILICA GEL\nMATERIAL: ALUMINIUM ALLOY", "the specification keeps its own lines");
        item.ProductGroupId.ShouldBe(7);
        item.UnitId.ShouldBe(3);
        item.IsActive.ShouldBeTrue();
        item.AuditLabel.ShouldBe("Breather, OLTC, silica gel");
    }

    [Fact]
    public void An_item_needs_neither_product_group_nor_unit()
    {
        var item = Item.Create(new ItemProfile("ITM-0002", "Gasket"));

        item.ProductGroupId.ShouldBeNull();
        item.UnitId.ShouldBeNull();
        item.Specification.ShouldBeNull();
    }

    [Theory]
    [InlineData("", "Gasket", "item.invalid_code")]
    [InlineData("ITM 1", "Gasket", "item.invalid_code")]
    [InlineData("ITM-1", "   ", "item.invalid_name")]
    public void An_item_without_a_proper_id_or_name_is_refused(string code, string name, string refusal) =>
        Should.Throw<DomainException>(() => Item.Create(new ItemProfile(code, name))).Code.ShouldBe(refusal);

    [Fact]
    public void An_item_refuses_what_is_too_long()
    {
        Should.Throw<DomainException>(() => Item.Create(new ItemProfile("ITM-1", new string('x', Item.MaxName + 1)))).Code.ShouldBe("item.invalid_name");
        Should.Throw<DomainException>(() => Item.Create(new ItemProfile("ITM-1", "Gasket", Specification: new string('x', Item.MaxSpecification + 1)))).Code.ShouldBe("item.invalid_specification");
        var item = Item.Create(new ItemProfile("ITM-1", "Gasket"));
        Should.Throw<DomainException>(() => ItemManufacturer.Create(item, 5, new ItemNumbers(PartNumber: new string('x', ItemNumbers.Max + 1)))).Code.ShouldBe("item.invalid_manufacturer_number");
        ItemManufacturer.Create(item, 5, new ItemNumbers(PartNumber: new string('x', ItemNumbers.Max))).PartNumber!.Length.ShouldBe(ItemNumbers.Max);
        Item.Create(new ItemProfile("ITM-1", new string('x', Item.MaxName), Specification: new string('x', Item.MaxSpecification))).Specification!.Length.ShouldBe(Item.MaxSpecification);
    }

    [Fact]
    public void A_manufacturer_of_an_item_has_numbers_of_its_own_that_are_tidied_and_may_be_empty_or_changed()
    {
        var item = Item.Create(Profile());

        var made = ItemManufacturer.Create(item, 5, new ItemNumbers(" EC2DA ", "M  1", "S-9", "D-3", "P-2", "T-101A", " A-7 "));
        made.Numbers.ShouldBe(new ItemNumbers("EC2DA", "M 1", "S-9", "D-3", "P-2", "T-101A", "A-7"), "each tidied, none confused with another");
        made.PartNumber.ShouldBe("EC2DA");
        made.AssemblyNumber.ShouldBe("A-7");
        ItemManufacturer.Create(item, 6).Numbers.IsEmpty.ShouldBeTrue();
        ItemManufacturer.Create(item, 6, new ItemNumbers("   ", " ", null, "", "\t", null, " ")).Numbers.ShouldBe(ItemNumbers.None, "a blank number is none");
        ItemManufacturer.Link(3, 5).Numbers.IsEmpty.ShouldBeTrue("a link made from ids alone has none");

        made.SetNumbers(new ItemNumbers("EC5DA", TagNumber: "T-2"));
        made.Numbers.ShouldBe(new ItemNumbers("EC5DA", TagNumber: "T-2"), "the numbers are set together: those not given are cleared");
        made.SetNumbers(ItemNumbers.None);
        made.Numbers.IsEmpty.ShouldBeTrue();
    }

    [Theory]
    [InlineData("part")]
    [InlineData("model")]
    [InlineData("serial")]
    [InlineData("drawing")]
    [InlineData("position")]
    [InlineData("tag")]
    [InlineData("assembly")]
    public void Each_number_of_a_manufacturer_has_the_same_limit(string which)
    {
        var item = Item.Create(Profile());
        ItemNumbers With(string value) => which switch
        {
            "part" => new ItemNumbers(PartNumber: value),
            "model" => new ItemNumbers(ModelNumber: value),
            "serial" => new ItemNumbers(SerialNumber: value),
            "drawing" => new ItemNumbers(DrawingNumber: value),
            "position" => new ItemNumbers(PositionNumber: value),
            "tag" => new ItemNumbers(TagNumber: value),
            _ => new ItemNumbers(AssemblyNumber: value),
        };

        ItemManufacturer.Create(item, 5, With(new string('x', ItemNumbers.Max))).Numbers.Describe().Length.ShouldBe(which.Length + 1 + ItemNumbers.Max);
        Should.Throw<DomainException>(() => ItemManufacturer.Create(item, 5, With(new string('x', ItemNumbers.Max + 1)))).Code.ShouldBe("item.invalid_manufacturer_number");

        var made = ItemManufacturer.Create(item, 5);
        Should.Throw<DomainException>(() => made.SetNumbers(With(new string('x', ItemNumbers.Max + 1)))).Code.ShouldBe("item.invalid_manufacturer_number");
        made.Numbers.IsEmpty.ShouldBeTrue("a refused change changes nothing");
    }

    [Fact]
    public void The_numbers_of_a_manufacturer_are_worded_for_the_log_by_what_they_are_and_only_those_that_are_given()
    {
        new ItemNumbers("EC2DA", "M-1", "S-1", "D-1", "P-1", "T-1", "A-1").Describe().ShouldBe("part EC2DA; model M-1; serial S-1; drawing D-1; position P-1; tag T-1; assembly A-1");
        new ItemNumbers(PartNumber: "EC2DA").Describe().ShouldBe("part EC2DA");
        new ItemNumbers(null, "M-1", TagNumber: "T-1").Describe().ShouldBe("model M-1; tag T-1");
        ItemNumbers.None.Describe().ShouldBeEmpty();
        new ItemNumbers(" ", "").IsEmpty.ShouldBeTrue();
        new ItemNumbers(SerialNumber: "S").IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public void A_change_of_an_items_customer_numbers_or_suppliers_moves_its_revision_and_is_logged_as_an_update()
    {
        var item = Item.Create(Profile());

        item.RecordRelatedChange("Updated the suppliers of Item 'Breather'", new { suppliers = new[] { "SED-S001" } }, new { suppliers = new[] { "SED-S001", "SED-S002" } });
        item.RecordRelatedChange("Updated the customer part numbers of Item 'Breather'", null, null);

        item.Revision.ShouldBe(2);
        item.TakeRaisedActivities().Select(raised => raised.ActivityType).ShouldBe([ActivityNames.Update, ActivityNames.Update]);
    }

    [Fact]
    public void The_masters_are_logged_under_procurement_basic_and_their_helper_columns_stay_out_of_the_log()
    {
        foreach (var type in new[] { typeof(Item), typeof(UnitOfMeasure), typeof(ProductGroup) })
        {
            var scope = type.GetCustomAttribute<ActivityScopeAttribute>().ShouldNotBeNull(type.Name);
            scope.Module.ShouldBe("Procurement");
            scope.Section.ShouldBe("Basic");
        }

        foreach (var (type, property) in new[] { (typeof(Item), "NormalizedCode"), (typeof(Item), "Revision"), (typeof(UnitOfMeasure), "NormalizedCode"), (typeof(UnitOfMeasure), "NormalizedName"), (typeof(ProductGroup), "NormalizedNumber"), (typeof(Supplier), "NormalizedName") })
        {
            type.GetProperty(property)!.IsDefined(typeof(OperationalDataAttribute), inherit: true).ShouldBeTrue($"{type.Name}.{property}");
        }

        // What belongs to a master is logged through it, never row by row.
        foreach (var child in new[] { typeof(UnitAlias), typeof(ManufacturerAlias), typeof(ItemCustomerCode), typeof(ItemSupplier), typeof(ItemSupplierApproval), typeof(ItemManufacturer), typeof(SupplierManufacturer), typeof(SupplierProductGroup) })
        {
            child.IsDefined(typeof(NotAuditedAttribute), inherit: false).ShouldBeTrue(child.Name);
        }
    }

    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "ITM-0009" }, "ITM-0010")]
    [InlineData(new[] { "ITM-00012", "ITM-00009" }, "ITM-00013")]
    [InlineData(new[] { "100", "ITM-7" }, "ITM-8")]
    public void The_next_item_id_follows_the_pattern_in_use(string[] used, string? next) => RecordCodes.Next(used).ShouldBe(next);

    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "SED-V921", "SED-V922", "91000020", "91092547" }, "SED-V923")]
    [InlineData(new[] { "SED-V001", "91092547" }, "SED-V002")]
    [InlineData(new[] { "ITM-00001", "ITM-00009", "122010", "900085" }, "ITM-00010")]
    [InlineData(new[] { "122010", "900085" }, "900086")]
    [InlineData(new[] { "ABC" }, null)]
    public void The_next_own_id_follows_the_companys_own_pattern_and_not_the_numbers_a_list_brought(string[] used, string? next) => RecordCodes.NextOwn(used).ShouldBe(next);

    // ---- which suppliers an item is asked of -----------------------------------------------------------------------------------

    [Fact]
    public void The_suppliers_named_on_the_item_win_over_those_of_its_manufacturer_and_groups()
    {
        var supply = SupplierResolution.Resolve(ownManufacturers: [], own: [9, 4], viaManufacturer: [1, 2], viaSubGroup: [3], viaMainGroup: [5]);

        supply.Basis.ShouldBe(SupplyBasis.Item);
        supply.SupplierIds.ShouldBe([4, 9]);
        supply.ManufacturerIds.ShouldBeEmpty();
    }

    [Fact]
    public void An_item_that_names_none_is_asked_of_the_suppliers_that_deal_in_its_manufacturers()
    {
        var supply = SupplierResolution.Resolve(ownManufacturers: [], own: [], viaManufacturer: [2, 1, 2], viaSubGroup: [3], viaMainGroup: [5]);

        supply.Basis.ShouldBe(SupplyBasis.Manufacturer);
        supply.SupplierIds.ShouldBe([1, 2], "each once, in order");
        supply.ManufacturerIds.ShouldBeEmpty();
    }

    [Fact]
    public void The_items_own_manufacturers_that_can_be_asked_are_always_asked_beside_the_suppliers_it_names()
    {
        var supply = SupplierResolution.Resolve(ownManufacturers: [7, 3], own: [9, 4], viaManufacturer: [1, 2], viaSubGroup: [8], viaMainGroup: [5]);

        supply.Basis.ShouldBe(SupplyBasis.Item, "the suppliers it names are the level that was found");
        supply.SupplierIds.ShouldBe([3, 4, 7, 9]);
        supply.ManufacturerIds.ShouldBe([3, 7]);
    }

    [Fact]
    public void The_items_own_manufacturers_are_asked_beside_the_dealers_when_it_names_no_supplier()
    {
        var supply = SupplierResolution.Resolve(ownManufacturers: [7], own: [], viaManufacturer: [2, 1], viaSubGroup: [8], viaMainGroup: [5]);

        supply.Basis.ShouldBe(SupplyBasis.Manufacturer);
        supply.SupplierIds.ShouldBe([1, 2, 7]);
        supply.ManufacturerIds.ShouldBe([7]);
    }

    [Fact]
    public void A_manufacturer_that_is_also_named_or_also_a_dealer_is_asked_once_and_is_still_one_of_the_items_manufacturers()
    {
        var named = SupplierResolution.Resolve(ownManufacturers: [4], own: [4, 9], viaManufacturer: [], viaSubGroup: [], viaMainGroup: []);
        named.SupplierIds.ShouldBe([4, 9]);
        named.ManufacturerIds.ShouldBe([4]);

        var dealer = SupplierResolution.Resolve(ownManufacturers: [2, 7], own: [], viaManufacturer: [2], viaSubGroup: [], viaMainGroup: []);
        dealer.Basis.ShouldBe(SupplyBasis.Manufacturer);
        dealer.SupplierIds.ShouldBe([2, 7]);
        dealer.ManufacturerIds.ShouldBe([2, 7]);
    }

    [Fact]
    public void An_item_nobody_deals_for_is_asked_of_its_own_manufacturers_alone_and_never_of_its_groups()
    {
        var supply = SupplierResolution.Resolve(ownManufacturers: [7, 3, 7], own: [], viaManufacturer: [], viaSubGroup: [8], viaMainGroup: [5]);

        supply.Basis.ShouldBe(SupplyBasis.ManufacturerSelf);
        supply.SupplierIds.ShouldBe([3, 7]);
        supply.ManufacturerIds.ShouldBe([3, 7]);
    }

    [Fact]
    public void An_item_whose_manufacturers_cannot_be_asked_is_asked_of_the_suppliers_of_its_sub_group()
    {
        var supply = SupplierResolution.Resolve(ownManufacturers: [], own: [], viaManufacturer: [], viaSubGroup: [3, 8], viaMainGroup: [5]);

        supply.Basis.ShouldBe(SupplyBasis.SubGroup);
        supply.SupplierIds.ShouldBe([3, 8]);
        supply.ManufacturerIds.ShouldBeEmpty();
    }

    [Fact]
    public void An_item_whose_sub_group_has_none_is_asked_of_the_suppliers_of_its_main_group()
    {
        var supply = SupplierResolution.Resolve(ownManufacturers: [], own: [], viaManufacturer: [], viaSubGroup: [], viaMainGroup: [8, 5]);

        supply.Basis.ShouldBe(SupplyBasis.MainGroup);
        supply.SupplierIds.ShouldBe([5, 8]);
    }

    [Fact]
    public void An_item_nobody_is_found_for_is_asked_of_nobody_and_says_so()
    {
        var supply = SupplierResolution.Resolve([], [], [], [], []);

        supply.Basis.ShouldBeNull();
        supply.SupplierIds.ShouldBeEmpty();
        supply.ManufacturerIds.ShouldBeEmpty();
        supply.ShouldBe(ResolvedSupply.None);
    }

    [Fact]
    public void A_missing_level_is_refused_loudly()
    {
        Should.Throw<ArgumentNullException>(() => SupplierResolution.Resolve(null!, [], [], [], []));
        Should.Throw<ArgumentNullException>(() => SupplierResolution.Resolve([], [], [], [], null!));
    }

    // ---- the normalized name of a supplier ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("COMEM S.p.A.", "COMEM S.P.A.")]
    [InlineData("  Expo \t Technologies\n Ltd ", "EXPO TECHNOLOGIES LTD")]
    [InlineData("Société Générale", "SOCIÉTÉ GÉNÉRALE")]
    public void A_supplier_keeps_its_name_normalized_the_way_a_manufacturer_is_looked_up_by_it(string typed, string normalized)
    {
        var supplier = Supplier.Create(new SupplierProfile("SED-V921", typed, new DateOnly(2026, 3, 1)));

        supplier.NormalizedName.ShouldBe(normalized);
        supplier.NormalizedName.ShouldBe(ProcurementText.Normalize(typed));

        supplier.Update(new SupplierProfile("SED-V921", "Other name", new DateOnly(2026, 3, 1)));
        supplier.NormalizedName.ShouldBe("OTHER NAME", "it follows the name whenever the name changes");
    }
}
