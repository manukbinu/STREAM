using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The loading of a customer's approved vendor list (<c>POST /api/v1/operations/suppliers/import</c>) through real HTTP, on the real database: suppliers whose ID is the vendor number, the
/// manufacturers with their IDs, the items the list names, and what each supplier is approved for on each. The list is checked first and saved all or nothing, only adds, and leaves out the
/// vendors it is told to. The files are built in code with made-up vendors.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class SupplierImportTests(PlatformFixture platform)
{
    private const string Import = "/api/v1/operations/suppliers/import";
    private const string Suppliers = "/api/v1/operations/suppliers";
    private const string Items = "/api/v1/procurement/items";
    private const string Groups = "/api/v1/procurement/product-groups";
    private const string Since = "2026-03-01";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Records(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page),
        .. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
    ];

    private sealed record World(AdminPerson Person, long Company, long Branch);

    private async Task<World> SetUpAsync()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var branch = (await person.MakeBranchAsync(company)).Id();
        return new World(person, company, branch);
    }

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static async Task<JsonElement> CreateAsync(World world, string url, object body)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> ReadAsync(World world, string url)
    {
        using var response = await world.Person.GetAsync(url, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> SaveAsync(World world, string url, long id, object body)
    {
        using var response = await world.Person.PutAsync(At(url, id), body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<List<JsonElement>> PagedAsync(World world, string url)
    {
        var rows = new List<JsonElement>();
        for (var page = 1; ; page++)
        {
            var answer = await ReadAsync(world, $"{url}{(url.Contains('?', StringComparison.Ordinal) ? '&' : '?')}status=all&pageSize=200&page={page}");
            rows.AddRange(answer.GetProperty("items").EnumerateArray());
            if (answer.GetProperty("items").GetArrayLength() == 0 || rows.Count >= answer.GetProperty("totalCount").GetInt32())
            {
                return rows;
            }
        }
    }

    // ---- the files ---------------------------------------------------------------------------------------------------------------

    private static object?[] Head => ["Product Group Number", "Product Group Description", "Vendor Number", "Vendor Name", "Manufacture Number", "Manufacture name", "Manufacture Country", "Remarks"];

    private static object?[] Row(string item, string description, string vendor, string vendorName, string? makerNumber, string? maker, string? country = null, string? remarks = null) =>
        [item, description, vendor, vendorName, makerNumber, maker, country, remarks];

    private static object?[] Local(string item, string description, string vendor, string vendorName, string? remarks = null) =>
        Row(item, description, vendor, vendorName, null, "( LOCAL MANUFACTURE )", null, remarks);

    private static byte[] List(params object?[][] rows) => SampleFiles.Xlsx(("Vendors", [.. rows.Select(row => (IReadOnlyList<object?>)row)]));

    /// <summary>The list most of these tests load: two items, three vendors (one of them the company itself), three manufacturers and a vendor that makes its own.</summary>
    private static byte[] Sample() => List(
        Head,
        Row("122010", "COOLING UNITS - WALL", "91000020", "Falcon Technical Services Company", "29010420", "NORTHWIND CONTROLS CORP.", "Italy"),
        Row("122010", "COOLING UNITS - WALL", "91000020", "Falcon Technical Services Company", "29007034", "NORTHWIND CONTROLS CORPORATION", "Italy", "Migrated"),
        Local("122010", "COOLING UNITS - WALL", "91070167", "Dunes Manufacturing", "Ref SQM# WS100000001"),
        Row("122020", "COOLING PACKAGES & RELATED GEAR", "91000020", "Falcon Technical Services Company", "29010420", "NORTHWIND CONTROLS CORP.", "Italy"),
        Row("122020", "COOLING PACKAGES & RELATED GEAR", "91010452", "Our Own Company Development", "29038446", "SEOUL VALVE CO., LTD.", "South Korea"));

    private async Task<HttpResponseMessage> SendAsync(AdminPerson person, World world, byte[]? content, string leaveOut, bool commit, bool withBranch = true, string name = "list.xlsx")
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Import}?commit={(commit ? "true" : "false")}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", person.Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        if (withBranch)
        {
            request.Headers.Add(ErpHeaders.BranchId, world.Branch.ToString(CultureInfo.InvariantCulture));
        }

        var form = new MultipartFormDataContent();
        if (content is not null)
        {
            form.Add(new ByteArrayContent(content), "file", name);
        }

        form.Add(new StringContent(leaveOut), "leaveOut");
        request.Content = form;
        return await client.SendAsync(request, Ct);
    }

    private async Task<JsonElement> LoadAsync(World world, byte[] content, bool commit, string leaveOut = "")
    {
        using var response = await SendAsync(world.Person, world, content, leaveOut, commit);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static (int Added, int Existing) Count(JsonElement result, string kind) =>
        (result.GetProperty(kind).GetProperty("added").GetInt32(), result.GetProperty(kind).GetProperty("existing").GetInt32());

    private static string[] RemarkCodes(JsonElement result) => [.. result.GetProperty("remarks").EnumerateArray().Select(remark => remark.Text("code")!)];

    /// <summary>The manufacturers of the company: the suppliers of its Manufacturer category (docs/adr/0063).</summary>
    private static async Task<List<JsonElement>> ManufacturersAsync(World world) =>
        await PagedAsync(world, $"{Suppliers}?supplierCategoryId={(await MakerKit.CategoryAsync(world.Person, world.Company, world.Branch)).ToString(CultureInfo.InvariantCulture)}");

    /// <summary>The suppliers that are not manufacturers.</summary>
    private static async Task<List<JsonElement>> VendorsAsync(World world) =>
        [.. (await PagedAsync(world, Suppliers)).Where(row => row.IsNull("supplierCategoryId"))];

    private static async Task<JsonElement> ByCodeAsync(World world, string url, string code) => (await PagedAsync(world, url)).Single(row => row.Text("code") == code);

    private static List<string> CodesOf(IEnumerable<JsonElement> rows) => [.. rows.Select(row => row.Text("code")!).Order(StringComparer.Ordinal)];

    // ---- checking and loading -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Checking_a_list_says_what_loading_it_would_do_and_saves_nothing()
    {
        var world = await SetUpAsync();
        var main = await CreateAsync(world, Groups, new { level = "main", number = "12", description = "Air conditioning" });
        await CreateAsync(world, Groups, new { level = "sub", number = "1220", description = "A/C", parentId = main.Id() });
        await CreateAsync(world, Items, new { code = "122010", name = "Mine" });

        var result = await LoadAsync(world, Sample(), commit: false, leaveOut: "91010452");

        result.GetProperty("committed").GetBoolean().ShouldBeFalse();
        (result.GetProperty("rowsRead").GetInt32(), result.GetProperty("rowsLeftOut").GetInt32(), result.GetProperty("rowsRefused").GetInt32()).ShouldBe((5, 1, 0));
        Count(result, "suppliers").ShouldBe((2, 0));
        Count(result, "manufacturers").ShouldBe((2, 0));
        Count(result, "items").ShouldBe((1, 1));
        Count(result, "itemSuppliers").ShouldBe((3, 0));
        Count(result, "supplierManufacturers").ShouldBe((2, 0));
        Count(result, "approvals").ShouldBe((4, 0));
        Count(result, "itemManufacturers").ShouldBe((3, 0));
        Count(result, "supplierGroups").ShouldBe((4, 0));
        RemarkCodes(result).ShouldContain("item_added");
        RemarkCodes(result).ShouldContain("vendor_left_out");

        // Nothing was saved, and nothing is remembered.
        (await PagedAsync(world, Suppliers)).ShouldBeEmpty("neither vendors nor the manufacturers, which are suppliers too");
        (await ManufacturersAsync(world)).ShouldBeEmpty();
        (await PagedAsync(world, Items)).Select(item => item.Text("code")).ShouldBe(["122010"]);
        (await ReadAsync(world, $"{Import}/left-out")).GetProperty("vendors").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Loading_a_list_makes_the_suppliers_manufacturers_and_items_it_names_and_what_each_supplier_is_approved_for_and_loading_it_again_adds_nothing()
    {
        var world = await SetUpAsync();
        var main = await CreateAsync(world, Groups, new { level = "main", number = "12", description = "Air conditioning" });
        var sub = await CreateAsync(world, Groups, new { level = "sub", number = "1220", description = "A/C", parentId = main.Id() });
        var mine = await CreateAsync(world, Items, new { code = "122010", name = "Mine" });

        var done = await LoadAsync(world, Sample(), commit: true, leaveOut: "91010452");
        done.GetProperty("committed").GetBoolean().ShouldBeTrue();
        Count(done, "suppliers").ShouldBe((2, 0));
        Count(done, "approvals").ShouldBe((4, 0));
        Count(done, "itemManufacturers").ShouldBe((3, 0));
        Count(done, "supplierGroups").ShouldBe((4, 0));

        // The suppliers: the vendor number is the supplier ID, switched on, in the branch the list was loaded in, with the vendor's name as the list gives it.
        var suppliers = await VendorsAsync(world);
        CodesOf(suppliers).ShouldBe(["91000020", "91070167"]);
        var united = suppliers.Single(row => row.Text("code") == "91000020");
        united.Text("name").ShouldBe("Falcon Technical Services Company");
        united.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        united.GetProperty("branchId").GetInt64().ShouldBe(world.Branch);

        // The manufacturers: the number is the ID, and each is a supplier of the Manufacturer category, in the same branch.
        var makers = await ManufacturersAsync(world);
        CodesOf(makers).ShouldBe(["29007034", "29010420"]);
        var carrier = makers.Single(row => row.Text("code") == "29010420");
        carrier.Text("name").ShouldBe("NORTHWIND CONTROLS CORP.");
        carrier.Text("supplierCategory").ShouldBe("Manufacturer");
        carrier.GetProperty("branchId").GetInt64().ShouldBe(world.Branch);
        carrier.GetProperty("isActive").GetBoolean().ShouldBeTrue();

        // The items: the one the company had is as it was; the other is made under the sub group its number starts with.
        var items = await PagedAsync(world, Items);
        // The item the list adds takes the company's next own ID (after the pattern of the ones it has), and keeps the list's number as its product group ID.
        CodesOf(items).ShouldBe(["122010", "122011"]);
        (await ReadAsync(world, At(Items, mine.Id()))).Text("name").ShouldBe("Mine");
        var made = items.Single(row => row.Text("productGroupCode") == "122020");
        made.Text("code").ShouldBe("122011");
        made.Text("name").ShouldBe("COOLING PACKAGES & RELATED GEAR");
        made.GetProperty("productGroupId").GetInt64().ShouldBe(sub.Id());

        // What the supplier deals in, and what it is named for, and what it is approved for there.
        var supplier = await ReadAsync(world, At(Suppliers, united.Id()));
        supplier.GetProperty("manufacturerIds").EnumerateArray().Select(id => id.GetInt64()).ShouldBe(makers.Select(row => row.Id()), ignoreOrder: true);
        supplier.GetProperty("items").EnumerateArray().Select(item => item.Text("code")).ShouldBe(["122010", "122011"]);
        var onMine = (await ReadAsync(world, At(Items, mine.Id()))).GetProperty("suppliers").EnumerateArray().OrderBy(row => row.Text("code"), StringComparer.Ordinal).ToArray();
        onMine.Select(row => row.Text("code")).ShouldBe(["91000020", "91070167"]);
        var approvedUnited = onMine[0].GetProperty("approvals").EnumerateArray().ToArray();
        approvedUnited.Select(approval => approval.Text("manufacturer")).ShouldBe(["29007034 · NORTHWIND CONTROLS CORPORATION", "29010420 · NORTHWIND CONTROLS CORP."]);
        approvedUnited.Select(approval => approval.Text("remarks")).ShouldBe(["Migrated", null]);
        var approvedDunes = onMine[1].GetProperty("approvals").EnumerateArray().Single();
        approvedDunes.GetProperty("manufacturerId").ValueKind.ShouldBe(JsonValueKind.Null, "local manufacture is no manufacturer");
        approvedDunes.Text("remarks").ShouldBe("Ref SQM# WS100000001");

        // Every manufacturer the list names for an item is one of the item's, whichever vendor names it; local manufacture is none.
        (await ReadAsync(world, At(Items, mine.Id()))).GetProperty("manufacturers").EnumerateArray().Select(maker => maker.Text("name"))
            .ShouldBe(["29007034 · NORTHWIND CONTROLS CORPORATION", "29010420 · NORTHWIND CONTROLS CORP."]);
        (await ReadAsync(world, At(Items, made.Id()))).GetProperty("manufacturers").EnumerateArray().Select(maker => maker.Text("name")).ShouldBe(["29010420 · NORTHWIND CONTROLS CORP."]);

        // A supplier deals in the sub group and the main group the numbers of its items start with, whether or not it makes anything.
        supplier.GetProperty("productGroupIds").EnumerateArray().Select(id => id.GetInt64()).ShouldBe([main.Id(), sub.Id()], ignoreOrder: true);
        (await ReadAsync(world, At(Suppliers, suppliers.Single(row => row.Text("code") == "91070167").Id()))).GetProperty("productGroupIds").EnumerateArray()
            .Select(id => id.GetInt64()).ShouldBe([main.Id(), sub.Id()], ignoreOrder: true);

        // The vendors left out are remembered for the next time, and loading the same list again adds nothing.
        (await ReadAsync(world, $"{Import}/left-out")).GetProperty("vendors").EnumerateArray().Select(vendor => vendor.GetString()).ShouldBe(["91010452"]);
        var again = await LoadAsync(world, Sample(), commit: true, leaveOut: "91010452");
        foreach (var kind in new[] { "suppliers", "manufacturers", "items", "itemSuppliers", "supplierManufacturers", "approvals", "itemManufacturers", "supplierGroups" })
        {
            Count(again, kind).Added.ShouldBe(0, kind);
        }

        Count(again, "itemManufacturers").Existing.ShouldBe(3);
        Count(again, "supplierGroups").Existing.ShouldBe(4);

        Count(again, "suppliers").Existing.ShouldBe(2);
        (await PagedAsync(world, Suppliers)).Count.ShouldBe(4, "two vendors and two manufacturers, as before");
    }

    [Fact]
    public async Task What_the_company_has_already_is_never_changed_and_a_supplier_that_gains_items_moves_its_version_so_an_old_window_cannot_undo_the_load()
    {
        var world = await SetUpAsync();
        var supplier = await CreateAsync(world, Suppliers, new { code = "91000020", name = "Our own name for the vendor", activeFrom = Since });
        var maker = await MakerKit.MakeAsync(world.Person, world.Company, world.Branch, "Carrier, as we call it", "29010420", "US");

        var result = await LoadAsync(world, Sample(), commit: true, leaveOut: "91010452");

        Count(result, "suppliers").ShouldBe((1, 1));
        Count(result, "manufacturers").ShouldBe((1, 1));
        var after = await ReadAsync(world, At(Suppliers, supplier.Id()));
        after.Text("name").ShouldBe("Our own name for the vendor");
        (await ReadAsync(world, At(Suppliers, maker.Id()))).Text("name").ShouldBe("Carrier, as we call it");
        after.GetProperty("items").GetArrayLength().ShouldBe(2, "it gained the items it is named for");

        // A window of the supplier that was open before the load is out of date, and its save is refused rather than taking away what the load added.
        using var stale = await world.Person.PutAsync(
            At(Suppliers, supplier.Id()),
            new { code = "91000020", name = "Our own name for the vendor", activeFrom = Since, version = supplier.Version(), itemIds = Array.Empty<long>(), manufacturerIds = Array.Empty<long>() },
            world.Company,
            world.Branch);
        await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
    }

    [Fact]
    public async Task Manufacturers_that_share_a_name_are_made_apart_by_their_numbers_and_one_the_company_has_is_found_by_its_other_name_when_the_list_gives_no_number()
    {
        var world = await SetUpAsync();
        var comem = await MakerKit.MakeAsync(world.Person, world.Company, world.Branch, "COMEM S.p.A.", aliases: ["COMEM"]);

        var result = await LoadAsync(
            world,
            List(
                Head,
                Row("122010", "Valves", "91000020", "Falcon", "29033926", "TWINFLOW CONTROLS INTERNATIONAL, INC", "United States"),
                Row("122010", "Valves", "91000020", "Falcon", "29035265", "TWINFLOW CONTROLS INTERNATIONAL, INC", "France"),
                Row("122020", "Pumps", "91000020", "Falcon", null, "comem")),
            commit: true);

        Count(result, "manufacturers").ShouldBe((2, 1));
        var makers = await ManufacturersAsync(world);
        makers.Where(row => row.Text("name") == "TWINFLOW CONTROLS INTERNATIONAL, INC").Select(row => row.Text("code")).ShouldBe(["29033926", "29035265"], ignoreOrder: true);
        var supplier = await ByCodeAsync(world, Suppliers, "91000020");
        (await ReadAsync(world, At(Suppliers, supplier.Id()))).GetProperty("manufacturerIds").EnumerateArray().Select(id => id.GetInt64()).ShouldContain(comem.Id());
    }

    [Fact]
    public async Task A_manufacturer_number_that_is_the_ID_of_a_supplier_of_another_category_leaves_its_rows_out_with_a_warning_and_the_vendor_that_is_its_own_manufacturer_is_one_record()
    {
        var world = await SetUpAsync();
        var stockist = await CreateAsync(world, Suppliers, new { code = "29010420", name = "Carrier Stockists", activeFrom = Since });

        var result = await LoadAsync(
            world,
            List(
                Head,
                Row("122010", "Valves", "91000020", "Falcon", "29010420", "Carrier"),
                Row("122020", "Pumps", "29033926", "Twinflow Controls", "29033926", "Twinflow Controls", "United States")),
            commit: true);

        RemarkCodes(result).ShouldContain("manufacturer_is_supplier");
        result.GetProperty("rowsRefused").GetInt32().ShouldBe(1);
        Count(result, "suppliers").ShouldBe((1, 0), "the vendor that is its own manufacturer; the vendor of the refused row is not made");
        Count(result, "manufacturers").ShouldBe((1, 0));
        (await ReadAsync(world, At(Suppliers, stockist.Id()))).GetProperty("isManufacturer").GetBoolean().ShouldBeFalse("the import changes nothing the company has");

        // A number that is both a vendor and a manufacturer is one supplier, of the Manufacturer category, that deals in no row of its own make and is approved for it.
        var twinflow = (await ManufacturersAsync(world)).Single();
        twinflow.Text("code").ShouldBe("29033926");
        var window = await ReadAsync(world, At(Suppliers, twinflow.Id()));
        window.GetProperty("manufacturerIds").GetArrayLength().ShouldBe(0, "a manufacturer never lists itself");
        window.GetProperty("items").EnumerateArray().Single().GetProperty("approvals").EnumerateArray().Single().Text("manufacturer").ShouldBe(MakerKit.Label("29033926", "Twinflow Controls"));
        window.GetProperty("madeItems").EnumerateArray().Select(row => row.Text("code")).ShouldBe(["ITM-00001"], "the item the one loaded row names, which it makes");
        (await VendorsAsync(world)).Select(row => row.Text("code")).ShouldBe(["29010420"], "only the stockist the company made is a plain supplier");
    }

    // ---- who may, and what is refused -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Loading_a_list_takes_the_rights_to_add_what_it_adds_and_to_change_what_it_names_and_checking_says_so_too()
    {
        var world = await SetUpAsync();
        var buyer = await AdminPerson.CreateAsync(platform, [.. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page)]);
        buyer.UseCompany(world.Company);
        buyer.AddBranch(world.Company, world.Branch);

        foreach (var commit in new[] { false, true })
        {
            using var refused = await SendAsync(buyer, world, Sample(), "91010452", commit);
            var problem = await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
            problem.Text("detail")!.ShouldContain("you may not add items");
        }

        // The manufacturers the list adds are suppliers: the right to add suppliers is the one that covers them, and no other is asked for.
        buyer.Allow(PermissionCodes.Procurement.Basic.Items.Item.Create);
        using (var allowed = await SendAsync(buyer, world, Sample(), "91010452", commit: true))
        {
            allowed.StatusCode.ShouldBe(HttpStatusCode.OK, await allowed.Content.ReadAsStringAsync(Ct));
        }

        // What it names on an item the company had before, and on a supplier it had before, is changing them.
        var item = await CreateAsync(world, Items, new { code = "122090", name = "Had before" });
        var later = List(Head, Row("122090", "Had before", "91099999", "A new vendor", "29010420", "NORTHWIND CONTROLS CORP."));
        using (var changes = await SendAsync(buyer, world, later, "", commit: true))
        {
            (await changes.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied")).Text("detail")!.ShouldContain("you may not change items");
        }

        buyer.Allow(PermissionCodes.Procurement.Basic.Items.Item.Edit);
        using var changed = await SendAsync(buyer, world, later, "", commit: true);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        (await ReadAsync(world, At(Items, item.Id()))).GetProperty("suppliers").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task A_list_is_refused_without_a_branch_without_a_file_for_a_file_that_is_not_an_Excel_list_of_vendors_and_for_a_workbook_in_another_layout()
    {
        var world = await SetUpAsync();

        using (var noBranch = await SendAsync(world.Person, world, Sample(), "", commit: false, withBranch: false))
        {
            await noBranch.ProblemAsync(HttpStatusCode.BadRequest, "context.branch_required");
        }

        using (var missing = await SendAsync(world.Person, world, null, "", commit: false))
        {
            (await missing.ProblemAsync(HttpStatusCode.BadRequest, "supplier_import.missing")).FieldErrors("file").ShouldNotBeEmpty();
        }

        using (var text = await SendAsync(world.Person, world, "not a workbook"u8.ToArray(), "", commit: false, name: "list.xlsx"))
        {
            await text.ProblemAsync(HttpStatusCode.BadRequest, "supplier_import.unsupported_type");
        }

        using (var pdf = await SendAsync(world.Person, world, SampleFiles.Pdf(["Approved vendors"]), "", commit: false, name: "list.pdf"))
        {
            await pdf.ProblemAsync(HttpStatusCode.BadRequest, "supplier_import.unsupported_type");
        }

        var otherLayout = List(["Code", "Name", "Country"], ["A1", "Falcon", "AE"]);
        foreach (var commit in new[] { false, true })
        {
            using var other = await SendAsync(world.Person, world, otherLayout, "", commit);
            var problem = await other.ProblemAsync(HttpStatusCode.BadRequest, "supplier_import.layout_unknown");
            problem.FieldErrors("file").ShouldNotBeEmpty();
        }

        var tooMany = string.Join(' ', Enumerable.Range(10_000_000, 301).Select(number => number.ToString(CultureInfo.InvariantCulture)));
        using var many = await SendAsync(world.Person, world, Sample(), tooMany, commit: false);
        await many.ProblemAsync(HttpStatusCode.BadRequest, "supplier_import.too_many_left_out");

        (await PagedAsync(world, Suppliers)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_row_that_cannot_be_loaded_is_counted_and_said_and_the_others_are_loaded()
    {
        var world = await SetUpAsync();
        var result = await LoadAsync(
            world,
            List(
                Head,
                Row("122010", "Valves", "91000020", "Falcon", "29010420", "CARRIER"),
                Row("122010", "Valves", "", "A vendor with no number", "29010420", "CARRIER"),
                Row("122010", "Valves", "91000021", "A vendor with a number that is no ID", "29010420", "CARRIER"),
                Row("", "No item", "91000022", "Nobody", null, null)),
            commit: true);

        result.GetProperty("rowsRead").GetInt32().ShouldBe(4);
        result.GetProperty("rowsRefused").GetInt32().ShouldBe(2);
        Count(result, "suppliers").ShouldBe((2, 0));
        RemarkCodes(result).ShouldContain("row_no_vendor_number");
        RemarkCodes(result).ShouldContain("row_no_item_number");
        CodesOf(await VendorsAsync(world)).ShouldBe(["91000020", "91000021"]);
        CodesOf(await ManufacturersAsync(world)).ShouldBe(["29010420"], "the manufacturer of the row that is loaded");
    }

    // ---- the log ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_list_loaded_again_once_the_groups_exist_adds_them_to_the_suppliers_and_the_log_of_each_says_only_that()
    {
        var world = await SetUpAsync();
        await LoadAsync(world, Sample(), commit: true, leaveOut: "91010452");

        // The company has its groups now; the suppliers and the items are there already.
        var main = await CreateAsync(world, Groups, new { level = "main", number = "12", description = "Air conditioning" });
        await CreateAsync(world, Groups, new { level = "sub", number = "1220", description = "A/C", parentId = main.Id() });

        var seen = await ActivityWatch.DuringAsync(platform, async () =>
        {
            var again = await LoadAsync(world, Sample(), commit: true, leaveOut: "91010452");
            Count(again, "supplierGroups").ShouldBe((4, 0));
            Count(again, "itemManufacturers").ShouldBe((0, 3));
            Count(again, "suppliers").ShouldBe((0, 2));
        });

        // Each supplier says that it gained groups, by their numbers, and nothing else; no item gained anything.
        var entries = seen.Where(entry => entry.Entity == "Supplier").ToList();
        entries.Select(entry => entry.Description).ShouldBe(
            ["Added the groups of Supplier 'Falcon Technical Services Company' from a vendor list", "Added the groups of Supplier 'Dunes Manufacturing' from a vendor list"],
            ignoreOrder: true);
        foreach (var entry in entries)
        {
            entry.New!.Value.EnumerateObject().Select(property => property.Name).ShouldBe(["groups"], "it gained groups and nothing else");
            entry.New!.Value.GetProperty("groups").EnumerateArray().Select(group => group.GetString()).ShouldBe(["12", "1220"]);
        }

        seen.Count(entry => entry.Entity == "Item").ShouldBe(0);
    }

    [Fact]
    public async Task What_loading_a_list_makes_is_in_the_log_one_entry_each_and_an_items_entry_names_suppliers_and_manufacturers_by_their_IDs_only()
    {
        var world = await SetUpAsync();
        await CreateAsync(world, Items, new { code = "122010", name = "Mine" });

        var seen = await ActivityWatch.DuringAsync(platform, async () => await LoadAsync(world, Sample(), commit: true, leaveOut: "91010452"));

        seen.Count(entry => entry.Entity == "Supplier" && entry.Type == "Create").ShouldBe(4, "two vendors and two manufacturers, which are suppliers");
        seen.Count(entry => entry.Entity == "Manufacturer").ShouldBe(0, "there is no such thing but a supplier of the Manufacturer category");
        seen.Count(entry => entry.Entity == "Item" && entry.Type == "Create").ShouldBe(1);
        seen.Where(entry => entry.Type == "ModifySettings").ShouldHaveSingleItem().Description.ShouldContain("vendors");

        // The item the company had gained suppliers, and says so once; the one the load made says what it was made with, as an item made on its own form does.
        var itemEntries = seen.Where(entry => entry.Entity == "Item" && entry.Type == "Update").ToList();
        itemEntries.Select(entry => entry.Description).Order(StringComparer.Ordinal).ToList().ShouldBe(["Added the suppliers and manufacturers of Item 'COOLING PACKAGES & RELATED GEAR'", "Updated the suppliers and manufacturers of Item 'Mine'"]);
        var text = itemEntries.Single(entry => entry.Description.StartsWith("Updated", StringComparison.Ordinal)).Old!.Value.GetRawText()
            + itemEntries.Single(entry => entry.Description.StartsWith("Updated", StringComparison.Ordinal)).New!.Value.GetRawText();
        text.ShouldContain("91000020");
        text.ShouldContain("91000020: 29010420");
        text.ShouldContain("91070167: local");
        text.ShouldContain("29007034", Case.Sensitive, "the manufacturers the item gained are named by their IDs");
        text.ShouldNotContain("Dunes", Case.Insensitive);
        text.ShouldNotContain("Falcon Technical", Case.Insensitive);
    }

    // ---- size -----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_list_of_thousands_of_rows_is_checked_and_loaded_in_one_request_in_reasonable_time()
    {
        var world = await SetUpAsync();
        var rows = new List<object?[]> { Head };
        // Every item has as many suppliers as an item may have (200), and every supplier is named for fifteen items.
        for (var vendor = 0; vendor < 200; vendor++)
        {
            for (var item = 0; item < 15; item++)
            {
                rows.Add(Row($"{500000 + item}", $"Item {item}", $"{91000000 + vendor}", $"Vendor {vendor}", $"{29000000 + ((vendor + item) % 100)}", $"Maker {(vendor + item) % 100}", "Italy"));
            }
        }

        var file = List([.. rows]);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var checkedList = await LoadAsync(world, file, commit: false);
        var loaded = await LoadAsync(world, file, commit: true);
        var took = System.Diagnostics.Stopwatch.GetElapsedTime(started);

        Count(checkedList, "suppliers").ShouldBe((200, 0));
        Count(loaded, "suppliers").ShouldBe((200, 0));
        Count(loaded, "manufacturers").ShouldBe((100, 0));
        Count(loaded, "items").ShouldBe((15, 0));
        Count(loaded, "itemSuppliers").ShouldBe((3_000, 0));
        Count(loaded, "approvals").ShouldBe((3_000, 0));
        took.ShouldBeLessThan(TimeSpan.FromSeconds(60));
        (await LoadAsync(world, file, commit: true)).GetProperty("approvals").GetProperty("added").GetInt32().ShouldBe(0);
    }
}
