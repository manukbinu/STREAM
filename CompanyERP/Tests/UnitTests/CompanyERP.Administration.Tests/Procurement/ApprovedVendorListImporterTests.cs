using System.Diagnostics;
using System.Globalization;
using CompanyERP.Administration.Domain.Countries;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Administration.Domain.Procurement.Reading;

namespace CompanyERP.Administration.Tests.Procurement;

/// <summary>
/// What loading a customer's approved vendor list does, row by row, against what the company has: a vendor, a manufacturer and an item are found by their numbers; one the company has is used as
/// it is, one it has not is added; nothing is ever changed. Made-up vendors, manufacturers and items only; the sheets are read by the real reader.
/// </summary>
public sealed class ApprovedVendorListImporterTests
{
    private static readonly string[] Header =
        ["Product Group Number", "Product Group Description", "Vendor Number", "Vendor Name", "Manufacture Number", "Manufacture name", "Manufacture Country", "Remarks"];

    private static string[] Line(
        string item = "160508",
        string description = "PIPES - CS",
        string vendor = "91000020",
        string vendorName = "ACME VALVES LLC",
        string manufacturer = "29010420",
        string manufacturerName = "NORTHWIND FLOW",
        string country = "Germany",
        string remarks = "") => [item, description, vendor, vendorName, manufacturer, manufacturerName, country, remarks];

    private static string[] LocalLine(string item = "160508", string vendor = "91000020", string remarks = "") =>
        Line(item: item, vendor: vendor, manufacturer: "0", manufacturerName: "( LOCAL MANUFACTURE )", country: "", remarks: remarks);

    private static string[] NoManufacturerLine(string item = "160508", string vendor = "91000020") =>
        Line(item: item, vendor: vendor, manufacturer: "", manufacturerName: "", country: "");

    private static VendorListReading Read(params string[][] rows) =>
        ApprovedVendorListReader.Read(SourceDocument.Workbook("list.xlsx", [SourceSheet.OfText("Sheet1", [Header, .. rows])]))!;

    private static ApprovedVendorImportPlan Plan(VendorListReading reading, Company? company = null) => ApprovedVendorListImporter.Plan(reading, (company ?? new Company()).Build());

    private static ApprovedVendorImportPlan Plan(Company company, params string[][] rows) => Plan(Read(rows), company);

    private static ApprovedVendorImportPlan Plan(params string[][] rows) => Plan(Read(rows));

    private static string Ref(VendorRef reference) => reference.ExistingId is { } id ? $"{reference.Key}#{id}" : reference.Key;

    private static ExistingVendorItem Item(long id, string key, bool active = true) => new(id, key, active);

    private static ExistingVendorSupplier Supplier(long id, string key, string name = "ACME VALVES LLC", bool active = true, bool reachable = true) =>
        new(id, key, name.ToUpperInvariant(), active, reachable);

    /// <summary>A manufacturer the company has: a supplier of its Manufacturer category.</summary>
    private static ExistingVendorSupplier Maker(long id, string key, string name = "NORTHWIND FLOW", bool active = true, params string[] aliases) =>
        new(id, key, name.ToUpperInvariant(), active, Reachable: true, IsManufacturer: true, [.. aliases.Select(alias => alias.ToUpperInvariant())]);

    private static ExistingVendorGroup Group(long id, string key, ProductGroupLevel level, long? parentId = null) => new(id, key, level, parentId);

    /// <summary>What the company holds, built up by a test and turned into the context the plan reads.</summary>
    private sealed class Company
    {
        public List<ExistingVendorItem> Items { get; } = [];

        public List<ExistingVendorSupplier> Suppliers { get; } = [];

        /// <summary>The suppliers of the Manufacturer category (they are among the company's suppliers, as the plan reads them).</summary>
        public List<ExistingVendorSupplier> Manufacturers { get; } = [];

        public List<ExistingVendorGroup> Groups { get; } = [];

        public List<CountryName> Countries { get; } =
        [
            new("DE", "Germany"),
            new("IT", "Italy"),
            new("TR", "Türkiye"),
            new("US", "United States"),
            new("AE", "United Arab Emirates"),
            new("RS", "Serbia"),
            new("ME", "Montenegro"),
        ];

        public HashSet<(long ItemId, long SupplierId)> ItemSuppliers { get; } = [];

        public HashSet<(long SupplierId, long ManufacturerId)> SupplierManufacturers { get; } = [];

        public HashSet<(long ItemId, long SupplierId, long? ManufacturerId)> Approvals { get; } = [];

        public HashSet<(long ItemId, long ManufacturerId)> ItemManufacturers { get; } = [];

        public HashSet<(long SupplierId, long GroupId)> SupplierGroups { get; } = [];

        public HashSet<string> LeftOut { get; } = [];

        public VendorListContext Build() =>
            new(Items, [.. Suppliers, .. Manufacturers], Groups, Countries, new ExistingVendorLinks(ItemSuppliers, SupplierManufacturers, Approvals, ItemManufacturers, SupplierGroups), LeftOut);
    }

    /// <summary>The company as it is once the plan is loaded: every record the plan adds has an id and every link it plans is there. What a handler does with a plan, in memory.</summary>
    private static Company Apply(Company before, ApprovedVendorImportPlan plan)
    {
        var after = new Company();
        after.Items.AddRange(before.Items);
        after.Suppliers.AddRange(before.Suppliers);
        after.Manufacturers.AddRange(before.Manufacturers);
        after.Groups.AddRange(before.Groups);
        after.Countries.Clear();
        after.Countries.AddRange(before.Countries);
        after.ItemSuppliers.UnionWith(before.ItemSuppliers);
        after.SupplierManufacturers.UnionWith(before.SupplierManufacturers);
        after.Approvals.UnionWith(before.Approvals);
        after.ItemManufacturers.UnionWith(before.ItemManufacturers);
        after.SupplierGroups.UnionWith(before.SupplierGroups);
        after.LeftOut.UnionWith(before.LeftOut);

        long next = 100_000;
        var items = new Dictionary<string, long>();
        var suppliers = new Dictionary<string, long>();
        var manufacturers = new Dictionary<string, long>();

        foreach (var item in plan.NewItems)
        {
            items[item.Key] = next++;
            after.Items.Add(new ExistingVendorItem(items[item.Key], item.Key, true));
        }

        // One id for each number the import makes: a manufacturer is a supplier, and a number the list gives as a vendor and as a manufacturer is one record.
        foreach (var record in plan.NewRecords)
        {
            suppliers[record.Key] = next++;
            if (record.IsManufacturer)
            {
                manufacturers[record.Key] = suppliers[record.Key];
                after.Manufacturers.Add(new ExistingVendorSupplier(suppliers[record.Key], record.Key, record.Name.ToUpperInvariant(), true, true, true, []));
            }
            else
            {
                after.Suppliers.Add(new ExistingVendorSupplier(suppliers[record.Key], record.Key, record.Name.ToUpperInvariant(), true, true));
            }
        }

        long ItemId(VendorRef reference) => reference.ExistingId ?? items[reference.Key];
        long SupplierId(VendorRef reference) => reference.ExistingId ?? suppliers[reference.Key];
        long ManufacturerId(VendorRef reference) => reference.ExistingId ?? manufacturers[reference.Key];

        foreach (var link in plan.NewItemSuppliers)
        {
            after.ItemSuppliers.Add((ItemId(link.Item), SupplierId(link.Supplier)));
        }

        foreach (var link in plan.NewSupplierManufacturers)
        {
            after.SupplierManufacturers.Add((SupplierId(link.Supplier), ManufacturerId(link.Manufacturer)));
        }

        foreach (var approval in plan.NewApprovals)
        {
            after.Approvals.Add((ItemId(approval.Item), SupplierId(approval.Supplier), approval.Manufacturer is { } maker ? ManufacturerId(maker) : null));
        }

        foreach (var link in plan.NewItemManufacturers)
        {
            after.ItemManufacturers.Add((ItemId(link.Item), ManufacturerId(link.Manufacturer)));
        }

        foreach (var link in plan.NewSupplierGroups)
        {
            after.SupplierGroups.Add((SupplierId(link.Supplier), link.GroupId));
        }

        return after;
    }

    private static IEnumerable<VendorListRemark> Remarks(ApprovedVendorImportPlan plan, string code) => plan.Remarks.Where(remark => remark.Code == code);

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    // ---- What is added, and in what order ----

