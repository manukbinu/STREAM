using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// A manufacturer is a supplier of the company's Manufacturer category (docs/adr/0063), through real HTTP on the real database: what the dropdown offers, who may be named as a manufacturer, what a
/// manufacturer does not list (itself), its other names, what protects it, who an enquiry for its items goes to, and what is shown of a supplier that is not one.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ManufacturersAreSuppliersTests(PlatformFixture platform)
{
    private const string Suppliers = "/api/v1/operations/suppliers";
    private const string Categories = "/api/v1/operations/supplier-categories";
    private const string Options = "/api/v1/procurement/manufacturers/options";
    private const string Items = "/api/v1/procurement/items";
    private const string Groups = "/api/v1/procurement/product-groups";
    private const string Settings = "/api/v1/operations/branch-settings";
    private const string Since = "2026-03-01";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Records(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page),
        .. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
        .. Records(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.Page),
        PermissionCodes.Operations.Settings.BranchSettings.Branches.View,
        PermissionCodes.Operations.Settings.BranchSettings.Branches.Edit,
    ];

    private sealed record World(AdminPerson Person, long Company, long First, long Second, long Category);

    private async Task<World> SetUpAsync()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var first = (await person.MakeBranchAsync(company)).Id();
        var second = (await person.MakeBranchAsync(company)).Id();
        return new World(person, company, first, second, await MakerKit.CategoryAsync(person, company, first));
    }

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static async Task<JsonElement> ReadAsync(World world, string url, long? branch = null)
    {
        using var response = await world.Person.GetAsync(url, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<string> RawAsync(World world, string url, long? branch = null)
    {
        using var response = await world.Person.GetAsync(url, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadAsStringAsync(Ct);
    }

    private static async Task<JsonElement> CreateAsync(World world, string url, object body, long? branch = null)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> RefusedPostAsync(World world, string url, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.First);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> RefusedPutAsync(World world, string url, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PutAsync(url, body, world.Company, world.First);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> PutAsync(World world, string url, object body)
    {
        using var response = await world.Person.PutAsync(url, body, world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static Task<JsonElement> MakerAsync(World world, string name, string? code = null, string? email = null, IEnumerable<string>? aliases = null, bool active = true, long? branch = null, object? more = null) =>
        MakerKit.MakeAsync(world.Person, world.Company, branch ?? world.First, name, code, email: email, aliases: aliases, active: active, more: more);

    private static Task<JsonElement> SupplierAsync(World world, string name, string? email = null, object? more = null, long? branch = null)
    {
        var body = new Dictionary<string, object?> { ["code"] = AdminNames.Code("SUP"), ["name"] = name, ["activeFrom"] = Since, ["email"] = email };
        foreach (var property in more?.GetType().GetProperties() ?? [])
        {
            body[property.Name] = property.GetValue(more);
        }

        return CreateAsync(world, Suppliers, body, branch);
    }

    /// <summary>A save of a supplier as its window sends it: what it says now, and what is changed.</summary>
    private static Task<JsonElement> SaveSupplierAsync(World world, JsonElement supplier, object? more = null) =>
        PutAsync(world, At(Suppliers, supplier.Id()), SupplierBody(supplier, more));

    private static Dictionary<string, object?> SupplierBody(JsonElement supplier, object? more = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["code"] = supplier.Text("code"),
            ["name"] = supplier.Text("name"),
            ["activeFrom"] = Since,
            ["supplierCategoryId"] = supplier.IsNull("supplierCategoryId") ? null : supplier.GetProperty("supplierCategoryId").GetInt64(),
            ["version"] = supplier.Version(),
        };
        foreach (var property in more?.GetType().GetProperties() ?? [])
        {
            body[property.Name] = property.GetValue(more);
        }

        return body;
    }

    private static Task<JsonElement> ItemAsync(World world, string code, object? more = null)
    {
        var body = new Dictionary<string, object?> { ["code"] = code, ["name"] = $"Item {code}" };
        foreach (var property in more?.GetType().GetProperties() ?? [])
        {
            body[property.Name] = property.GetValue(more);
        }

        return CreateAsync(world, Items, body);
    }

    private static async Task<JsonElement> SaveItemAsync(World world, JsonElement item, object more)
    {
        var body = new Dictionary<string, object?> { ["code"] = item.Text("code"), ["name"] = item.Text("name"), ["version"] = item.Version() };
        foreach (var property in more.GetType().GetProperties())
        {
            body[property.Name] = property.GetValue(more);
        }

        return await PutAsync(world, At(Items, item.Id()), body);
    }

    private static object[] Makes(params long[] makers) => [.. makers.Select(maker => new { manufacturerId = maker })];

    private static object Approval(long? manufacturerId, string? remarks = null) => new { manufacturerId, remarks };

    private static async Task<List<long>> OptionIdsAsync(World world, string query = "") =>
        [.. (await ReadAsync(world, $"{Options}{query}")).EnumerateArray().Select(option => option.Id())];

    private static async Task<List<JsonElement>> ListAsync(World world, string query) =>
        [.. (await ReadAsync(world, $"{Suppliers}?status=all&pageSize=200{query}")).GetProperty("items").EnumerateArray()];

    private static List<string> StringsOf(JsonElement record, string list) => [.. record.GetProperty(list).EnumerateArray().Select(value => value.GetString()!)];

    private static List<long> LongsOf(JsonElement record, string list) => [.. record.GetProperty(list).EnumerateArray().Select(value => value.GetInt64())];

    private static async Task BranchWiseAsync(World world)
    {
        var version = (await ReadAsync(world, Settings)).Version();
        await PutAsync(world, Settings, new { suppliers = true, version });
    }

    // ---- the Manufacturer category -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_company_starts_with_its_five_supplier_categories_and_the_Manufacturer_one_is_told_from_the_rest_by_the_server()
    {
        var world = await SetUpAsync();

        var options = (await ReadAsync(world, $"{Categories}/options")).EnumerateArray().ToList();
        options.Select(option => option.Text("code")).ShouldBe(["DISTRIBUTOR", "EXCLUSIVE", "LOCAL", "MANUFACTURER", "STOCKIST"]);
        options.ShouldAllBe(option => option.PropertyNames().Order(StringComparer.Ordinal).SequenceEqual(new[] { "code", "id", "isManufacturer", "name" }));
        options.Where(option => option.GetProperty("isManufacturer").GetBoolean()).Select(option => option.Text("code")).ShouldBe(["MANUFACTURER"]);
        options.Single(option => option.Text("code") == "MANUFACTURER").Id().ShouldBe(world.Category);

        // Another company has its own five.
        var other = (await world.Person.MakeCompanyAsync()).Id();
        world.Person.UseCompany(other);
        using var theirs = await world.Person.GetAsync($"{Categories}/options", other);
        var theirOptions = (await theirs.ReadJsonAsync()).EnumerateArray().Select(option => option.Id()).ToList();
        theirOptions.Count.ShouldBe(5);
        theirOptions.ShouldNotContain(world.Category);
    }

    [Fact]
    public async Task The_Manufacturer_category_cannot_be_deleted_switched_off_or_given_another_code_and_a_form_that_does_two_of_these_at_once_is_refused()
    {
        var world = await SetUpAsync();
        var row = (await ReadAsync(world, $"{Categories}?search=MANUFACTURER&status=all")).GetProperty("items").EnumerateArray().Single(category => category.Text("code") == "MANUFACTURER");
        var url = At(Categories, row.Id());
        object Form(string code, bool active = true, string? name = null) => new { code, name = name ?? row.Text("name"), remarks = row.Text("remarks"), isActive = active, version = row.Version() };

        // The code is the one thing that never changes; renaming and switching off in one save slips through none of the rules.
        (await RefusedPutAsync(world, url, Form("MAKER"), HttpStatusCode.Conflict, "supplier_category.code_locked")).FieldErrors("code").ShouldNotBeEmpty();
        await RefusedPutAsync(world, url, Form("MAKER", active: false), HttpStatusCode.Conflict, "supplier_category.code_locked");
        await RefusedPutAsync(world, url, Form("MANUFACTURER", active: false), HttpStatusCode.Conflict, "supplier_category.protected_active");

        using var off = await world.Person.PostAsync($"{url}/deactivate", null, world.Company, world.First);
        await off.ProblemAsync(HttpStatusCode.Conflict, "supplier_category.protected_active");
        using var delete = await world.Person.DeleteAsync(url, world.Company, world.First);
        await delete.ProblemAsync(HttpStatusCode.Conflict, "supplier_category.protected");

        // Its name may change, and the code may be written in other letters (the code compared is the same).
        var renamed = await PutAsync(world, url, Form("Manufacturer", name: "Manufacturers"));
        renamed.Text("name").ShouldBe("Manufacturers");
        (await MakerKit.CategoryAsync(world.Person, world.Company, world.First)).ShouldBe(row.Id());

        // Another category's code is free to change.
        var local = (await ReadAsync(world, $"{Categories}?search=LOCAL")).GetProperty("items").EnumerateArray().Single();
        var changed = await PutAsync(world, At(Categories, local.Id()), new { code = "HOME", name = local.Text("name"), remarks = local.Text("remarks"), isActive = true, version = local.Version() });
        changed.Text("code").ShouldBe("HOME");
    }

    // ---- who is a manufacturer, and who may be named as one -----------------------------------------------------------------------

    [Fact]
    public async Task The_manufacturer_options_name_only_suppliers_of_the_Manufacturer_category_by_search_and_by_ID_and_find_a_manufacturer_by_another_name()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "Carrier Controls", aliases: ["Carrier Intl"]);
        var elsewhere = await MakerAsync(world, "Carrier Elsewhere", branch: world.Second);
        var idle = await MakerAsync(world, "Carrier Idle", active: false);
        var stockist = await SupplierAsync(world, "Carrier Stockists", more: new { supplierCategoryId = (await ReadAsync(world, $"{Categories}/options")).EnumerateArray().Single(option => option.Text("code") == "STOCKIST").Id() });
        var plain = await SupplierAsync(world, "Carrier Plain Trading");

        // A manufacturer is found whichever branch keeps its record; a switched-off one is not offered by a search; a supplier that is no manufacturer never is.
        (await OptionIdsAsync(world, "?search=carrier")).ShouldBe([carrier.Id(), elsewhere.Id()], ignoreOrder: true);
        (await OptionIdsAsync(world, "?search=intl")).ShouldBe([carrier.Id()], "found by another name");
        (await OptionIdsAsync(world, $"?search={Uri.EscapeDataString(plain.Text("code")!)}")).ShouldBeEmpty("a plain supplier is not found by its ID");
        (await OptionIdsAsync(world, "?search=plain")).ShouldBeEmpty("nor by its name");

        // Named by ID, a form's own manufacturers are named whatever their status; nobody else is, whoever is asked for, so no other supplier's name can be read through the dropdown.
        (await OptionIdsAsync(world, $"?ids={idle.Id()},{carrier.Id()}")).ShouldBe([idle.Id(), carrier.Id()], ignoreOrder: true);
        (await OptionIdsAsync(world, $"?ids={plain.Id()},{stockist.Id()},{carrier.Id()}")).ShouldBe([carrier.Id()]);
        var raw = await RawAsync(world, $"{Options}?ids={plain.Id()},{stockist.Id()}&search=Carrier");
        raw.ShouldNotContain("Plain", Case.Insensitive);
        raw.ShouldNotContain("Stockists", Case.Insensitive);
    }

    [Fact]
    public async Task Only_an_active_manufacturer_can_be_newly_named_as_one_on_an_item_in_a_suppliers_list_or_in_an_approval_and_the_branch_that_keeps_it_does_not_matter()
    {
        var world = await SetUpAsync();
        await BranchWiseAsync(world);
        var live = await MakerAsync(world, "Live Maker");
        var inOtherBranch = await MakerAsync(world, "Other Branch Maker", branch: world.Second);
        var idle = await MakerAsync(world, "Idle Maker", active: false);
        var plain = await SupplierAsync(world, "Plain Trading");
        var supplier = await SupplierAsync(world, "Falcon Fittings", more: new { manufacturerIds = new[] { live.Id() } });

        // On an item.
        foreach (var refused in new[] { plain.Id(), idle.Id(), 123_456_789L })
        {
            (await RefusedPostAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Item", manufacturers = Makes(refused) }, HttpStatusCode.BadRequest, "item.manufacturer_unavailable")).FieldErrors("manufacturers").ShouldNotBeEmpty();
        }

        var item = await ItemAsync(world, "ITM-1", new { manufacturers = Makes(live.Id(), inOtherBranch.Id()), suppliers = new[] { new { supplierId = supplier.Id(), approvals = new[] { Approval(live.Id()) } } } });
        item.GetProperty("manufacturers").GetArrayLength().ShouldBe(2, "a manufacturer of another branch is accepted: it is found whichever branch keeps it");

        // In what a supplier is approved for on an item: a manufacturer it deals in, switched on.
        await RefusedPutAsync(world, At(Items, item.Id()), new { code = "ITM-1", name = item.Text("name"), version = item.Version(), suppliers = new[] { new { supplierId = supplier.Id(), approvals = new[] { Approval(live.Id()), Approval(plain.Id()) } } } }, HttpStatusCode.BadRequest, "item.approval_manufacturer_not_dealt");
        var current = await SaveSupplierAsync(world, supplier, new { manufacturerIds = new[] { live.Id() } });
        await RefusedPutAsync(world, At(Suppliers, supplier.Id()), SupplierBody(current, new { manufacturerIds = new[] { live.Id(), idle.Id() } }), HttpStatusCode.BadRequest, "supplier.manufacturer_unavailable");

        // In a supplier's list of what it deals in.
        foreach (var refused in new[] { plain.Id(), idle.Id(), 123_456_789L })
        {
            (await RefusedPutAsync(world, At(Suppliers, supplier.Id()), SupplierBody(current, new { manufacturerIds = new[] { refused } }), HttpStatusCode.BadRequest, "supplier.manufacturer_unavailable")).FieldErrors("manufacturerIds").ShouldNotBeEmpty();
        }

        var widened = await SaveSupplierAsync(world, current, new { manufacturerIds = new[] { live.Id(), inOtherBranch.Id() } });
        LongsOf(widened, "manufacturerIds").ShouldBe([live.Id(), inOtherBranch.Id()], ignoreOrder: true);

        // One it deals in that has been switched off since may stay, and so may an approval the item already has for it; a new approval for it is refused.
        await MakerKit.DeactivateAsync(world.Person, world.Company, world.First, live.Id());
        var kept = await SaveSupplierAsync(world, widened, new { manufacturerIds = new[] { live.Id(), inOtherBranch.Id() } });
        LongsOf(kept, "manufacturerIds").ShouldBe([live.Id(), inOtherBranch.Id()], ignoreOrder: true);
        var saved = await SaveItemAsync(world, item, new { manufacturers = Makes(live.Id(), inOtherBranch.Id()), suppliers = new[] { new { supplierId = supplier.Id(), approvals = new[] { Approval(live.Id()) } } } });
        saved.GetProperty("manufacturers").GetArrayLength().ShouldBe(2, "a manufacturer the item has may stay when it is switched off");

        var second = await ItemAsync(world, "ITM-2");
        (await RefusedPutAsync(world, At(Items, second.Id()), new { code = "ITM-2", name = second.Text("name"), version = second.Version(), suppliers = new[] { new { supplierId = supplier.Id(), approvals = new[] { Approval(live.Id()) } } } }, HttpStatusCode.BadRequest, "item.approval_manufacturer_unavailable")).FieldErrors("suppliers").ShouldNotBeEmpty();
        var approved = await SaveItemAsync(world, second, new { suppliers = new[] { new { supplierId = supplier.Id(), approvals = new[] { Approval(inOtherBranch.Id()) } } } });
        approved.GetProperty("suppliers").EnumerateArray().Single().GetProperty("approvals").GetArrayLength().ShouldBe(1, "a manufacturer of another branch is approved for all the same");
    }

    [Fact]
    public async Task A_manufacturer_lists_the_other_makes_it_deals_in_and_never_itself_and_is_approved_for_its_own_make_without_a_row()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "Carrier", "MFR-A");
        var harbour = await MakerAsync(world, "Harbour", "MFR-B");
        var falcon = await SupplierAsync(world, "Falcon Fittings");

        // Never itself: refused as soon as the supplier has an ID to be named by.
        (await RefusedPutAsync(world, At(Suppliers, carrier.Id()), SupplierBody(carrier, new { manufacturerIds = new[] { carrier.Id() } }), HttpStatusCode.BadRequest, "supplier.manufacturer_itself")).FieldErrors("manufacturerIds").ShouldNotBeEmpty();
        await RefusedPutAsync(world, At(Suppliers, carrier.Id()), SupplierBody(carrier, new { manufacturerIds = new[] { harbour.Id(), carrier.Id() } }), HttpStatusCode.BadRequest, "supplier.manufacturer_itself");

        // The other makes it deals in are its own list.
        var dealing = await SaveSupplierAsync(world, carrier, new { manufacturerIds = new[] { harbour.Id() } });
        LongsOf(dealing, "manufacturerIds").ShouldBe([harbour.Id()]);
        dealing.GetProperty("manufacturers").EnumerateArray().Select(row => row.Text("name")).ShouldBe([MakerKit.Label(harbour)]);

        // On an item it is approved for its own make, other makes it deals in, and local manufacture, and nothing it does not deal in.
        var item = await ItemAsync(world, "ITM-1", new { suppliers = new[] { new { supplierId = carrier.Id(), approvals = new[] { Approval(carrier.Id(), "Its own"), Approval(harbour.Id()), Approval(null) } } } });
        var approvals = item.GetProperty("suppliers").EnumerateArray().Single().GetProperty("approvals").EnumerateArray().ToList();
        approvals.Select(approval => approval.IsNull("manufacturerId") ? (long?)null : approval.GetProperty("manufacturerId").GetInt64()).ShouldBe([carrier.Id(), harbour.Id(), null], ignoreOrder: true);
        approvals.Single(approval => !approval.IsNull("manufacturerId") && approval.GetProperty("manufacturerId").GetInt64() == carrier.Id()).Text("manufacturer").ShouldBe(MakerKit.Label(carrier));
        await RefusedPutAsync(world, At(Items, item.Id()), new { code = "ITM-1", name = item.Text("name"), version = item.Version(), suppliers = new[] { new { supplierId = falcon.Id(), approvals = new[] { Approval(carrier.Id()) } } } }, HttpStatusCode.BadRequest, "item.approval_manufacturer_not_dealt");

        // The window of the item's supplier offers itself first, then the others it deals in; a supplier that is no manufacturer offers only what it lists.
        var offered = (await ReadAsync(world, $"{Items}/suppliers/{carrier.Id().ToString(CultureInfo.InvariantCulture)}/manufacturers")).EnumerateArray().ToList();
        offered.Select(option => option.Id()).ShouldBe([carrier.Id(), harbour.Id()]);
        offered.ShouldAllBe(option => option.PropertyNames().Order(StringComparer.Ordinal).SequenceEqual(new[] { "code", "countryCode", "id", "name" }));
        var stockist = await SaveSupplierAsync(world, falcon, new { manufacturerIds = new[] { harbour.Id() } });
        (await ReadAsync(world, $"{Items}/suppliers/{stockist.Id().ToString(CultureInfo.InvariantCulture)}/manufacturers")).EnumerateArray().Select(option => option.Id()).ShouldBe([harbour.Id()]);

        // A plain supplier is approved for a manufacturer only when it deals in it.
        var plainItem = await ItemAsync(world, "ITM-2", new { suppliers = new[] { new { supplierId = stockist.Id(), approvals = new[] { Approval(harbour.Id()) } } } });
        plainItem.GetProperty("suppliers").EnumerateArray().Single().GetProperty("approvals").GetArrayLength().ShouldBe(1);
        await RefusedPutAsync(world, At(Items, plainItem.Id()), new { code = "ITM-2", name = plainItem.Text("name"), version = plainItem.Version(), suppliers = new[] { new { supplierId = stockist.Id(), approvals = new[] { Approval(carrier.Id()) } } } }, HttpStatusCode.BadRequest, "item.approval_manufacturer_not_dealt");
    }

    // ---- other names ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Other_names_belong_to_manufacturers_alone_are_tidied_and_unique_among_manufacturers_names_and_other_names_and_a_list_left_out_is_left_as_it_is()
    {
        var world = await SetUpAsync();
        var comem = await MakerAsync(world, "COMEM", aliases: ["  Comem   S.p.A. ", "COMEM", "comem   s.p.a."]);
        StringsOf(comem, "aliases").ShouldBe(["Comem S.p.A."], "tidied, each once, and its own name is not another name");
        comem.GetProperty("isManufacturer").GetBoolean().ShouldBeTrue();

        // Another manufacturer cannot go by what one goes by: by its name, or by another name of it. Two may share a name, as their IDs tell them apart.
        var twin = await MakerAsync(world, "Comem");
        var problem = await RefusedPutAsync(world, At(Suppliers, twin.Id()), SupplierBody(twin, new { aliases = new[] { "COMEM S.P.A." } }), HttpStatusCode.Conflict, "supplier.alias_taken");
        problem.FieldErrors("aliases").ShouldNotBeEmpty();
        await RefusedPostAsync(world, Suppliers, await MakerKit.BodyAsync(world.Person, world.Company, world.First, "Expo", aliases: ["Comem"]), HttpStatusCode.Conflict, "supplier.alias_taken");
        var expo = await MakerAsync(world, "Expo Technologies", aliases: ["Expo UK"]);
        await RefusedPutAsync(world, At(Suppliers, comem.Id()), SupplierBody(comem, new { aliases = new[] { "expo technologies" } }), HttpStatusCode.Conflict, "supplier.alias_taken");
        await RefusedPutAsync(world, At(Suppliers, comem.Id()), SupplierBody(comem, new { aliases = new[] { "EXPO UK" } }), HttpStatusCode.Conflict, "supplier.alias_taken");

        // Left out, the list stays; a list replaces it; an empty list clears it.
        var kept = await SaveSupplierAsync(world, comem);
        StringsOf(kept, "aliases").ShouldBe(["Comem S.p.A."]);
        var replaced = await SaveSupplierAsync(world, kept, new { aliases = new[] { "COMEM Italy", "comem italy", "Comem Srl" } });
        StringsOf(replaced, "aliases").ShouldBe(["COMEM Italy", "Comem Srl"], ignoreOrder: true);
        (await OptionIdsAsync(world, "?search=italy")).ShouldBe([comem.Id()], "a customer's RFQ finds the manufacturer by another name");
        var cleared = await SaveSupplierAsync(world, replaced, new { aliases = Array.Empty<string>() });
        StringsOf(cleared, "aliases").ShouldBeEmpty();
        (await OptionIdsAsync(world, "?search=italy")).ShouldBeEmpty();

        // The names it went by can be taken by another manufacturer now.
        StringsOf(await SaveSupplierAsync(world, expo, new { aliases = new[] { "Comem Italy" } }), "aliases").ShouldBe(["Comem Italy"]);

        // At most twenty names of at most a hundred characters.
        var tooMany = (await RefusedPutAsync(world, At(Suppliers, cleared.Id()), SupplierBody(cleared, new { aliases = Enumerable.Range(1, 21).Select(number => $"Name {number}").ToArray() }), HttpStatusCode.BadRequest, "validation_failed")).FieldsOf();
        tooMany.ShouldContain("aliases");
        (await RefusedPutAsync(world, At(Suppliers, cleared.Id()), SupplierBody(cleared, new { aliases = new[] { new string('x', 101) } }), HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldNotBeEmpty();
        var twenty = await SaveSupplierAsync(world, cleared, new { aliases = Enumerable.Range(1, 20).Select(number => $"Name {number}").ToArray() });
        StringsOf(twenty, "aliases").Count.ShouldBe(20);
    }

    [Fact]
    public async Task A_supplier_that_is_not_a_manufacturer_has_no_other_names_and_an_empty_list_is_no_refusal()
    {
        var world = await SetUpAsync();
        var plain = await SupplierAsync(world, "Falcon Fittings");

        var problem = await RefusedPutAsync(world, At(Suppliers, plain.Id()), SupplierBody(plain, new { aliases = new[] { "Falcon" } }), HttpStatusCode.BadRequest, "supplier.aliases_need_manufacturer");
        problem.FieldErrors("aliases").ShouldNotBeEmpty();
        await RefusedPostAsync(world, Suppliers, new { code = AdminNames.Code("SUP"), name = "Another", activeFrom = Since, aliases = new[] { "Falcon" } }, HttpStatusCode.BadRequest, "supplier.aliases_need_manufacturer");

        var empty = await SaveSupplierAsync(world, plain, new { aliases = Array.Empty<string>() });
        StringsOf(empty, "aliases").ShouldBeEmpty();
        empty.GetProperty("isManufacturer").GetBoolean().ShouldBeFalse();

        // Given the category in the same save, the same names are allowed.
        var made = await SaveSupplierAsync(world, empty, new { supplierCategoryId = world.Category, aliases = new[] { "Falcon" } });
        made.GetProperty("isManufacturer").GetBoolean().ShouldBeTrue();
        StringsOf(made, "aliases").ShouldBe(["Falcon"]);
    }

    // ---- what protects a manufacturer ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_supplier_named_as_a_manufacturer_anywhere_cannot_be_deleted_or_moved_to_another_category_but_can_be_switched_off_and_its_other_names_do_not_count()
    {
        var world = await SetUpAsync();
        var stockist = (await ReadAsync(world, $"{Categories}/options")).EnumerateArray().Single(option => option.Text("code") == "STOCKIST").Id();
        var onItem = await MakerAsync(world, "Named On An Item");
        var inList = await MakerAsync(world, "In A List");
        var itself = await MakerAsync(world, "Approved For Itself");
        var named = await MakerAsync(world, "Only Other Names", aliases: ["Just A Name"]);
        var dealer = await SupplierAsync(world, "Dealer", more: new { manufacturerIds = new[] { inList.Id() } });
        var item = await ItemAsync(world, "ITM-1", new { manufacturers = Makes(onItem.Id()) });
        await ItemAsync(world, "ITM-2", new { suppliers = new[] { new { supplierId = itself.Id(), approvals = new[] { Approval(itself.Id()) } } } });

        foreach (var used in new[] { onItem, inList, itself })
        {
            using var delete = await world.Person.DeleteAsync(At(Suppliers, used.Id()), world.Company, world.First);
            var refused = await delete.ProblemAsync(HttpStatusCode.Conflict, "supplier.used_as_manufacturer");
            refused.FieldsOf().ShouldBeEmpty("a refusal of the supplier as a whole");

            // Moved to another category, or to none: refused. Kept in its own category: a save is no problem.
            var current = await ReadAsync(world, At(Suppliers, used.Id()));
            await RefusedPutAsync(world, At(Suppliers, used.Id()), SupplierBody(current, new { supplierCategoryId = stockist }), HttpStatusCode.Conflict, "supplier.used_as_manufacturer");
            await RefusedPutAsync(world, At(Suppliers, used.Id()), SupplierBody(current, new { supplierCategoryId = (long?)null }), HttpStatusCode.Conflict, "supplier.used_as_manufacturer");
            (await SaveSupplierAsync(world, current, new { name = used.Text("name") + " renamed" })).Text("supplierCategory").ShouldBe("MANUFACTURER · Manufacturer");

            // It can be switched off, and it stays what it is.
            var off = await MakerKit.DeactivateAsync(world.Person, world.Company, world.First, used.Id());
            off.GetProperty("isActive").GetBoolean().ShouldBeFalse();
            off.GetProperty("isManufacturer").GetBoolean().ShouldBeTrue();
        }

        // Nothing uses a manufacturer that has only other names: it may go.
        using (var gone = await world.Person.DeleteAsync(At(Suppliers, named.Id()), world.Company, world.First))
        {
            gone.StatusCode.ShouldBe(HttpStatusCode.NoContent, await gone.Content.ReadAsStringAsync(Ct));
        }

        // A supplier that is none moves between categories as it likes, and becomes a manufacturer by being given the category.
        var plain = await SupplierAsync(world, "Plain");
        var moved = await SaveSupplierAsync(world, plain, new { supplierCategoryId = stockist });
        moved.GetProperty("isManufacturer").GetBoolean().ShouldBeFalse();
        (await SaveSupplierAsync(world, moved, new { supplierCategoryId = world.Category })).GetProperty("isManufacturer").GetBoolean().ShouldBeTrue();
        (await OptionIdsAsync(world, "?search=plain")).ShouldBe([plain.Id()], "and is offered as one from then on");

        // Once nothing names the manufacturer any more, it can be deleted and its category changed.
        var cleared = await SaveItemAsync(world, item, new { manufacturers = Array.Empty<object>() });
        cleared.GetProperty("manufacturers").GetArrayLength().ShouldBe(0);
        var free = await ReadAsync(world, At(Suppliers, onItem.Id()));
        (await SaveSupplierAsync(world, free, new { supplierCategoryId = stockist })).GetProperty("isManufacturer").GetBoolean().ShouldBeFalse();
        using var deleted = await world.Person.DeleteAsync(At(Suppliers, onItem.Id()), world.Company, world.First);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync(Ct));
        dealer.Id().ShouldBeGreaterThan(0);
    }

    // ---- who an enquiry for an item goes to --------------------------------------------------------------------------------------------

    private sealed record Asked(string? Basis, List<string> Suppliers, List<long> Makers);

    private static async Task<Asked> AskedAsync(World world, JsonElement item, long? branch = null)
    {
        var answer = await ReadAsync(world, $"{At(Items, item.Id())}/suppliers", branch);
        answer.PropertyNames().Order(StringComparer.Ordinal).ShouldBe(["basis", "manufacturerSupplierIds", "suppliers"]);
        answer.GetProperty("suppliers").EnumerateArray().ShouldAllBe(supplier => supplier.PropertyNames().SequenceEqual(new[] { "id", "code" }), "a supplier is shown by its ID and nothing else");
        return new Asked(answer.Text("basis"), [.. answer.GetProperty("suppliers").EnumerateArray().Select(supplier => supplier.Text("code")!).Order(StringComparer.OrdinalIgnoreCase)], LongsOf(answer, "manufacturerSupplierIds"));
    }

    /// <summary>Who the item is asked of: where they were found, their IDs (in order), and which of them are the item's own manufacturers.</summary>
    private static async Task AssertAskedAsync(World world, JsonElement item, string? basis, IEnumerable<string> suppliers, IEnumerable<long> makers, long? branch = null)
    {
        var asked = await AskedAsync(world, item, branch);
        asked.Basis.ShouldBe(basis, item.Text("code"));
        asked.Suppliers.ShouldBe([.. suppliers.Order(StringComparer.OrdinalIgnoreCase)], item.Text("code"));
        asked.Makers.ShouldBe([.. makers.Order()], item.Text("code"));
    }

    [Fact]
    public async Task The_items_own_manufacturers_that_have_an_address_are_asked_beside_the_suppliers_it_names_or_the_ones_that_deal_in_its_makes_and_the_groups_only_when_nobody_is_left()
    {
        var world = await SetUpAsync();
        var main = await CreateAsync(world, Groups, new { level = "main", number = "12", description = "Air conditioning" });
        var sub = await CreateAsync(world, Groups, new { level = "sub", number = "1220", description = "Breathers", parentId = main.Id() });
        var withMail = await MakerAsync(world, "Maker With Mail", email: "sales@maker.example");
        var withContact = await MakerAsync(world, "Maker With Contact", more: new { contacts = new[] { new { name = "Sales", email = "contact@maker-contact.example" } } });
        var silent = await MakerAsync(world, "Silent Maker");
        var grouped = await SupplierAsync(world, "Group Supplier", more: new { productGroupIds = new[] { sub.Id() } });
        var dealer = await SupplierAsync(world, "Dealer Of The Silent", more: new { manufacturerIds = new[] { silent.Id() } });
        var named = await SupplierAsync(world, "Named Supplier");
        string Code(JsonElement supplier) => supplier.Text("code")!;

        // Its own manufacturer, with an address, and nobody else: only that manufacturer, whatever its groups hold.
        var alone = await ItemAsync(world, "ITM-A", new { productGroupId = sub.Id(), manufacturers = Makes(withMail.Id()) });
        await AssertAskedAsync(world, alone, "manufacturer_self", [Code(withMail)], [withMail.Id()]);

        // The suppliers it names, and the manufacturer beside them.
        var plusNamed = await ItemAsync(world, "ITM-B", new { productGroupId = sub.Id(), manufacturers = Makes(withMail.Id()), supplierIds = new[] { named.Id() } });
        await AssertAskedAsync(world, plusNamed, "item", [Code(withMail), Code(named)], [withMail.Id()]);

        // A manufacturer with no address of its own is asked through a contact's.
        var viaContact = await ItemAsync(world, "ITM-C", new { manufacturers = Makes(withContact.Id()) });
        await AssertAskedAsync(world, viaContact, "manufacturer_self", [Code(withContact)], [withContact.Id()]);

        // One with no address is not asked itself: the suppliers that deal in it are, and the manufacturer that can be asked beside them.
        var dealt = await ItemAsync(world, "ITM-D", new { manufacturers = Makes(silent.Id()) });
        await AssertAskedAsync(world, dealt, "manufacturer", [Code(dealer)], []);
        var mixed = await ItemAsync(world, "ITM-E", new { manufacturers = Makes(silent.Id(), withMail.Id()) });
        await AssertAskedAsync(world, mixed, "manufacturer", [Code(dealer), Code(withMail)], [withMail.Id()]);

        // Nobody is left through the item, so its sub group is asked, and then its main group.
        var silentOnly = await ItemAsync(world, "ITM-F", new { productGroupId = sub.Id(), manufacturers = Makes(silent.Id()) });
        await AssertAskedAsync(world, silentOnly, "manufacturer", [Code(dealer)], []);
        await SaveSupplierAsync(world, dealer, new { manufacturerIds = Array.Empty<long>() });
        await AssertAskedAsync(world, silentOnly, "sub_group", [Code(grouped)], []);

        // A manufacturer that has been switched off is not asked.
        var idle = await MakerAsync(world, "Idle Maker", email: "idle@maker.example");
        var ofIdle = await ItemAsync(world, "ITM-G", new { productGroupId = sub.Id(), manufacturers = Makes(idle.Id()) });
        await AssertAskedAsync(world, ofIdle, "manufacturer_self", [Code(idle)], [idle.Id()]);
        await MakerKit.DeactivateAsync(world.Person, world.Company, world.First, idle.Id());
        await AssertAskedAsync(world, ofIdle, "sub_group", [Code(grouped)], []);

        // An item nobody can be found for says so.
        var lonely = await ItemAsync(world, "ITM-H", new { manufacturers = Makes(silent.Id()) });
        await AssertAskedAsync(world, lonely, null, [], []);

        // Nothing is said of who they are: no name, address or contact of any of them.
        var raw = await RawAsync(world, $"{At(Items, mixed.Id())}/suppliers");
        foreach (var secret in new[] { "Maker With Mail", "sales@maker.example", "Dealer Of The Silent", "contact@maker-contact.example" })
        {
            raw.ShouldNotContain(secret, Case.Insensitive);
        }
    }

    [Fact]
    public async Task A_manufacturer_is_asked_as_a_supplier_only_where_the_person_may_see_it_and_may_still_be_named_as_the_items_manufacturer()
    {
        var world = await SetUpAsync();
        await BranchWiseAsync(world);
        var inFirst = await MakerAsync(world, "Maker Of The First Branch", email: "first@maker.example", branch: world.First);
        var inSecond = await MakerAsync(world, "Maker Of The Second Branch", email: "second@maker.example", branch: world.Second);
        var item = await ItemAsync(world, "ITM-1", new { manufacturers = Makes(inFirst.Id(), inSecond.Id()) });
        item.GetProperty("manufacturers").GetArrayLength().ShouldBe(2, "the item names a manufacturer whichever branch keeps it");

        // Suppliers are kept branch-wise: each branch asks the manufacturer it keeps.
        await AssertAskedAsync(world, item, "manufacturer_self", [inFirst.Text("code")!], [inFirst.Id()], world.First);
        await AssertAskedAsync(world, item, "manufacturer_self", [inSecond.Text("code")!], [inSecond.Id()], world.Second);

        // The dropdown offers both, to either.
        (await OptionIdsAsync(world)).ShouldBe([inFirst.Id(), inSecond.Id()], ignoreOrder: true);
    }

    // ---- what a manufacturer's window shows --------------------------------------------------------------------------------------

    [Fact]
    public async Task A_manufacturers_window_lists_the_live_items_it_makes_with_the_part_number_each_gives_and_a_plain_suppliers_lists_none()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "Carrier");
        var other = await MakerAsync(world, "Other Maker");
        var plain = await SupplierAsync(world, "Falcon Fittings");
        var second = await ItemAsync(world, "ITM-2", new { name = "Second", manufacturers = new object[] { new { manufacturerId = carrier.Id(), partNumber = "EC2DA" } } });
        var first = await ItemAsync(world, "ITM-1", new { name = "First", manufacturers = new object[] { new { manufacturerId = carrier.Id() }, new { manufacturerId = other.Id(), partNumber = "OT-1" } } });
        var gone = await ItemAsync(world, "ITM-3", new { name = "Gone", manufacturers = new object[] { new { manufacturerId = carrier.Id(), partNumber = "X" } } });
        using (var removed = await world.Person.DeleteAsync(At(Items, gone.Id()), world.Company, world.First))
        {
            removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var window = await ReadAsync(world, At(Suppliers, carrier.Id()));
        var made = window.GetProperty("madeItems").EnumerateArray().ToList();
        made.Select(row => row.PropertyNames()).ShouldAllBe(names => names.Order(StringComparer.Ordinal).SequenceEqual(new[] { "code", "id", "isActive", "name", "partNumber" }));
        made.Select(row => (row.Id(), row.Text("code"), row.Text("name"), row.GetProperty("isActive").GetBoolean(), row.Text("partNumber")))
            .ShouldBe([(first.Id(), "ITM-1", "First", true, (string?)null), (second.Id(), "ITM-2", "Second", true, "EC2DA")], "the live items, by item code, with the number the item's line for it gives");

        var plainWindow = await ReadAsync(world, At(Suppliers, plain.Id()));
        plainWindow.GetProperty("madeItems").GetArrayLength().ShouldBe(0);
        plainWindow.GetProperty("aliases").GetArrayLength().ShouldBe(0);
        plainWindow.GetProperty("isManufacturer").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task The_supplier_list_says_each_suppliers_category_and_is_filtered_by_it()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "Carrier");
        var plain = await SupplierAsync(world, "Falcon Fittings");

        var all = await ListAsync(world, string.Empty);
        all.Single(row => row.Id() == carrier.Id()).Text("supplierCategory").ShouldBe("Manufacturer", "the category's name only");
        all.Single(row => row.Id() == carrier.Id()).GetProperty("supplierCategoryId").GetInt64().ShouldBe(world.Category);
        all.Single(row => row.Id() == plain.Id()).IsNull("supplierCategory").ShouldBeTrue();
        all.Single(row => row.Id() == plain.Id()).IsNull("supplierCategoryId").ShouldBeTrue();

        (await ListAsync(world, "&sortBy=supplierCategory&sortDirection=asc")).Select(row => row.Id()).ShouldBe([plain.Id(), carrier.Id()], "by the category's name, the suppliers that have none first");
        (await ListAsync(world, "&sortBy=supplierCategory&sortDirection=desc")).Select(row => row.Id()).ShouldBe([carrier.Id(), plain.Id()]);
        (await ListAsync(world, $"&supplierCategoryId={world.Category}")).Select(row => row.Id()).ShouldBe([carrier.Id()]);
        (await ListAsync(world, "&supplierCategoryId=")).Count.ShouldBe(2, "an empty filter is every category");
        (await ListAsync(world, "&supplierCategoryId=123456789")).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_supplier_list_finds_a_manufacturer_by_the_other_names_it_goes_by_as_the_manufacturer_page_did()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "Carrier Controls", aliases: ["Carrier Intl", "CCI Group"]);
        var other = await MakerAsync(world, "Brown Fintube");
        var plain = await SupplierAsync(world, "Falcon Fittings");

        (await ListAsync(world, "&search=carrier%20intl")).Select(row => row.Id()).ShouldBe([carrier.Id()], "by one of its other names");
        (await ListAsync(world, "&search=cci")).Select(row => row.Id()).ShouldBe([carrier.Id()]);
        (await ListAsync(world, "&search=brown")).Select(row => row.Id()).ShouldBe([other.Id()], "still by its name");
        (await ListAsync(world, "&search=falcon")).Select(row => row.Id()).ShouldBe([plain.Id()]);
        (await ListAsync(world, "&search=nobody%20goes%20by%20this")).ShouldBeEmpty();
    }

    // ---- what is shown of a supplier ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_manufacturer_is_shown_by_its_ID_and_name_and_a_plain_supplier_by_its_ID_alone_in_what_items_say_and_in_their_log()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "Carrier Controls Secret Maker", "MFR-CARRIER");
        var supplier = await SupplierAsync(world, "Secret Trading LLC", "sales@secret-trading.example", new { manufacturerIds = new[] { carrier.Id() }, contacts = new[] { new { name = "Hidden Person", email = "hidden@secret-trading.example" } } });
        var item = await ItemAsync(world, "ITM-1", new { manufacturers = Makes(carrier.Id()) });

        var seen = await ActivityWatch.DuringAsync(platform, async () =>
        {
            await SaveItemAsync(world, item, new { manufacturers = new object[] { new { manufacturerId = carrier.Id(), partNumber = "EC2DA" } }, suppliers = new[] { new { supplierId = supplier.Id(), approvals = new[] { Approval(carrier.Id(), "Approved") } } } });
        });

        var raw = await RawAsync(world, At(Items, item.Id()));
        raw.ShouldContain("MFR-CARRIER · Carrier Controls Secret Maker", Case.Sensitive, "a manufacturer is named by its ID and its name");
        raw.ShouldNotContain("Secret Trading", Case.Insensitive, "a supplier that is not one is named by its ID alone");
        raw.ShouldNotContain("hidden@", Case.Insensitive);

        var row = (await ReadAsync(world, $"{Items}?search=ITM-1")).GetProperty("items").EnumerateArray().Single();
        StringsOf(row, "manufacturers").ShouldBe(["MFR-CARRIER · Carrier Controls Secret Maker"]);

        var text = string.Concat(seen.Where(entry => entry.Entity == "Item").Select(entry => entry.Old!.Value.GetRawText() + entry.New!.Value.GetRawText()));
        text.ShouldContain("MFR-CARRIER");
        text.ShouldNotContain("Carrier Controls", Case.Insensitive, "the log names a manufacturer by its ID only");
        text.ShouldNotContain("Secret Trading", Case.Insensitive);

        // The supplier's own window names what it deals in as manufacturers are named, and its approvals the same.
        var window = await ReadAsync(world, At(Suppliers, supplier.Id()));
        window.GetProperty("manufacturers").EnumerateArray().Select(maker => maker.Text("name")).ShouldBe(["MFR-CARRIER · Carrier Controls Secret Maker"]);
        window.GetProperty("items").EnumerateArray().Single().GetProperty("approvals").EnumerateArray().Single().Text("manufacturer").ShouldBe("MFR-CARRIER · Carrier Controls Secret Maker");
    }

    // ---- the connections, as a whole ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task After_a_mixed_scenario_every_manufacturer_any_connection_names_is_a_supplier_of_the_Manufacturer_category()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "Carrier");
        var harbour = await MakerAsync(world, "Harbour", aliases: ["Harbour Ltd"]);
        var dealer = await SupplierAsync(world, "Dealer", more: new { manufacturerIds = new[] { carrier.Id(), harbour.Id() } });
        await SaveSupplierAsync(world, carrier, new { manufacturerIds = new[] { harbour.Id() } });
        await ItemAsync(world, "ITM-1", new { manufacturers = Makes(carrier.Id(), harbour.Id()), suppliers = new[] { new { supplierId = dealer.Id(), approvals = new[] { Approval(carrier.Id()), Approval(null) } }, new { supplierId = carrier.Id(), approvals = new[] { Approval(carrier.Id()), Approval(harbour.Id()) } } } });

        foreach (var (table, column) in new[] { ("item_manufacturers", "manufacturer_id"), ("supplier_manufacturers", "manufacturer_id"), ("item_supplier_approvals", "manufacturer_id"), ("manufacturer_aliases", "manufacturer_id") })
        {
            var counts = await AdminDb.RowsAsync(
                $"""
                SELECT count(*), count(*) FILTER (WHERE NOT EXISTS (
                    SELECT 1 FROM administration.suppliers s JOIN administration.supplier_categories c ON c.id = s.supplier_category_id AND c.company_id = s.company_id
                    WHERE s.id = l.{column} AND s.company_id = l.company_id AND c.normalized_code = 'MANUFACTURER'))
                FROM administration.{table} l WHERE l.company_id = @company AND l.{column} IS NOT NULL
                """,
                ("company", world.Company));
            counts.Single()[0].ShouldNotBe("0", $"{table} holds rows of this scenario");
            counts.Single()[1].ShouldBe("0", $"every manufacturer {table} names is a supplier of the Manufacturer category");
        }

        (await AdminDb.RowsAsync("SELECT to_regclass('administration.manufacturers') IS NULL")).Single()[0].ShouldBe("True", "the table of manufacturers is gone");
    }
}