    [Fact]
    public void A_list_the_company_has_none_of_adds_everything_in_the_order_the_file_gives_it()
    {
        var company = new Company { Groups = { Group(11, "16", ProductGroupLevel.Main), Group(12, "1605", ProductGroupLevel.Sub) } };

        var plan = Plan(
            company,
            Line(item: "160508", description: "PIPES - CS", vendor: "91000020", vendorName: "ACME VALVES LLC", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW", country: "Germany"),
            Line(item: "160509", description: "FLANGES", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS", country: "Italy"),
            Line(item: "160508", description: "PIPES - CS", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW", country: "Germany"));

        plan.NewItems.Select(item => (item.Key, item.Name, item.GroupId, item.GroupKey, item.Row)).ShouldBe([("160508", "PIPES - CS", (long?)12, "1605", 2), ("160509", "FLANGES", 12L, "1605", 3)]);
        plan.NewManufacturers.Select(maker => (maker.Key, maker.Name, maker.CountryCode, maker.Row)).ShouldBe([("29010420", "NORTHWIND FLOW", "DE", 2), ("29010421", "SOUTHWIND PUMPS", "IT", 3)]);
        plan.NewSuppliers.Select(supplier => (supplier.Key, supplier.Name, supplier.Row)).ShouldBe([("91000020", "ACME VALVES LLC", 2), ("91000021", "BETA PUMPS", 3)]);
        plan.NewItemSuppliers.Select(link => (Ref(link.Item), Ref(link.Supplier))).ShouldBe([("160508", "91000020"), ("160509", "91000021"), ("160508", "91000021")]);
        plan.NewSupplierManufacturers.Select(link => (Ref(link.Supplier), Ref(link.Manufacturer))).ShouldBe([("91000020", "29010420"), ("91000021", "29010421"), ("91000021", "29010420")]);
        plan.NewApprovals.Select(approval => (Ref(approval.Item), Ref(approval.Supplier), Ref(approval.Manufacturer!.Value), approval.Remarks, approval.Row)).ShouldBe(
        [
            ("160508", "91000020", "29010420", (string?)null, 2),
            ("160509", "91000021", "29010421", null, 3),
            ("160508", "91000021", "29010420", null, 4),
        ]);
        (plan.RowsRead, plan.RowsLeftOut, plan.RowsRefused, plan.RowsLoaded).ShouldBe((3, 0, 0, 3));
        (plan.SuppliersExisting, plan.ManufacturersExisting, plan.ItemsExisting, plan.ItemSuppliersExisting, plan.SupplierManufacturersExisting, plan.ApprovalsExisting).ShouldBe((0, 0, 0, 0, 0, 0));
        plan.Remarks.Select(remark => (remark.Row, remark.Code, remark.Severity)).ShouldBe([(2, "item_added", ReadSeverity.Check), (3, "item_added", ReadSeverity.Check)]);
    }

    [Fact]
    public void An_empty_list_is_an_empty_plan()
    {
        var plan = Plan(new Company { Items = { Item(1, "160508") } }, []);

        plan.NewItems.ShouldBeEmpty();
        plan.NewApprovals.ShouldBeEmpty();
        plan.Remarks.ShouldBeEmpty();
        (plan.RowsRead, plan.RowsLeftOut, plan.RowsRefused, plan.RowsLoaded, plan.ItemsExisting).ShouldBe((0, 0, 0, 0, 0));
    }

    [Fact]
    public void A_missing_reading_or_context_is_refused_loudly()
    {
        Should.Throw<ArgumentNullException>(() => ApprovedVendorListImporter.Plan(null!, new Company().Build()));
        Should.Throw<ArgumentNullException>(() => ApprovedVendorListImporter.Plan(Read(), null!));
    }

    // ---- Only adds ----

    [Fact]
    public void A_record_the_company_has_is_found_by_its_number_and_never_changed_and_its_other_name_is_one_remark_for_the_record()
    {
        var company = new Company
        {
            Items = { Item(1, "160508"), Item(2, "160509") },
            Suppliers = { Supplier(3, "91000020", "Acme Valves Limited"), Supplier(4, "91000021", "Beta Pumps") },
            Manufacturers = { Maker(5, "29010420", "Northwind Flow Ltd"), Maker(6, "29010421", "Southwind Pumps") },
        };

        var plan = Plan(
            company,
            Line(item: "160508", vendor: "91000020", vendorName: "ACME VALVES LLC", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160509", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
            Line(item: "160508", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"));

        plan.NewItems.ShouldBeEmpty();
        plan.NewSuppliers.ShouldBeEmpty();
        plan.NewManufacturers.ShouldBeEmpty();
        plan.NewItemSuppliers.Select(link => (Ref(link.Item), Ref(link.Supplier))).ShouldBe([("160508#1", "91000020#3"), ("160509#2", "91000021#4"), ("160508#1", "91000021#4")]);
        plan.NewSupplierManufacturers.Select(link => (Ref(link.Supplier), Ref(link.Manufacturer))).ShouldBe([("91000020#3", "29010420#5"), ("91000021#4", "29010421#6"), ("91000021#4", "29010420#5")]);
        plan.NewApprovals.Count.ShouldBe(3);
        (plan.ItemsExisting, plan.SuppliersExisting, plan.ManufacturersExisting).ShouldBe((2, 2, 2));
        plan.Remarks.Select(remark => (remark.Row, remark.Number, remark.Code, remark.Severity)).ShouldBe(
        [
            (2, "29010420", "manufacturer_name_differs", ReadSeverity.Info),
            (2, "91000020", "supplier_name_differs", ReadSeverity.Info),
        ]);
    }

    [Fact]
    public void A_name_that_differs_only_in_case_or_spacing_is_no_difference_and_nor_is_another_name_the_company_knows_the_record_by()
    {
        var company = new Company
        {
            Suppliers = { Supplier(3, "91000020", "Acme Valves LLC") },
            Manufacturers = { Maker(5, "29010420", "Northwind Flow Limited", true, "Northwind Flow") },
        };

        var plan = Plan(company, Line(vendorName: "ACME   VALVES  llc", manufacturerName: "NORTHWIND FLOW"));

        plan.Remarks.Where(remark => remark.Code.EndsWith("_differs", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void A_number_is_found_whatever_the_zeros_in_front_of_it_in_the_sheet()
    {
        var company = new Company
        {
            Items = { Item(1, "160508") },
            Suppliers = { Supplier(3, "91000020") },
            Manufacturers = { Maker(5, "29010420") },
        };

        var plan = Plan(company, Line(item: "0160508", vendor: "0091000020", manufacturer: "0029010420"));

        (plan.NewItems.Count, plan.NewSuppliers.Count, plan.NewManufacturers.Count).ShouldBe((0, 0, 0));
        (plan.ItemsExisting, plan.SuppliersExisting, plan.ManufacturersExisting).ShouldBe((1, 1, 1));
    }

    [Fact]
    public void An_existing_record_that_is_the_same_as_the_file_says_has_no_remark()
    {
        var company = new Company
        {
            Items = { Item(1, "160508") },
            Suppliers = { Supplier(3, "91000020", "ACME VALVES LLC") },
            Manufacturers = { Maker(5, "29010420", "NORTHWIND FLOW") },
            ItemSuppliers = { (1, 3) },
            SupplierManufacturers = { (3, 5) },
            Approvals = { (1, 3, 5) },
        };

        var plan = Plan(company, Line());

        plan.Remarks.ShouldBeEmpty();
    }

    // ---- Vendors that are left out ----

    [Fact]
    public void A_vendor_that_is_left_out_loads_nothing_and_makes_nothing_even_for_what_only_its_rows_name()
    {
        var company = new Company { LeftOut = { "91010452" }, Groups = { Group(11, "16", ProductGroupLevel.Main) } };

        var plan = Plan(
            company,
            Line(item: "160508", vendor: "91010452", vendorName: "OWN COMPANY", manufacturer: "29010499", manufacturerName: "OWN MAKER"),
            Line(item: "900055", vendor: "91010452", vendorName: "OWN COMPANY", manufacturer: "29010498", manufacturerName: "OTHER OWN MAKER"),
            Line(item: "160508", vendor: "91000020", manufacturer: "29010420"));

        plan.NewSuppliers.Select(supplier => supplier.Key).ShouldBe(["91000020"]);
        plan.NewManufacturers.Select(maker => maker.Key).ShouldBe(["29010420"]);
        plan.NewItems.Select(item => item.Key).ShouldBe(["160508"]);
        (plan.RowsRead, plan.RowsLeftOut, plan.RowsRefused, plan.RowsLoaded).ShouldBe((3, 2, 0, 1));
        var remark = Remarks(plan, "vendor_left_out").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "91010452", ReadSeverity.Info));
        remark.Message.ShouldContain("2 rows");
    }

    [Fact]
    public void A_left_out_vendor_counts_as_left_out_whatever_else_would_have_been_said_of_it()
    {
        var company = new Company
        {
            LeftOut = { "91010452", "91010453" },
            Suppliers = { Supplier(9, "91010452", active: false), Supplier(10, "91010453", reachable: false) },
        };

        var plan = Plan(company, Line(vendor: "91010452"), Line(vendor: "91010453", item: "160509"));

        (plan.RowsLeftOut, plan.RowsRefused, plan.SuppliersExisting).ShouldBe((2, 0, 0));
        plan.Remarks.Select(remark => remark.Code).ShouldBe(["vendor_left_out", "vendor_left_out"]);
        plan.Remarks[0].Message.ShouldContain("1 row");
        plan.Remarks[0].Message.ShouldNotContain("1 rows");
    }

    [Fact]
    public void A_vendor_that_is_left_out_but_is_not_in_the_file_says_nothing_and_a_number_with_zeros_in_front_is_the_same_vendor()
    {
        var company = new Company { LeftOut = { "91010452", "99999999" } };

        var plan = Plan(company, Line(vendor: "0091010452"), Line(vendor: "91000020", item: "160509"));

        plan.RowsLeftOut.ShouldBe(1);
        Remarks(plan, "vendor_left_out").ShouldHaveSingleItem().Number.ShouldBe("91010452");
    }

    // ---- What is refused, and why ----

    [Fact]
    public void An_existing_supplier_the_person_may_not_see_gets_none_of_its_rows_and_one_warning()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000020", reachable: false) } };

        var plan = Plan(
            company,
            Line(vendor: "91000020", item: "160508", manufacturer: "29010420"),
            Line(vendor: "91000020", item: "160509", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
            Line(vendor: "91000021", vendorName: "BETA PUMPS", item: "160508", manufacturer: "29010420"));

        plan.NewSuppliers.Select(supplier => supplier.Key).ShouldBe(["91000021"]);
        plan.NewItems.Select(item => item.Key).ShouldBe(["160508"], "an item only the refused rows name is not added");
        plan.NewManufacturers.Select(maker => maker.Key).ShouldBe(["29010420"], "nor a manufacturer");
        (plan.RowsRefused, plan.RowsLoaded, plan.SuppliersExisting).ShouldBe((2, 1, 0));
        var remark = Remarks(plan, "supplier_not_reachable").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "91000020", ReadSeverity.Warning));
        remark.Message.ShouldContain("2 rows");
    }

    [Fact]
    public void A_supplier_that_is_switched_off_gets_none_of_its_rows_and_is_one_remark_to_check()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000020", active: false) } };

        var plan = Plan(company, Line(vendor: "91000020"), Line(vendor: "91000020", item: "160509"), Line(vendor: "91000021", vendorName: "BETA PUMPS"));

        (plan.RowsRefused, plan.RowsLoaded, plan.SuppliersExisting).ShouldBe((2, 1, 0));
        var remark = Remarks(plan, "supplier_inactive").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "91000020", ReadSeverity.Check));
        remark.Message.ShouldContain("2 rows");
        plan.NewSuppliers.Select(supplier => supplier.Key).ShouldBe(["91000021"]);
    }

    [Fact]
    public void An_item_that_is_switched_off_gets_no_supplier_from_the_list()
    {
        var company = new Company { Items = { Item(1, "160508", active: false), Item(2, "160509") } };

        var plan = Plan(company, Line(item: "160508"), Line(item: "160508", vendor: "91000021", vendorName: "BETA PUMPS"), Line(item: "160509"));

        (plan.RowsRefused, plan.RowsLoaded, plan.ItemsExisting).ShouldBe((2, 1, 1));
        var remark = Remarks(plan, "item_inactive").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "160508", ReadSeverity.Check));
        remark.Message.ShouldContain("2 rows");
        plan.NewSuppliers.Select(supplier => supplier.Key).ShouldBe(["91000020"], "the vendor that is only on the refused rows is not added");
    }

    [Fact]
    public void A_manufacturer_that_is_switched_off_gets_no_supplier_approved_for_it()
    {
        var company = new Company { Manufacturers = { Maker(5, "29010420", active: false) } };

        var plan = Plan(company, Line(manufacturer: "29010420"), Line(manufacturer: "29010420", item: "160509"), Line(manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS", item: "160510"));

        (plan.RowsRefused, plan.RowsLoaded, plan.ManufacturersExisting).ShouldBe((2, 1, 0));
        var remark = Remarks(plan, "manufacturer_inactive").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "29010420", ReadSeverity.Check));
        remark.Message.ShouldContain("2 rows");
        plan.NewItems.Select(item => item.Key).ShouldBe(["160510"]);
    }

    [Fact]
    public void A_row_whose_records_are_several_of_them_switched_off_is_one_refused_row_and_each_record_says_so()
    {
        var company = new Company { Items = { Item(1, "160508", active: false) }, Suppliers = { Supplier(3, "91000020", active: false) } };

        var plan = Plan(company, Line());

        plan.RowsRefused.ShouldBe(1);
        plan.Remarks.Select(remark => remark.Code).ShouldBe(["item_inactive", "supplier_inactive"]);
    }

    [Fact]
    public void A_supplier_the_person_may_not_see_is_only_said_to_be_out_of_reach_even_when_it_is_switched_off()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000020", active: false, reachable: false) } };

        var plan = Plan(company, Line());

        plan.Remarks.Select(remark => remark.Code).ShouldBe(["supplier_not_reachable"]);
    }

    [Fact]
    public void A_record_with_some_rows_refused_and_some_loaded_is_added_for_the_loaded_ones()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000021", "BETA PUMPS", active: false) } };

        var plan = Plan(company, Line(vendor: "91000021", vendorName: "BETA PUMPS", item: "160509", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"), Line(vendor: "91000020", item: "160509", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"));

        plan.NewItems.Select(item => (item.Key, item.Row)).ShouldBe([("160509", 2)], "the item's own first row is the one that was refused: that is where its name comes from");
        plan.NewManufacturers.Select(maker => maker.Key).ShouldBe(["29010421"]);
        plan.NewSuppliers.Select(supplier => supplier.Key).ShouldBe(["91000020"]);
    }

    // ---- New items ----

    [Fact]
    public void A_new_item_is_placed_under_the_group_its_number_starts_with_the_longest_one_when_there_are_several()
    {
        var company = new Company
        {
            Groups =
            {
                Group(11, "16", ProductGroupLevel.Main),
                Group(12, "1605", ProductGroupLevel.Sub),
                Group(13, "1606", ProductGroupLevel.Sub),
                Group(14, "17", ProductGroupLevel.Main),
            },
        };

        var plan = Plan(
            company,
            Line(item: "160508"),
            Line(item: "160699"),
            Line(item: "169999"),
            Line(item: "170001"),
            Line(item: "180001"));

        plan.NewItems.Select(item => (item.Key, item.GroupId, item.GroupKey)).ShouldBe(
        [
            ("160508", (long?)12, "1605"),
            ("160699", 13L, "1606"),
            ("169999", 11L, "16"),
            ("170001", 14L, "17"),
            ("180001", null, null),
        ]);
        var added = Remarks(plan, "item_added").ToList();
        added.Count.ShouldBe(5);
        added[0].Message.ShouldContain("sub group 1605");
        added[2].Message.ShouldContain("main group 16");
        added[4].Message.ShouldContain("without a group");
    }

    [Fact]
    public void Every_new_item_is_one_remark_to_check_and_one_without_a_group_is_two()
    {
        var company = new Company { Groups = { Group(11, "16", ProductGroupLevel.Main) } };

        var plan = Plan(company, Line(item: "160508"), Line(item: "900055"));

        plan.Remarks.Select(remark => (remark.Row, remark.Number, remark.Code, remark.Severity)).ShouldBe(
        [
            (2, "160508", "item_added", ReadSeverity.Check),
            (3, "900055", "item_added", ReadSeverity.Check),
            (3, "900055", "item_group_missing", ReadSeverity.Check),
        ]);
    }

    [Fact]
    public void A_group_that_is_not_a_main_group_or_a_sub_group_is_nothing_an_item_is_placed_under()
    {
        var company = new Company { Groups = { Group(11, "16", ProductGroupLevel.Main), Group(15, "16050", ProductGroupLevel.Product) } };

        var plan = Plan(company, Line(item: "160508"));

        plan.NewItems.ShouldHaveSingleItem().GroupKey.ShouldBe("16");
    }

    [Fact]
    public void An_item_number_is_not_placed_under_a_group_that_is_its_own_whole_number()
    {
        var company = new Company { Groups = { Group(11, "16", ProductGroupLevel.Main), Group(12, "160508", ProductGroupLevel.Sub) } };

        var plan = Plan(company, Line(item: "160508"));

        plan.NewItems.ShouldHaveSingleItem().GroupKey.ShouldBe("16");
    }

    [Fact]
    public void An_item_with_no_description_is_added_under_its_number_and_marked()
    {
        var plan = Plan(Line(description: ""));

        plan.NewItems.ShouldHaveSingleItem().Name.ShouldBe("160508");
        var remark = Remarks(plan, "item_description_missing").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "160508", ReadSeverity.Check));
    }

    [Fact]
    public void The_first_description_an_item_is_given_is_the_name_and_a_row_that_gives_another_is_one_remark()
    {
        var plan = Plan(
            Line(description: "", vendor: "91000020"),
            Line(description: "PIPES - CS", vendor: "91000021", vendorName: "BETA PUMPS"),
            Line(description: "PIPES, CARBON STEEL", vendor: "91000022", vendorName: "GAMMA TRADING"),
            Line(description: "pipes - cs", vendor: "91000023", vendorName: "DELTA SUPPLY"));

        plan.NewItems.ShouldHaveSingleItem().Name.ShouldBe("PIPES - CS");
        Remarks(plan, "item_name_varies").ShouldHaveSingleItem().Severity.ShouldBe(ReadSeverity.Check);
        Remarks(plan, "item_description_missing").ShouldBeEmpty("the item did get a description from a later row");
    }

    [Fact]
    public void An_item_the_company_has_is_not_placed_again_and_has_no_remark()
    {
        var company = new Company { Items = { Item(1, "160508") }, Groups = { Group(11, "16", ProductGroupLevel.Main) } };

        var plan = Plan(company, Line());

        plan.NewItems.ShouldBeEmpty();
        plan.Remarks.Where(remark => remark.Code.StartsWith("item_", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    // ---- New manufacturers ----

    [Fact]
    public void A_new_manufacturer_gets_the_country_the_file_names_when_the_company_has_it_by_that_name_or_by_a_table_name()
    {
        var plan = Plan(
            Line(manufacturer: "29010420", manufacturerName: "MAKER ONE", country: "Germany"),
            Line(manufacturer: "29010421", manufacturerName: "MAKER TWO", country: "Republic of Turkiye"),
            Line(manufacturer: "29010422", manufacturerName: "MAKER THREE", country: "United States of America"),
            Line(manufacturer: "29010423", manufacturerName: "MAKER FOUR", country: "united arab emirates"));

        plan.NewManufacturers.Select(maker => (maker.Key, maker.CountryCode)).ShouldBe([("29010420", "DE"), ("29010421", "TR"), ("29010422", "US"), ("29010423", "AE")]);
        Remarks(plan, "country_unknown").ShouldBeEmpty();
    }

    [Fact]
    public void A_country_that_is_none_of_the_companys_is_left_empty_with_one_remark_for_the_manufacturer_however_many_rows_say_so()
    {
        var plan = Plan(
            Line(item: "160508", manufacturer: "29010420", country: "Serbia and Montenegro"),
            Line(item: "160509", manufacturer: "29010420", country: "Serbia and Montenegro"),
            Line(item: "160510", manufacturer: "29010421", manufacturerName: "MAKER TWO", country: "Serbia and Montenegro"));

        plan.NewManufacturers.Select(maker => (maker.Key, maker.CountryCode)).ShouldBe([("29010420", (string?)null), ("29010421", null)]);
        var remarks = Remarks(plan, "country_unknown").ToList();
        remarks.Select(remark => (remark.Row, remark.Number, remark.Severity)).ShouldBe([(2, "29010420", ReadSeverity.Check), (4, "29010421", ReadSeverity.Check)]);
        remarks[0].Message.ShouldContain("Serbia and Montenegro");
    }

    [Fact]
    public void A_manufacturer_with_no_country_in_the_file_has_none_and_no_remark_and_a_later_row_may_give_it()
    {
        var plan = Plan(
            Line(item: "160508", manufacturer: "29010420", country: ""),
            Line(item: "160509", manufacturer: "29010420", country: "Italy"),
            Line(item: "160510", manufacturer: "29010421", manufacturerName: "MAKER TWO", country: ""));

        plan.NewManufacturers.Select(maker => (maker.Key, maker.CountryCode)).ShouldBe([("29010420", "IT"), ("29010421", (string?)null)]);
        Remarks(plan, "country_unknown").ShouldBeEmpty();
        Remarks(plan, "manufacturer_varies").ShouldBeEmpty();
    }

    [Fact]
    public void A_country_of_an_existing_manufacturer_is_never_looked_at()
    {
        var company = new Company { Manufacturers = { Maker(5, "29010420") } };

        var plan = Plan(company, Line(country: "Atlantis"));

        Remarks(plan, "country_unknown").ShouldBeEmpty();
        plan.NewManufacturers.ShouldBeEmpty();
    }

    [Fact]
    public void One_manufacturer_number_with_different_names_or_countries_is_the_first_row_and_one_remark_to_check()
    {
        var plan = Plan(
            Line(item: "160508", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW", country: "Germany"),
            Line(item: "160509", manufacturer: "29010420", manufacturerName: "NORTH WIND FLOW LTD", country: "Italy"),
            Line(item: "160510", manufacturer: "29010420", manufacturerName: "ANOTHER NAME", country: "Germany"));

        plan.NewManufacturers.ShouldHaveSingleItem().ShouldBe(new PlannedVendorManufacturer("29010420", "NORTHWIND FLOW", "DE", 2));
        var remark = Remarks(plan, "manufacturer_varies").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "29010420", ReadSeverity.Check));
    }

    [Fact]
    public void A_country_written_two_ways_is_one_country_and_a_name_that_differs_in_case_is_one_name()
    {
        var plan = Plan(
            Line(item: "160508", manufacturer: "29010420", manufacturerName: "Northwind Flow", country: "Republic of Turkiye"),
            Line(item: "160509", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW", country: "Turkey"));

        Remarks(plan, "manufacturer_varies").ShouldBeEmpty();
        plan.NewManufacturers.ShouldHaveSingleItem().ShouldBe(new PlannedVendorManufacturer("29010420", "Northwind Flow", "TR", 2));
    }

    [Fact]
    public void Two_new_manufacturers_that_share_a_name_are_both_added()
    {
        var plan = Plan(
            Line(item: "160508", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160509", manufacturer: "29010421", manufacturerName: "NORTHWIND FLOW"));

        plan.NewManufacturers.Select(maker => (maker.Key, maker.Name)).ShouldBe([("29010420", "NORTHWIND FLOW"), ("29010421", "NORTHWIND FLOW")]);
        plan.Remarks.Where(remark => remark.Code.StartsWith("manufacturer_", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void A_new_manufacturer_with_the_name_of_one_that_has_an_id_is_added()
    {
        var company = new Company { Manufacturers = { Maker(5, "29010400", "NORTHWIND FLOW") } };

        var plan = Plan(company, Line());

        plan.NewManufacturers.ShouldHaveSingleItem().Key.ShouldBe("29010420");
        plan.Remarks.Where(remark => remark.Code.StartsWith("manufacturer_", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    // ---- Manufacturers named without a number, local manufacture, and no manufacturer ----

    [Fact]
    public void A_manufacturer_named_without_a_number_is_the_one_the_company_has_by_that_name_or_by_another_name()
    {
        var company = new Company
        {
            Manufacturers = { Maker(5, "29010420", "NORTHWIND FLOW LTD", true, "Northwind Flow"), Maker(6, "29010421", "SOUTHWIND PUMPS") },
        };

        var plan = Plan(
            company,
            Line(item: "160508", manufacturer: "", manufacturerName: "northwind flow"),
            Line(item: "160509", manufacturer: "", manufacturerName: "Southwind  Pumps"));

        plan.RowsRefused.ShouldBe(0);
        plan.NewManufacturers.ShouldBeEmpty();
        plan.NewSupplierManufacturers.Select(link => (Ref(link.Supplier), Ref(link.Manufacturer))).ShouldBe([("91000020", "29010420#5"), ("91000020", "29010421#6")]);
        plan.NewApprovals.Select(approval => Ref(approval.Manufacturer!.Value)).ShouldBe(["29010420#5", "29010421#6"]);
        plan.ManufacturersExisting.ShouldBe(2);
    }

    [Fact]
    public void A_manufacturer_found_by_its_name_is_referred_to_by_its_id_in_the_database_and_by_its_number()
    {
        var company = new Company { Manufacturers = { Maker(7, "29010420", "Northwind Flow") } };

        var plan = Plan(company, Line(manufacturer: "", manufacturerName: "NORTHWIND FLOW"));

        var link = plan.NewSupplierManufacturers.ShouldHaveSingleItem();
        link.Manufacturer.ShouldBe(new VendorRef("29010420", 7));
        plan.NewApprovals.ShouldHaveSingleItem().Manufacturer.ShouldBe(new VendorRef("29010420", 7));
        plan.ManufacturersExisting.ShouldBe(1);
    }

    [Fact]
    public void A_manufacturer_named_without_a_number_that_the_company_has_not_got_is_left_out_with_one_warning_for_the_name()
    {
        var plan = Plan(
            Line(item: "160508", manufacturer: "", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160509", manufacturer: "", manufacturerName: "Northwind  Flow"),
            Line(item: "160510", vendor: "91000021", vendorName: "BETA PUMPS"));

        (plan.RowsRefused, plan.RowsLoaded).ShouldBe((2, 1));
        plan.NewItems.Select(item => item.Key).ShouldBe(["160510"], "nothing is added for rows that are left out");
        plan.NewSuppliers.Select(supplier => supplier.Key).ShouldBe(["91000021"]);
        var remark = Remarks(plan, "manufacturer_number_missing").ShouldHaveSingleItem();
        (remark.Row, remark.Severity).ShouldBe((2, ReadSeverity.Warning));
        remark.Message.ShouldContain("2 rows");
    }

    [Fact]
    public void A_manufacturer_named_without_a_number_is_never_the_one_a_row_of_the_same_file_has_a_number_for()
    {
        var plan = Plan(
            Line(item: "160508", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160509", manufacturer: "", manufacturerName: "NORTHWIND FLOW"));

        plan.RowsRefused.ShouldBe(1);
        Remarks(plan, "manufacturer_number_missing").ShouldHaveSingleItem().Row.ShouldBe(3);
    }

    [Fact]
    public void A_manufacturer_named_without_a_number_that_more_than_one_of_the_companys_goes_by_is_not_guessed()
    {
        var company = new Company { Manufacturers = { Maker(5, "29010420", "NORTHWIND FLOW"), Maker(6, "29010421", "NORTHWIND FLOW") } };

        var plan = Plan(company, Line(manufacturer: "", manufacturerName: "NORTHWIND FLOW"), Line(item: "160509", manufacturer: "", manufacturerName: "NORTHWIND FLOW"));

        plan.RowsRefused.ShouldBe(2);
        plan.NewApprovals.ShouldBeEmpty();
        var remark = Remarks(plan, "manufacturer_name_ambiguous").ShouldHaveSingleItem();
        (remark.Severity, remark.Row).ShouldBe((ReadSeverity.Warning, 2));
        remark.Message.ShouldContain("2 rows");
    }

    [Fact]
    public void A_manufacturer_named_without_a_number_that_is_switched_off_is_left_out_like_any_other()
    {
        var company = new Company { Manufacturers = { Maker(5, "29010420", "NORTHWIND FLOW", active: false) } };

        var plan = Plan(company, Line(manufacturer: "", manufacturerName: "NORTHWIND FLOW"));

        plan.RowsRefused.ShouldBe(1);
        Remarks(plan, "manufacturer_inactive").ShouldHaveSingleItem();
    }

    [Fact]
    public void Local_manufacture_is_an_approval_without_a_manufacturer_and_makes_no_manufacturer_and_no_link_to_one()
    {
        var plan = Plan(LocalLine(remarks: "Approved"));

        plan.NewManufacturers.ShouldBeEmpty();
        plan.NewSupplierManufacturers.ShouldBeEmpty();
        plan.NewItemSuppliers.ShouldHaveSingleItem();
        var approval = plan.NewApprovals.ShouldHaveSingleItem();
        (Ref(approval.Item), Ref(approval.Supplier), approval.Manufacturer, approval.Remarks, approval.Row).ShouldBe(("160508", "91000020", (VendorRef?)null, "Approved", 2));
        (plan.RowsLoaded, plan.RowsRefused).ShouldBe((1, 0));
    }

    [Fact]
    public void Local_manufacture_and_a_named_manufacturer_for_the_same_item_and_supplier_are_two_approvals()
    {
        var plan = Plan(Line(), LocalLine());

        plan.NewItemSuppliers.Count.ShouldBe(1);
        plan.NewApprovals.Select(approval => approval.Manufacturer is { } maker ? Ref(maker) : "local").ShouldBe(["29010420", "local"]);
        Remarks(plan, "row_repeated").ShouldBeEmpty();
    }

    [Fact]
    public void A_row_that_names_no_manufacturer_names_the_supplier_for_the_item_and_nothing_more()
    {
        var plan = Plan(NoManufacturerLine());

        plan.NewItemSuppliers.ShouldHaveSingleItem();
        plan.NewApprovals.ShouldBeEmpty();
        plan.NewManufacturers.ShouldBeEmpty();
        plan.NewSupplierManufacturers.ShouldBeEmpty();
        (plan.RowsLoaded, plan.RowsRefused).ShouldBe((1, 0));
        var remark = Remarks(plan, "row_no_manufacturer").ShouldHaveSingleItem();
        (remark.Row, remark.Severity).ShouldBe((2, ReadSeverity.Info));
    }

    // ---- Links and approvals ----

    [Fact]
    public void Each_link_is_planned_once_however_many_rows_ask_for_it()
    {
        var plan = Plan(
            Line(item: "160508", vendor: "91000020", manufacturer: "29010420"),
            Line(item: "160508", vendor: "91000020", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
            Line(item: "160509", vendor: "91000020", manufacturer: "29010420"),
            Line(item: "160509", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010420"));

        plan.NewItemSuppliers.Select(link => (Ref(link.Item), Ref(link.Supplier))).ShouldBe([("160508", "91000020"), ("160509", "91000020"), ("160509", "91000021")]);
        plan.NewSupplierManufacturers.Select(link => (Ref(link.Supplier), Ref(link.Manufacturer))).ShouldBe([("91000020", "29010420"), ("91000020", "29010421"), ("91000021", "29010420")]);
        plan.NewApprovals.Select(approval => (Ref(approval.Item), Ref(approval.Supplier), Ref(approval.Manufacturer!.Value))).ShouldBe(
        [
            ("160508", "91000020", "29010420"),
            ("160508", "91000020", "29010421"),
            ("160509", "91000020", "29010420"),
            ("160509", "91000021", "29010420"),
        ]);
    }

    [Fact]
    public void What_the_file_remarks_about_an_approval_is_kept_as_it_says_it()
    {
        var plan = Plan(
            Line(item: "160508", remarks: "WS100000002 - Approved as validation"),
            Line(item: "160509", remarks: "  Migrated "),
            Line(item: "160510", remarks: ""));

        plan.NewApprovals.Select(approval => approval.Remarks).ShouldBe(["WS100000002 - Approved as validation", "Migrated", null]);
    }

    [Fact]
    public void A_row_that_says_again_what_an_earlier_row_says_adds_nothing_and_is_one_remark()
    {
        var plan = Plan(Line(remarks: "Migrated"), Line(remarks: "Migrated"), Line(item: "160509"));

        (plan.NewApprovals.Count, plan.RowsLoaded, plan.RowsRefused).ShouldBe((2, 3, 0));
        var remark = Remarks(plan, "row_repeated").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((3, "91000020", ReadSeverity.Info));
        remark.Message.ShouldContain("row 2");
        remark.Message.ShouldNotContain("remark is not used");
    }

    [Fact]
    public void A_repeated_row_with_another_remark_keeps_the_first_remark_and_says_so()
    {
        var plan = Plan(Line(remarks: "Migrated"), Line(remarks: "APPROVED"));

        plan.NewApprovals.ShouldHaveSingleItem().Remarks.ShouldBe("Migrated");
        Remarks(plan, "row_repeated").ShouldHaveSingleItem().Message.ShouldContain("remark is not used");
    }

    [Fact]
    public void Repeated_local_manufacture_and_repeated_rows_without_a_manufacturer_are_repeats_too()
    {
        var plan = Plan(LocalLine(), LocalLine(), NoManufacturerLine(item: "160509"), NoManufacturerLine(item: "160509"));

        Remarks(plan, "row_repeated").Select(remark => remark.Row).ShouldBe([3, 5]);
        plan.NewApprovals.Count.ShouldBe(1);
        plan.RowsLoaded.ShouldBe(4);
    }

    [Fact]
    public void Links_the_company_has_are_counted_once_for_each_pair_and_not_planned_again()
    {
        var company = new Company
        {
            Items = { Item(1, "160508"), Item(2, "160509") },
            Suppliers = { Supplier(3, "91000020") },
            Manufacturers = { Maker(5, "29010420") },
            ItemSuppliers = { (1, 3), (2, 3) },
            SupplierManufacturers = { (3, 5) },
            Approvals = { (1, 3, 5) },
        };

        var plan = Plan(company, Line(item: "160508"), Line(item: "160509"));

        plan.NewItemSuppliers.ShouldBeEmpty();
        plan.NewSupplierManufacturers.ShouldBeEmpty();
        plan.NewApprovals.Select(approval => Ref(approval.Item)).ShouldBe(["160509#2"], "the second item's approval is new, though its link is not");
        (plan.ItemSuppliersExisting, plan.SupplierManufacturersExisting, plan.ApprovalsExisting).ShouldBe((2, 1, 1));
    }

    [Fact]
    public void An_approval_for_local_manufacture_the_company_has_is_counted_and_not_planned_again()
    {
        var company = new Company
        {
            Items = { Item(1, "160508") },
            Suppliers = { Supplier(3, "91000020") },
            ItemSuppliers = { (1, 3) },
            Approvals = { (1, 3, null) },
        };

        var plan = Plan(company, LocalLine());

        plan.NewApprovals.ShouldBeEmpty();
        plan.NewItemSuppliers.ShouldBeEmpty();
        (plan.ApprovalsExisting, plan.ItemSuppliersExisting).ShouldBe((1, 1));
    }

    [Fact]
    public void A_link_the_company_has_between_two_other_records_is_no_reason_to_count_it()
    {
        var company = new Company
        {
            Items = { Item(1, "160508"), Item(2, "160509") },
            Suppliers = { Supplier(3, "91000020") },
            ItemSuppliers = { (2, 3) },
        };

        var plan = Plan(company, Line(item: "160508"));

        plan.NewItemSuppliers.ShouldHaveSingleItem();
        plan.ItemSuppliersExisting.ShouldBe(0);
    }

    [Fact]
    public void Only_the_records_of_rows_that_are_loaded_are_counted_as_existing()
    {
        var company = new Company
        {
            Items = { Item(1, "160508"), Item(2, "160509") },
            Suppliers = { Supplier(3, "91000020"), Supplier(4, "91000021", active: false) },
            Manufacturers = { Maker(5, "29010420"), Maker(6, "29010421") },
        };

        var plan = Plan(
            company,
            Line(item: "160508", vendor: "91000020", manufacturer: "29010420"),
            Line(item: "160509", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"));

        (plan.ItemsExisting, plan.SuppliersExisting, plan.ManufacturersExisting).ShouldBe((1, 1, 1));
    }

    [Fact]
    public void Existing_records_are_counted_once_however_many_rows_name_them()
    {
        var company = new Company { Items = { Item(1, "160508") }, Suppliers = { Supplier(3, "91000020") }, Manufacturers = { Maker(5, "29010420") } };

        var plan = Plan(company, Line(), Line(), Line(remarks: "other"), Line(manufacturer: "", manufacturerName: "NORTHWIND FLOW"));

        (plan.ItemsExisting, plan.SuppliersExisting, plan.ManufacturersExisting).ShouldBe((1, 1, 1));
    }

    // ---- Limits ----

    [Fact]
    public void A_supplier_is_not_named_for_more_items_than_its_window_holds_and_the_rows_past_it_are_left_out_with_one_warning()
    {
        var rows = Enumerable.Range(0, SupplyLimits.MaxItemsPerSupplier + 2).Select(number => Line(item: Number(200000 + number), description: "ITEM " + number)).ToArray();

        var plan = Plan(rows);

        plan.NewItemSuppliers.Count.ShouldBe(SupplyLimits.MaxItemsPerSupplier);
        plan.NewApprovals.Count.ShouldBe(SupplyLimits.MaxItemsPerSupplier);
        plan.NewItems.Count.ShouldBe(SupplyLimits.MaxItemsPerSupplier, "an item only a refused row names is not added");
        (plan.RowsRefused, plan.RowsLoaded).ShouldBe((2, SupplyLimits.MaxItemsPerSupplier));
        var remark = Remarks(plan, "supplier_limit").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((SupplyLimits.MaxItemsPerSupplier + 2, "91000020", ReadSeverity.Warning));
        remark.Message.ShouldContain("500 items");
        remark.Message.ShouldContain("2");
    }

    [Fact]
    public void The_links_the_supplier_has_already_count_toward_its_limit()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000020") } };
        for (var item = 0; item < SupplyLimits.MaxItemsPerSupplier - 1; item++)
        {
            company.ItemSuppliers.Add((1000 + item, 3));
        }

        var plan = Plan(company, Line(item: "160508"), Line(item: "160509"), Line(item: "160510"));

        plan.NewItemSuppliers.Select(link => Ref(link.Item)).ShouldBe(["160508"]);
        (plan.RowsRefused, plan.RowsLoaded).ShouldBe((2, 1));
        Remarks(plan, "supplier_limit").ShouldHaveSingleItem().Row.ShouldBe(3);
    }

    [Fact]
    public void A_supplier_is_not_made_to_deal_in_more_manufacturers_than_its_window_holds()
    {
        var rows = Enumerable.Range(0, SupplyLimits.MaxManufacturersPerSupplier + 1)
            .Select(number => Line(manufacturer: Number(29020000 + number), manufacturerName: "MAKER " + number))
            .ToArray();

        var plan = Plan(rows);

        plan.NewSupplierManufacturers.Count.ShouldBe(SupplyLimits.MaxManufacturersPerSupplier);
        plan.NewManufacturers.Count.ShouldBe(SupplyLimits.MaxManufacturersPerSupplier);
        plan.NewApprovals.Count.ShouldBe(SupplyLimits.MaxManufacturersPerSupplier);
        plan.NewItemSuppliers.Count.ShouldBe(1);
        plan.RowsRefused.ShouldBe(1);
        var remark = Remarks(plan, "supplier_limit").ShouldHaveSingleItem();
        (remark.Row, remark.Number).ShouldBe((SupplyLimits.MaxManufacturersPerSupplier + 2, "91000020"));
        remark.Message.ShouldContain("500 manufacturers");
    }

    [Fact]
    public void An_item_is_not_given_more_suppliers_than_its_window_holds()
    {
        var rows = Enumerable.Range(0, SupplyLimits.MaxSuppliersPerItem + 1)
            .Select(number => Line(vendor: Number(10100000 + number), vendorName: "VENDOR " + number))
            .ToArray();

        var plan = Plan(rows);

        plan.NewSuppliers.Count.ShouldBe(SupplyLimits.MaxSuppliersPerItem, "a supplier only a refused row names is not added");
        plan.NewItemSuppliers.Count.ShouldBe(SupplyLimits.MaxSuppliersPerItem);
        plan.RowsRefused.ShouldBe(1);
        var remark = Remarks(plan, "item_limit").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((SupplyLimits.MaxSuppliersPerItem + 2, "160508", ReadSeverity.Warning));
        remark.Message.ShouldContain("200 suppliers");
    }

    [Fact]
    public void The_suppliers_an_item_has_already_count_toward_its_limit()
    {
        var company = new Company { Items = { Item(1, "160508") } };
        for (var supplier = 0; supplier < SupplyLimits.MaxSuppliersPerItem; supplier++)
        {
            company.ItemSuppliers.Add((1, 5000 + supplier));
        }

        var plan = Plan(company, Line());

        plan.RowsRefused.ShouldBe(1);
        Remarks(plan, "item_limit").ShouldHaveSingleItem();
        plan.NewSuppliers.ShouldBeEmpty();
    }

    [Fact]
    public void A_row_refused_for_a_limit_adds_none_of_what_it_would_have_linked()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000020") } };
        for (var manufacturer = 0; manufacturer < SupplyLimits.MaxManufacturersPerSupplier; manufacturer++)
        {
            company.SupplierManufacturers.Add((3, 7000 + manufacturer));
        }

        var plan = Plan(company, Line());

        plan.RowsRefused.ShouldBe(1);
        plan.NewItems.ShouldBeEmpty();
        plan.NewManufacturers.ShouldBeEmpty();
        plan.NewItemSuppliers.ShouldBeEmpty();
        plan.NewSupplierManufacturers.ShouldBeEmpty();
        plan.NewApprovals.ShouldBeEmpty();
        plan.Remarks.Select(remark => remark.Code).ShouldBe(["supplier_limit"]);
    }

    [Fact]
    public void A_link_the_company_has_already_is_not_refused_by_a_limit_that_only_a_new_link_would_pass()
    {
        var company = new Company { Items = { Item(1000, "160508") }, Suppliers = { Supplier(3, "91000020") } };
        for (var item = 0; item < SupplyLimits.MaxItemsPerSupplier; item++)
        {
            company.ItemSuppliers.Add((1000 + item, 3));
        }

        var plan = Plan(company, Line(item: "160508"), Line(item: "160509"));

        (plan.RowsRefused, plan.RowsLoaded, plan.ItemSuppliersExisting).ShouldBe((1, 1, 1));
        plan.NewItemSuppliers.ShouldBeEmpty();
        plan.NewApprovals.Select(approval => Ref(approval.Item)).ShouldBe(["160508#1000"]);
        Remarks(plan, "supplier_limit").ShouldHaveSingleItem().Row.ShouldBe(3);
    }

    [Fact]
    public void A_repeated_row_is_not_a_second_link_and_is_not_refused_at_the_limit()
    {
        var rows = Enumerable.Range(0, SupplyLimits.MaxItemsPerSupplier).Select(number => Line(item: Number(200000 + number))).Append(Line(item: "200000")).ToArray();

        var plan = Plan(rows);

        (plan.RowsRefused, plan.RowsLoaded).ShouldBe((0, SupplyLimits.MaxItemsPerSupplier + 1));
        Remarks(plan, "row_repeated").ShouldHaveSingleItem();
        Remarks(plan, "supplier_limit").ShouldBeEmpty();
    }

    [Fact]
    public void A_supplier_at_both_limits_is_one_remark_that_says_both()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000020") } };
        for (var number = 0; number < SupplyLimits.MaxItemsPerSupplier; number++)
        {
            company.ItemSuppliers.Add((1000 + number, 3));
            company.SupplierManufacturers.Add((3, 7000 + number));
        }

        var plan = Plan(company, Line(item: "160508", manufacturer: "29010420"), Line(item: "160509", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"));

        plan.RowsRefused.ShouldBe(2);
        var remark = Remarks(plan, "supplier_limit").ShouldHaveSingleItem();
        remark.Message.ShouldContain("500 items");
        remark.Message.ShouldContain("500 manufacturers");
    }

    // ---- Every row, and the remarks ----

    [Fact]
    public void Every_row_is_exactly_one_of_loaded_left_out_or_refused_and_the_readings_refusals_are_counted_with_the_plans()
    {
        var company = new Company { LeftOut = { "91010452" }, Suppliers = { Supplier(3, "91000021", "BETA PUMPS", active: false) } };

        var plan = Plan(
            company,
            Line(vendor: "91000020", item: "160508", manufacturer: "29010420"),
            Line(vendor: "91000020", item: "160508", manufacturer: "29010420"),
            Line(vendor: "91010452", vendorName: "OWN COMPANY"),
            Line(item: ""),
            Line(vendor: "91000021", vendorName: "BETA PUMPS", item: "160509", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
            Line(vendor: "91000022", vendorName: "GAMMA TRADING", item: "160510", manufacturer: "29010422", manufacturerName: "MAKER THREE"));

        (plan.RowsRead, plan.RowsLeftOut, plan.RowsRefused, plan.RowsLoaded).ShouldBe((6, 1, 2, 3));
        (plan.RowsLeftOut + plan.RowsRefused + plan.RowsLoaded).ShouldBe(plan.RowsRead);
        (plan.NewApprovals.Count + Remarks(plan, "row_repeated").Count()).ShouldBe(plan.RowsLoaded, "each loaded row is a new approval or a repeat of one");
    }

    [Fact]
    public void The_remarks_come_most_urgent_first_then_by_row_then_by_code_and_include_the_readings()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000021", "BETA PUMPS", reachable: false) } };

        var plan = Plan(
            company,
            Line(item: "160508", vendor: "91000020"),
            Line(item: "160508", vendor: "91000020"),
            Line(item: "160509", vendor: "91000021", vendorName: "BETA PUMPS"),
            Line(item: ""));

        plan.Remarks.Select(remark => (remark.Row, remark.Code, remark.Severity)).ShouldBe(
        [
            (4, "supplier_not_reachable", ReadSeverity.Warning),
            (5, "row_no_item_number", ReadSeverity.Warning),
            (2, "item_added", ReadSeverity.Check),
            (2, "item_group_missing", ReadSeverity.Check),
            (3, "row_repeated", ReadSeverity.Info),
        ]);
    }

    [Fact]
    public void A_remark_the_reading_made_about_text_the_file_lost_is_among_the_remarks()
    {
        var plan = Plan(Line(manufacturerName: "ï¿½LFLEX"));

        plan.Remarks.Select(remark => remark.Code).ShouldContain("text_lost");
        plan.NewManufacturers.ShouldHaveSingleItem().Name.ShouldBe("?LFLEX");
    }

    [Fact]
    public void The_lists_are_in_the_order_of_each_records_first_loaded_row()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000030", "OLD VENDOR", active: false) } };

        var plan = Plan(
            company,
            Line(item: "160509", vendor: "91000030", vendorName: "OLD VENDOR", manufacturer: "29010430", manufacturerName: "MAKER ZERO"),
            Line(item: "160510", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "MAKER TWO"),
            Line(item: "160509", vendor: "91000020", vendorName: "ACME VALVES LLC", manufacturer: "29010420", manufacturerName: "MAKER ONE"));

        plan.NewItems.Select(item => item.Key).ShouldBe(["160510", "160509"]);
        plan.NewSuppliers.Select(supplier => supplier.Key).ShouldBe(["91000021", "91000020"]);
        plan.NewManufacturers.Select(maker => maker.Key).ShouldBe(["29010421", "29010420"]);
    }

    [Fact]
    public void A_vendor_the_file_names_two_ways_is_the_first_name_and_one_remark_to_check()
    {
        var plan = Plan(
            Line(item: "160508", vendorName: "ACME VALVES LLC"),
            Line(item: "160509", vendorName: "ACME VALVES"),
            Line(item: "160510", vendorName: "acme valves llc"));

        plan.NewSuppliers.ShouldHaveSingleItem().Name.ShouldBe("ACME VALVES LLC");
        var remark = Remarks(plan, "supplier_name_varies").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "91000020", ReadSeverity.Check));
    }

    [Fact]
    public void A_new_vendor_with_the_name_of_a_supplier_the_company_has_under_another_id_is_added_and_marked_to_check()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000099", "Acme Valves LLC"), Supplier(4, "91000098", "Beta Pumps", reachable: false) } };

        var plan = Plan(company, Line(vendor: "91000020", vendorName: "ACME VALVES LLC"), Line(item: "160509", vendor: "91000021", vendorName: "BETA PUMPS"));

        plan.NewSuppliers.Select(supplier => supplier.Key).ShouldBe(["91000020", "91000021"]);
        var remark = Remarks(plan, "supplier_name_exists").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "91000020", ReadSeverity.Check));
        remark.Message.ShouldContain("91000099");
        remark.Message.ShouldNotContain("91000098", Case.Insensitive, "a supplier the person may not see is not named");
    }

    [Fact]
    public void A_remark_about_a_record_names_that_records_number_and_the_first_row_that_names_it()
    {
        var company = new Company { Items = { Item(1, "160508", active: false) } };

        var plan = Plan(
            company,
            Line(item: "160509", vendor: "91000020", manufacturer: "29010420", country: "Atlantis"),
            Line(item: "160508", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "MAKER TWO"));

        plan.Remarks.Select(remark => (remark.Row, remark.Number, remark.Code)).ShouldBe(
        [
            (2, "29010420", "country_unknown"),
            (2, "160509", "item_added"),
            (2, "160509", "item_group_missing"),
            (3, "160508", "item_inactive"),
        ]);
    }

    // ---- Doing it twice, and doing it fast ----

    [Fact]
    public void Planning_the_same_list_again_on_the_company_that_loaded_it_adds_nothing()
    {
        var company = new Company
        {
            Groups = { Group(11, "16", ProductGroupLevel.Main), Group(12, "1605", ProductGroupLevel.Sub) },
            Items = { Item(1, "160600") },
            Suppliers = { Supplier(3, "91000030", "OLD VENDOR") },
            Manufacturers = { Maker(5, "29010400", "OLD MAKER") },
            LeftOut = { "91010452" },
        };
        var reading = Read(
            Line(item: "160508", description: "PIPES - CS", vendor: "91000020", vendorName: "ACME VALVES LLC", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW", country: "Germany", remarks: "Migrated"),
            Line(item: "160509", description: "FLANGES", vendor: "91000020", vendorName: "ACME VALVES LLC", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS", country: "Republic of Turkiye"),
            Line(item: "170001", description: "UNGROUPED THING", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "", manufacturerName: "( LOCAL MANUFACTURE )", country: "", remarks: "Approved"),
            Line(item: "160508", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "", manufacturerName: "", country: ""),
            Line(item: "160508", description: "PIPES - CS", vendor: "91000020", vendorName: "ACME VALVES LLC", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW", country: "Germany", remarks: "Migrated"),
            Line(item: "160600", description: "OLD ITEM", vendor: "91000030", vendorName: "OLD VENDOR", manufacturer: "29010400", manufacturerName: "OLD MAKER", country: "Germany"),
            Line(vendor: "91010452", vendorName: "OWN COMPANY"),
            Line(item: ""));

        var first = Plan(reading, company);
        var second = Plan(reading, Apply(company, first));

        first.NewItems.Count.ShouldBe(3);
        first.NewSuppliers.Count.ShouldBe(2);
        first.NewManufacturers.Count.ShouldBe(2);
        first.NewApprovals.Count.ShouldBe(4);
        second.NewItems.ShouldBeEmpty();
        second.NewManufacturers.ShouldBeEmpty();
        second.NewSuppliers.ShouldBeEmpty();
        second.NewItemSuppliers.ShouldBeEmpty();
        second.NewSupplierManufacturers.ShouldBeEmpty();
        second.NewApprovals.ShouldBeEmpty();
        (second.ItemsExisting, second.SuppliersExisting, second.ManufacturersExisting).ShouldBe((4, 3, 3));
        (second.ItemSuppliersExisting, second.SupplierManufacturersExisting, second.ApprovalsExisting).ShouldBe((5, 3, 4));
        (second.RowsRead, second.RowsLeftOut, second.RowsRefused, second.RowsLoaded).ShouldBe((first.RowsRead, first.RowsLeftOut, first.RowsRefused, first.RowsLoaded));
        second.Remarks.Where(remark => remark.Severity == ReadSeverity.Check).ShouldBeEmpty("nothing is added, so nothing is left to check");
    }

    [Fact]
    public void The_same_reading_and_company_always_give_the_same_plan()
    {
        var company = new Company { Groups = { Group(12, "1605", ProductGroupLevel.Sub) }, Suppliers = { Supplier(3, "91000021", "BETA PUMPS") } };
        var reading = Read(Line(), Line(item: "160509", vendor: "91000021", vendorName: "BETA PUMPS"), LocalLine(item: "170001"), Line(item: "160508", manufacturer: "", manufacturerName: "UNKNOWN MAKER"));

        var first = Plan(reading, company);
        var second = Plan(reading, company);

        second.NewItems.ShouldBe(first.NewItems);
        second.NewManufacturers.ShouldBe(first.NewManufacturers);
        second.NewSuppliers.ShouldBe(first.NewSuppliers);
        second.NewItemSuppliers.ShouldBe(first.NewItemSuppliers);
        second.NewSupplierManufacturers.ShouldBe(first.NewSupplierManufacturers);
        second.NewApprovals.ShouldBe(first.NewApprovals);
        second.Remarks.ShouldBe(first.Remarks);
    }

    [Fact]
    public void A_plan_for_a_list_the_size_of_a_customers_with_twenty_thousand_links_the_company_has_is_made_in_well_under_two_seconds()
    {
        const int rowCount = 25_000;
        var company = new Company();
        for (var item = 0; item < 1200; item++)
        {
            company.Items.Add(Item(item + 1, Number(100000 + item)));
        }

        for (var supplier = 0; supplier < 1000; supplier++)
        {
            company.Suppliers.Add(Supplier(10_000 + supplier, Number(91000000 + supplier), "VENDOR " + supplier));
            for (var other = 0; other < 20; other++)
            {
                company.ItemSuppliers.Add((50_000 + (supplier * 20) + other, 10_000 + supplier));
            }
        }

        // Row n names item n mod 1200, vendor n mod 1500 and manufacturer n mod 5000: no two of the 25,000 rows are alike (the three cycles meet only every 30,000 rows),
        // each vendor has four items and ten manufacturers, and each item has five vendors.
        var reading = Read(Enumerable.Range(0, rowCount)
            .Select(number => Line(
                item: Number(100000 + (number % 1200)),
                description: "ITEM " + (number % 1200),
                vendor: Number(91000000 + (number % 1500)),
                vendorName: "VENDOR " + (number % 1500),
                manufacturer: Number(29000000 + (number % 5000)),
                manufacturerName: "MAKER " + (number % 5000),
                country: "Germany"))
            .ToArray());
        var context = company.Build();
        var watch = Stopwatch.StartNew();

        var plan = ApprovedVendorListImporter.Plan(reading, context);

        watch.Stop();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
        (plan.RowsRead, plan.RowsLoaded, plan.RowsRefused).ShouldBe((rowCount, rowCount, 0));
        (plan.NewItems.Count, plan.NewSuppliers.Count, plan.NewManufacturers.Count).ShouldBe((0, 500, 5000));
        (plan.NewItemSuppliers.Count, plan.NewSupplierManufacturers.Count, plan.NewApprovals.Count).ShouldBe((6000, 15_000, rowCount));
        (plan.ItemsExisting, plan.SuppliersExisting, plan.ManufacturersExisting).ShouldBe((1200, 1000, 0));
    }

    [Fact]
    public void A_list_of_remarks_for_every_row_is_made_in_well_under_two_seconds_too()
    {
        // Every row a new item without a group (a remark or two each), and a vendor and a manufacturer of its own.
        var reading = Read(Enumerable.Range(0, 25_000)
            .Select(number => Line(item: Number(300000 + number), vendor: Number(11000000 + number), vendorName: "VENDOR " + number, manufacturer: Number(21000000 + number), manufacturerName: "MAKER " + number))
            .ToArray());
        var context = new Company().Build();
        var watch = Stopwatch.StartNew();

        var plan = ApprovedVendorListImporter.Plan(reading, context);

        watch.Stop();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
        plan.NewItems.Count.ShouldBe(25_000);
        plan.Remarks.Count.ShouldBe(50_000);
    }

    // ---- Odd input ----

    [Fact]
    public void A_manufacturer_the_company_has_is_one_record_whether_a_row_names_it_by_its_number_or_by_its_name()
    {
        var company = new Company { Manufacturers = { Maker(5, "29010420", "NORTHWIND FLOW") } };

        var plan = Plan(
            company,
            Line(item: "160508", manufacturer: "", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160509", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"));

        plan.ManufacturersExisting.ShouldBe(1);
        plan.NewSupplierManufacturers.ShouldHaveSingleItem().Manufacturer.ShouldBe(new VendorRef("29010420", 5));
        plan.NewApprovals.Count.ShouldBe(2);
    }

    [Fact]
    public void A_manufacturer_linked_to_a_supplier_that_is_at_its_limit_is_no_new_link_and_is_not_refused()
    {
        var company = new Company { Suppliers = { Supplier(3, "91000020") }, Manufacturers = { Maker(5, "29010420") } };
        for (var manufacturer = 0; manufacturer < SupplyLimits.MaxManufacturersPerSupplier - 1; manufacturer++)
        {
            company.SupplierManufacturers.Add((3, 7000 + manufacturer));
        }

        company.SupplierManufacturers.Add((3, 5));

        var plan = Plan(company, Line(), Line(item: "160509", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"));

        (plan.RowsLoaded, plan.RowsRefused, plan.SupplierManufacturersExisting).ShouldBe((1, 1, 1));
        plan.NewSupplierManufacturers.ShouldBeEmpty();
        Remarks(plan, "supplier_limit").ShouldHaveSingleItem().Row.ShouldBe(3);
    }

    [Fact]
    public void A_context_that_holds_a_record_twice_is_read_with_the_first_of_each()
    {
        var company = new Company
        {
            Items = { Item(1, "160508"), Item(9, "160508") },
            Suppliers = { Supplier(3, "91000020"), Supplier(9, "91000020") },
            Manufacturers = { Maker(5, "29010420"), Maker(9, "29010420") },
            Groups = { Group(11, "16", ProductGroupLevel.Main), Group(19, "16", ProductGroupLevel.Main) },
        };

        var plan = Plan(company, Line(), Line(item: "160509"));

        plan.NewItemSuppliers.Select(link => (Ref(link.Item), Ref(link.Supplier))).ShouldBe([("160508#1", "91000020#3"), ("160509", "91000020#3")]);
        plan.NewItems.ShouldHaveSingleItem().GroupId.ShouldBe(11);
    }

    [Fact]
    public void A_set_of_left_out_vendors_is_asked_in_the_way_it_compares()
    {
        var context = new Company().Build() with { LeftOut = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sed-v001" } };

        var plan = ApprovedVendorListImporter.Plan(Read(Line(vendor: "SED-V001")), context);

        (plan.RowsLeftOut, plan.RowsLoaded).ShouldBe((1, 0));
    }

    [Fact]
    public void A_row_built_by_hand_with_a_manufacturer_number_and_no_name_is_named_by_its_number()
    {
        var row = new VendorListRow(2, "160508", null, "91000020", "ACME VALVES LLC", "29010420", null, null, false, null);

        var plan = ApprovedVendorListImporter.Plan(new VendorListReading([row], [], 1, 0), new Company().Build());

        plan.NewManufacturers.ShouldHaveSingleItem().Name.ShouldBe("29010420");
        plan.RowsLoaded.ShouldBe(1);
    }

    [Fact]
    public void The_readings_own_remarks_and_refusals_are_passed_on_untouched()
    {
        var remark = new VendorListRemark(7, "123", "row_no_vendor_name", ReadSeverity.Warning, "Row 7 is left out: the vendor has no name.");

        var plan = ApprovedVendorListImporter.Plan(new VendorListReading([], [remark], 3, 3), new Company().Build());

        plan.Remarks.ShouldBe([remark]);
        (plan.RowsRead, plan.RowsRefused, plan.RowsLoaded, plan.RowsLeftOut).ShouldBe((3, 3, 0, 0));
    }

    [Fact]
    public void Planning_leaves_the_reading_and_the_context_as_they_were()
    {
        var company = new Company { Items = { Item(1, "160508") }, Suppliers = { Supplier(3, "91000020") }, LeftOut = { "91010452" } };
        var context = company.Build();
        var reading = Read(Line(), Line(item: "160509", vendor: "91010452"));
        var rows = reading.Rows.ToList();
        var remarks = reading.Remarks.ToList();

        ApprovedVendorListImporter.Plan(reading, context);

        reading.Rows.ShouldBe(rows);
        reading.Remarks.ShouldBe(remarks);
        (context.Items.Count, context.Suppliers.Count, context.LeftOut.Count).ShouldBe((1, 1, 1));
        (context.Links.ItemSuppliers.Count, context.Links.SupplierManufacturers.Count, context.Links.Approvals.Count).ShouldBe((0, 0, 0));
    }

    // ---- The manufacturers an item is approved from, and the groups a supplier deals in ----

    /// <summary>A company with one main group, two sub groups under it, and another main group.</summary>
    private static Company WithGroups() => new()
    {
        Groups =
        {
            Group(11, "16", ProductGroupLevel.Main),
            Group(12, "1605", ProductGroupLevel.Sub, 11),
            Group(13, "1606", ProductGroupLevel.Sub, 11),
            Group(14, "17", ProductGroupLevel.Main),
        },
    };

    [Fact]
    public void An_item_is_approved_from_every_manufacturer_the_list_names_for_it_whichever_vendor_names_it_each_once_in_the_order_the_file_gives_them()
    {
        var plan = Plan(
            WithGroups(),
            Line(item: "160508", vendor: "91000020", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160508", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
            Line(item: "160508", vendor: "91000022", vendorName: "GAMMA SEALS", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160509", vendor: "91000020", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"));

        plan.NewItemManufacturers.Select(link => (Ref(link.Item), Ref(link.Manufacturer))).ShouldBe([("160508", "29010420"), ("160508", "29010421"), ("160509", "29010421")]);
        plan.ItemManufacturersExisting.ShouldBe(0);
    }

    [Fact]
    public void Local_manufacture_and_a_row_with_no_manufacturer_approve_the_item_from_none_but_the_supplier_still_deals_in_the_groups_of_the_item()
    {
        var plan = Plan(WithGroups(), LocalLine(item: "160508", vendor: "91000020"), NoManufacturerLine(item: "160509", vendor: "91000021"));

        plan.NewItemManufacturers.ShouldBeEmpty();
        plan.NewSupplierGroups.Select(link => (Ref(link.Supplier), link.GroupKey)).ShouldBe([("91000020", "1605"), ("91000020", "16"), ("91000021", "1605"), ("91000021", "16")]);
    }

    [Fact]
    public void A_manufacturer_the_item_is_approved_from_already_is_counted_and_not_added_again()
    {
        var company = WithGroups();
        company.Items.Add(Item(1, "160508"));
        company.Manufacturers.Add(Maker(5, "29010420"));
        company.ItemManufacturers.Add((1, 5));

        var plan = Plan(
            company,
            Line(item: "160508", manufacturer: "29010420"),
            Line(item: "160508", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"));

        plan.NewItemManufacturers.Select(link => (Ref(link.Item), Ref(link.Manufacturer))).ShouldBe([("160508#1", "29010421")]);
        plan.ItemManufacturersExisting.ShouldBe(1);
    }

    [Fact]
    public void A_supplier_deals_in_the_sub_group_and_the_main_group_the_numbers_of_its_items_start_with_each_once()
    {
        var plan = Plan(
            WithGroups(),
            Line(item: "160508", vendor: "91000020"),
            Line(item: "160601", vendor: "91000020", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
            Line(item: "160509", vendor: "91000020"));

        plan.NewSupplierGroups.Select(link => (Ref(link.Supplier), link.GroupId, link.GroupKey)).ShouldBe([("91000020", 12L, "1605"), ("91000020", 11L, "16"), ("91000020", 13L, "1606")]);
        plan.SupplierGroupsExisting.ShouldBe(0);
    }

    [Fact]
    public void An_item_that_starts_with_a_main_group_only_gives_its_supplier_that_main_group()
    {
        var plan = Plan(WithGroups(), Line(item: "170001", vendor: "91000020"));

        plan.NewSupplierGroups.Select(link => (link.GroupId, link.GroupKey)).ShouldBe([(14L, "17")]);
    }

    [Fact]
    public void A_sub_group_whose_record_names_no_parent_finds_its_main_group_by_its_number()
    {
        var company = new Company { Groups = { Group(11, "16", ProductGroupLevel.Main), Group(12, "1605", ProductGroupLevel.Sub) } };

        var plan = Plan(company, Line(item: "160508"));

        plan.NewSupplierGroups.Select(link => (link.GroupId, link.GroupKey)).ShouldBe([(12L, "1605"), (11L, "16")]);
    }

    [Fact]
    public void An_item_no_group_number_starts_with_gives_its_supplier_no_group_but_is_still_approved_from_its_manufacturer()
    {
        var plan = Plan(WithGroups(), Line(item: "990001"));

        plan.NewSupplierGroups.ShouldBeEmpty();
        plan.NewItemManufacturers.ShouldHaveSingleItem();
    }

    [Fact]
    public void A_group_the_supplier_deals_in_already_is_counted_and_not_added_again()
    {
        var company = WithGroups();
        company.Suppliers.Add(Supplier(3, "91000020"));
        company.SupplierGroups.Add((3, 12));

        var plan = Plan(company, Line(item: "160508", vendor: "91000020"));

        plan.NewSupplierGroups.Select(link => (Ref(link.Supplier), link.GroupKey)).ShouldBe([("91000020#3", "16")]);
        plan.SupplierGroupsExisting.ShouldBe(1);
    }

    [Fact]
    public void A_row_that_is_left_out_or_refused_adds_neither_a_manufacturer_to_the_item_nor_a_group_to_the_supplier()
    {
        var company = WithGroups();
        company.LeftOut.Add("91010452");
        company.Items.Add(Item(1, "160508", active: false));

        var plan = Plan(company, Line(item: "160508", vendor: "91000020"), Line(item: "160509", vendor: "91010452"));

        plan.NewItemManufacturers.ShouldBeEmpty();
        plan.NewSupplierGroups.ShouldBeEmpty();
    }

    [Fact]
    public void An_item_at_its_limit_of_approved_manufacturers_is_given_no_more_and_says_so_once()
    {
        var company = WithGroups();
        company.Items.Add(Item(1, "160508"));
        company.Manufacturers.Add(Maker(5, "29010420"));
        for (var made = 0; made < SupplyLimits.MaxManufacturersPerItem; made++)
        {
            company.ItemManufacturers.Add((1, 1_000 + made));
        }

        var plan = Plan(
            company,
            Line(item: "160508", manufacturer: "29010420"),
            Line(item: "160508", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010420"));

        plan.NewItemManufacturers.ShouldBeEmpty();
        Remarks(plan, "item_manufacturer_limit").ShouldHaveSingleItem().Severity.ShouldBe(ReadSeverity.Warning);
        plan.RowsLoaded.ShouldBe(2);
    }

    [Fact]
    public void A_supplier_at_its_limit_of_groups_is_given_no_more_and_says_so_once()
    {
        var company = WithGroups();
        company.Suppliers.Add(Supplier(3, "91000020"));
        for (var made = 0; made < SupplyLimits.MaxProductGroupsPerSupplier; made++)
        {
            company.SupplierGroups.Add((3, 5_000 + made));
        }

        var plan = Plan(company, Line(item: "160508", vendor: "91000020"), Line(item: "160601", vendor: "91000020"));

        plan.NewSupplierGroups.ShouldBeEmpty();
        Remarks(plan, "supplier_group_limit").ShouldHaveSingleItem().Severity.ShouldBe(ReadSeverity.Warning);
        plan.RowsLoaded.ShouldBe(2);
    }

    [Fact]
    public void Loading_the_same_list_again_adds_no_manufacturer_to_an_item_and_no_group_to_a_supplier()
    {
        var before = WithGroups();
        string[][] rows =
        [
            Line(item: "160508", vendor: "91000020"),
            Line(item: "160601", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
        ];

        var first = Plan(before, rows);
        first.NewItemManufacturers.Count.ShouldBe(2);
        first.NewSupplierGroups.Count.ShouldBe(4);

        var second = Plan(Apply(before, first), rows);

        second.NewItemManufacturers.ShouldBeEmpty();
        second.NewSupplierGroups.ShouldBeEmpty();
        (second.ItemManufacturersExisting, second.SupplierGroupsExisting).ShouldBe((2, 4));
    }

    // ---- One list of IDs: a manufacturer is a supplier of the Manufacturer category ----

    [Fact]
    public void A_number_that_is_both_the_vendor_and_the_manufacturer_of_a_row_is_one_new_supplier_that_is_a_manufacturer()
    {
        var plan = Plan(Line(item: "160508", vendor: "29010420", vendorName: "NORTHWIND FLOW", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW", country: "Germany"));

        plan.NewRecords.ShouldHaveSingleItem().ShouldBe(new PlannedVendorRecord("29010420", "NORTHWIND FLOW", 2, IsManufacturer: true, CountryCode: "DE"));
        (plan.NewSuppliers.Count, plan.NewManufacturers.Count).ShouldBe((1, 1), "it is counted in each role the file gives it");
        plan.NewItemSuppliers.ShouldHaveSingleItem().Supplier.ShouldBe(new VendorRef("29010420", null));
        plan.NewSupplierManufacturers.ShouldBeEmpty("a manufacturer sells its own make: it needs no row for itself");
        var approval = plan.NewApprovals.ShouldHaveSingleItem();
        (Ref(approval.Supplier), Ref(approval.Manufacturer!.Value)).ShouldBe(("29010420", "29010420"), "it is approved for its own make");
        plan.NewItemManufacturers.ShouldHaveSingleItem().Manufacturer.ShouldBe(new VendorRef("29010420", null), "and it is one of the item's manufacturers");
        plan.RowsRefused.ShouldBe(0);
    }

    [Fact]
    public void A_manufacturer_that_is_its_own_vendor_is_loaded_again_without_adding_anything()
    {
        var before = new Company();
        var rows = new[] { Line(item: "160508", vendor: "29010420", vendorName: "NORTHWIND FLOW", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW") };

        var first = Plan(before, rows);
        var second = Plan(Apply(before, first), rows);

        second.NewRecords.ShouldBeEmpty();
        second.NewSupplierManufacturers.ShouldBeEmpty();
        second.NewApprovals.ShouldBeEmpty();
        second.NewItemManufacturers.ShouldBeEmpty();
        (second.SuppliersExisting, second.ManufacturersExisting, second.ApprovalsExisting, second.ItemManufacturersExisting).ShouldBe((1, 1, 1, 1));
        second.Remarks.Where(remark => remark.Code is not "item_added" and not "item_group_missing").ShouldBeEmpty();
    }

    [Fact]
    public void A_manufacturer_the_company_has_is_its_own_vendor_without_a_row_for_its_own_make_and_is_approved_for_it()
    {
        var company = new Company { Items = { Item(1, "160508") }, Manufacturers = { Maker(5, "29010420") } };

        var plan = Plan(company, Line(item: "160508", vendor: "29010420", manufacturer: "29010420"));

        plan.NewRecords.ShouldBeEmpty();
        plan.NewItemSuppliers.ShouldHaveSingleItem().Supplier.ShouldBe(new VendorRef("29010420", 5));
        plan.NewSupplierManufacturers.ShouldBeEmpty();
        plan.NewApprovals.ShouldHaveSingleItem().Manufacturer.ShouldBe(new VendorRef("29010420", 5));
        plan.NewItemManufacturers.ShouldHaveSingleItem().Manufacturer.ShouldBe(new VendorRef("29010420", 5));
        (plan.SuppliersExisting, plan.ManufacturersExisting, plan.RowsRefused).ShouldBe((1, 1, 0));
    }

    [Fact]
    public void A_manufacturer_found_by_its_name_that_is_the_vendor_of_the_row_is_its_own_make_too()
    {
        var company = new Company { Manufacturers = { Maker(5, "29010420", "NORTHWIND FLOW") } };

        var plan = Plan(company, Line(vendor: "29010420", manufacturer: "", manufacturerName: "northwind flow"));

        plan.NewSupplierManufacturers.ShouldBeEmpty();
        plan.NewApprovals.ShouldHaveSingleItem().Manufacturer.ShouldBe(new VendorRef("29010420", 5));
    }

    [Fact]
    public void A_vendor_that_is_a_manufacturer_and_names_another_make_is_loaded_like_any_vendor_and_deals_in_the_other_make_only()
    {
        var company = new Company { Manufacturers = { Maker(5, "29010420", "NORTHWIND FLOW") } };

        var plan = Plan(
            company,
            Line(item: "160508", vendor: "29010420", manufacturer: "29010420"),
            Line(item: "160509", vendor: "29010420", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"));

        plan.NewSupplierManufacturers.Select(link => (Ref(link.Supplier), Ref(link.Manufacturer))).ShouldBe([("29010420#5", "29010421")]);
        plan.NewApprovals.Select(approval => (Ref(approval.Item), Ref(approval.Manufacturer!.Value))).ShouldBe([("160508", "29010420#5"), ("160509", "29010421")]);
        plan.NewRecords.ShouldHaveSingleItem().Key.ShouldBe("29010421");
        plan.RowsRefused.ShouldBe(0);
    }

    [Fact]
    public void A_vendor_that_is_a_manufacturer_is_a_vendor_whatever_the_row_says_about_the_manufacturer()
    {
        var company = new Company { Manufacturers = { Maker(5, "29010420") } };

        var plan = Plan(company, LocalLine(vendor: "29010420"), NoManufacturerLine(item: "160509", vendor: "29010420"));

        plan.RowsRefused.ShouldBe(0);
        plan.NewItemSuppliers.Count.ShouldBe(2);
        plan.NewApprovals.ShouldHaveSingleItem().Manufacturer.ShouldBeNull("local manufacture");
        plan.NewSupplierManufacturers.ShouldBeEmpty();
    }

    [Fact]
    public void A_manufacturer_number_that_is_the_id_of_a_supplier_of_another_category_leaves_its_rows_out_with_one_warning()
    {
        var company = new Company { Suppliers = { Supplier(3, "29010420", "ACME STOCKIST") } };

        var plan = Plan(
            company,
            Line(item: "160508", vendor: "91000020", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160509", vendor: "91000020", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160510", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"));

        (plan.RowsRefused, plan.RowsLoaded).ShouldBe((2, 1));
        plan.NewRecords.Select(record => record.Key).ShouldBe(["91000021", "29010421"], "nothing is added for the rows that are left out");
        plan.NewItems.Select(item => item.Key).ShouldBe(["160510"]);
        var remark = Remarks(plan, "manufacturer_is_supplier").ShouldHaveSingleItem();
        (remark.Row, remark.Number, remark.Severity).ShouldBe((2, "29010420", ReadSeverity.Warning));
        remark.Message.ShouldContain("2 rows");
        remark.Message.ShouldContain("Manufacturer");
    }

    [Fact]
    public void A_vendor_that_is_its_own_manufacturer_but_is_a_supplier_of_another_category_is_left_out_too()
    {
        var company = new Company { Suppliers = { Supplier(3, "29010420", "NORTHWIND FLOW") } };

        var plan = Plan(company, Line(vendor: "29010420", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"));

        plan.RowsRefused.ShouldBe(1);
        plan.NewApprovals.ShouldBeEmpty();
        Remarks(plan, "manufacturer_is_supplier").ShouldHaveSingleItem();
    }

    [Fact]
    public void A_number_the_file_gives_as_a_vendor_on_one_row_and_as_a_manufacturer_on_another_is_one_new_manufacturer()
    {
        var plan = Plan(
            Line(item: "160508", vendor: "91000020", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW", country: "Germany"),
            Line(item: "160509", vendor: "29010420", vendorName: "NORTHWIND FLOW", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS", country: "Italy"));

        plan.NewRecords.Select(record => (record.Key, record.IsManufacturer, record.CountryCode)).ShouldBe([("91000020", false, (string?)null), ("29010420", true, "DE"), ("29010421", true, "IT")]);
        plan.NewRecords.Select(record => record.Key).ShouldBeUnique("one number is never made twice");
        plan.NewSupplierManufacturers.Select(link => (Ref(link.Supplier), Ref(link.Manufacturer))).ShouldBe([("91000020", "29010420"), ("29010420", "29010421")]);
    }

    [Fact]
    public void A_new_vendor_the_file_also_names_as_a_manufacturer_is_made_a_manufacturer_even_when_the_row_that_says_so_is_left_out()
    {
        var company = new Company { Items = { Item(2, "160509", active: false) } };

        var plan = Plan(
            company,
            Line(item: "160508", vendor: "29010420", vendorName: "NORTHWIND FLOW", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
            Line(item: "160509", vendor: "91000020", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"));

        plan.RowsRefused.ShouldBe(1);
        plan.NewRecords.Single(record => record.Key == "29010420").IsManufacturer.ShouldBeTrue("a later list would otherwise find a plain supplier by that number, which a person would have to give the category");
        plan.NewRecords.Select(record => record.Key).ShouldBeUnique();
    }

    [Fact]
    public void A_number_given_two_names_as_a_vendor_and_as_a_manufacturer_is_added_once_under_the_vendors_name_and_marked_to_check()
    {
        var plan = Plan(Line(vendor: "29010420", vendorName: "NORTHWIND FLOW LLC", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW INC"));

        plan.NewRecords.ShouldHaveSingleItem().Name.ShouldBe("NORTHWIND FLOW LLC");
        var remark = Remarks(plan, "record_name_differs").ShouldHaveSingleItem();
        (remark.Number, remark.Severity).ShouldBe(("29010420", ReadSeverity.Check));

        var same = Plan(Line(vendor: "29010420", vendorName: "Northwind Flow", manufacturer: "29010420", manufacturerName: "NORTHWIND  FLOW"));
        Remarks(same, "record_name_differs").ShouldBeEmpty();
    }

    [Fact]
    public void A_manufacturer_the_person_may_not_see_as_a_supplier_is_still_found_as_a_manufacturer_by_any_row()
    {
        var company = new Company { Manufacturers = { new ExistingVendorSupplier(5, "29010420", "NORTHWIND FLOW", IsActive: true, Reachable: false, IsManufacturer: true, NormalizedAliases: []) } };

        var plan = Plan(company, Line(vendor: "91000020", manufacturer: "29010420"), Line(item: "160509", vendor: "29010420", manufacturer: "29010420"));

        (plan.RowsRefused, plan.RowsLoaded).ShouldBe((1, 1), "only the row that names it as the vendor is out of reach");
        Remarks(plan, "supplier_not_reachable").ShouldHaveSingleItem().Row.ShouldBe(3);
        plan.NewSupplierManufacturers.ShouldHaveSingleItem().Manufacturer.ShouldBe(new VendorRef("29010420", 5));
    }

    [Fact]
    public void The_suppliers_to_make_are_one_each_in_the_order_of_the_row_that_first_names_them()
    {
        var plan = Plan(
            Line(item: "160508", vendor: "91000021", vendorName: "BETA PUMPS", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
            Line(item: "160509", vendor: "91000020", manufacturer: "29010420"),
            Line(item: "160510", vendor: "29010420", vendorName: "NORTHWIND FLOW", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"));

        plan.NewRecords.Select(record => (record.Key, record.IsManufacturer, record.Row)).ShouldBe([("91000021", false, 2), ("29010421", true, 2), ("91000020", false, 3), ("29010420", true, 3)]);
        plan.NewRecords.Select(record => record.Key).ShouldBeUnique();
    }

    [Fact]
    public void Loading_a_list_that_gives_numbers_as_both_adds_nothing_the_second_time()
    {
        var before = new Company();
        var rows = new[]
        {
            Line(item: "160508", vendor: "91000020", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"),
            Line(item: "160509", vendor: "29010420", vendorName: "NORTHWIND FLOW", manufacturer: "29010421", manufacturerName: "SOUTHWIND PUMPS"),
            Line(item: "160509", vendor: "29010420", vendorName: "NORTHWIND FLOW", manufacturer: "29010420", manufacturerName: "NORTHWIND FLOW"),
        };

        var first = Plan(before, rows);
        var second = Plan(Apply(before, first), rows);

        second.NewRecords.ShouldBeEmpty();
        second.NewItemSuppliers.ShouldBeEmpty();
        second.NewSupplierManufacturers.ShouldBeEmpty();
        second.NewApprovals.ShouldBeEmpty();
        second.NewItemManufacturers.ShouldBeEmpty();
    }
}
