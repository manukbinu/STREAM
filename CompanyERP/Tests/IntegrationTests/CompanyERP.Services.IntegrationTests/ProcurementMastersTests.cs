using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The basic data of Procurement (<c>/api/v1/procurement/*</c>) through real HTTP, on the real database: the units of measure, product groups, manufacturers and items, which belong
/// to the company and not to a branch; the suppliers an enquiry for an item goes to; and the rule that a supplier is shown to those who work with items by its ID and nothing else.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ProcurementMastersTests(PlatformFixture platform)
{
    private const string Units = "/api/v1/procurement/units-of-measure";
    private const string Groups = "/api/v1/procurement/product-groups";
    private const string ManufacturerOptions = "/api/v1/procurement/manufacturers/options";
    private const string Items = "/api/v1/procurement/items";
    private const string Suppliers = "/api/v1/operations/suppliers";
    private const string Customers = "/api/v1/operations/customers";
    private const string Since = "2026-03-01";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Records(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page),
        .. Records(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Page),
        .. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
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

    private static string UnitCode() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private static async Task<JsonElement> CreateAsync(World world, string url, object body, bool withBranch = true)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, withBranch ? world.Branch : null);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>A manufacturer: a supplier of the Manufacturer category (docs/adr/0063), made in the world's branch.</summary>
    private static Task<JsonElement> MakerAsync(World world, string name, string? code = null, string? countryCode = null, bool active = true, IEnumerable<string>? aliases = null) =>
        MakerKit.MakeAsync(world.Person, world.Company, world.Branch, name, code, countryCode, aliases: aliases, active: active);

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

    private static async Task<JsonElement> PostAsync(World world, string url, object? body = null)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task RefusedAsync(World world, string url, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.Branch);
        await response.ProblemAsync(status, code);
    }

    private static async Task RefusedSaveAsync(World world, string url, long id, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PutAsync(At(url, id), body, world.Company, world.Branch);
        await response.ProblemAsync(status, code);
    }

    private static async Task DeleteAsync(World world, string url, long id)
    {
        using var response = await world.Person.DeleteAsync(At(url, id), world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task DeleteRefusedAsync(World world, string url, long id, string code)
    {
        using var response = await world.Person.DeleteAsync(At(url, id), world.Company, world.Branch);
        await response.ProblemAsync(HttpStatusCode.Conflict, code);
    }

    private static async Task<List<long>> IdsAsync(World world, string url)
    {
        var body = await ReadAsync(world, url);
        var rows = body.ValueKind == JsonValueKind.Array ? body : body.GetProperty("items");
        return [.. rows.EnumerateArray().Select(row => row.Id())];
    }

    private static async Task<JsonElement> RowAsync(World world, string url, long id)
    {
        var body = await ReadAsync(world, url);
        var rows = body.ValueKind == JsonValueKind.Array ? body : body.GetProperty("items");
        return rows.EnumerateArray().Single(row => row.Id() == id);
    }

    private static List<string> NamesOf(JsonElement record, string list) => [.. record.GetProperty(list).EnumerateArray().Select(value => value.GetString()!)];

    private static List<long> LongsOf(JsonElement record, string list) => [.. record.GetProperty(list).EnumerateArray().Select(value => value.GetInt64())];

    private static Task<JsonElement> SupplierAsync(World world, string name = "Falcon Fittings", object? links = null, string? email = null)
    {
        var body = new Dictionary<string, object?> { ["code"] = AdminNames.Code("SUP"), ["name"] = name, ["activeFrom"] = Since, ["email"] = email };
        foreach (var property in links?.GetType().GetProperties() ?? [])
        {
            body[property.Name] = property.GetValue(links);
        }

        return CreateAsync(world, Suppliers, body);
    }

    private static async Task<JsonElement> DeactivateSupplierAsync(World world, long id) => await PostAsync(world, $"{At(Suppliers, id)}/deactivate", new { reason = "No longer trading" });

    /// <summary>A main group: what an item, or a supplier, is listed under. Groups belong to the company, so no branch is needed.</summary>
    private static Task<JsonElement> MainGroupAsync(World world, string number = "12", string description = "Air conditioning", bool withBranch = true) =>
        CreateAsync(world, Groups, new { level = "main", number, description }, withBranch);

    /// <summary>A sub group under a main group.</summary>
    private static Task<JsonElement> SubGroupAsync(World world, JsonElement main, string number = "1220", string description = "Breathers", bool active = true, bool withBranch = true) =>
        CreateAsync(world, Groups, new { level = "sub", number, description, parentId = main.Id(), isActive = active }, withBranch);

    /// <summary>
    /// A group of the third level, which is the list of the products, which are the items: an item, or a supplier, is never listed under one. The API no longer makes one (the customer's
    /// products are the items), so it is put in the table as the first list of the customer's was, by a person with a database client.
    /// </summary>
    private static async Task<long> ThirdLevelGroupAsync(World world, JsonElement sub, string number = "122010")
    {
        var id = long.Parse((await AdminDb.RowsAsync("SELECT nextval('administration.id_hilo')"))[0][0], CultureInfo.InvariantCulture);
        await AdminDb.ExecuteAsync(
            """
            INSERT INTO administration.product_groups (id, created_by, created_at, is_deleted, company_id, level, number, normalized_number, description, parent_id, is_active)
            VALUES (@id, @by, now(), false, @company, 'Product', @number, @number, 'Breather, silica gel', @parent, true)
            """,
            ("id", id),
            ("by", world.Person.UserId),
            ("company", world.Company),
            ("number", number),
            ("parent", sub.Id()));
        return id;
    }

    // ---- units of measure ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_unit_of_measure_is_added_with_its_other_names_listed_offered_changed_switched_off_deleted_and_restored()
    {
        var world = await SetUpAsync();
        var code = UnitCode();

        var unit = await CreateAsync(world, Units, new { code, name = "Each", aliases = new[] { "Pieces", "PCS" } });
        var id = unit.Id();
        NamesOf(unit, "aliases").ShouldBe(["PCS", "Pieces"], ignoreOrder: true);
        unit.GetProperty("isActive").GetBoolean().ShouldBeTrue();

        // Found by an other name, offered in dropdowns, listed with the other names beside it.
        (await IdsAsync(world, $"{Units}?search=piec")).ShouldContain(id);
        var offered = await RowAsync(world, $"{Units}/options", id);
        offered.StringProperty("code").ShouldBe(code);
        NamesOf(await RowAsync(world, Units, id), "aliases").ShouldBe(["PCS", "Pieces"], ignoreOrder: true);

        // A form that does not mention the other names leaves them; one that does replaces them; an empty list takes them all away.
        var renamed = await SaveAsync(world, Units, id, new { code, name = "Each (piece)", version = unit.Version() });
        NamesOf(renamed, "aliases").ShouldBe(["PCS", "Pieces"], ignoreOrder: true);
        renamed.StringProperty("name").ShouldBe("Each (piece)");
        var replaced = await SaveAsync(world, Units, id, new { code, name = "Each (piece)", aliases = new[] { "Item" }, version = renamed.Version() });
        NamesOf(replaced, "aliases").ShouldBe(["Item"]);
        var cleared = await SaveAsync(world, Units, id, new { code, name = "Each (piece)", aliases = Array.Empty<string>(), version = replaced.Version() });
        NamesOf(cleared, "aliases").ShouldBeEmpty();

        // Somebody else's change in between is not overwritten.
        await RefusedSaveAsync(world, Units, id, new { code, name = "Each", version = unit.Version() }, HttpStatusCode.Conflict, "conflict.stale_record");

        // Switched off, it is no longer offered; switched on, it is again.
        (await PostAsync(world, $"{At(Units, id)}/deactivate")).GetProperty("isActive").GetBoolean().ShouldBeFalse();
        (await IdsAsync(world, $"{Units}/options")).ShouldNotContain(id);
        (await PostAsync(world, $"{At(Units, id)}/activate")).GetProperty("isActive").GetBoolean().ShouldBeTrue();
        (await IdsAsync(world, $"{Units}/options")).ShouldContain(id);

        await DeleteAsync(world, Units, id);
        using var gone = await world.Person.GetAsync(At(Units, id), world.Company, world.Branch);
        await gone.ProblemAsync(HttpStatusCode.NotFound, "unit_of_measure.not_found");
        (await IdsAsync(world, $"{Units}?status=deleted")).ShouldContain(id);
        (await IdsAsync(world, Units)).ShouldNotContain(id);

        var restored = await PostAsync(world, $"{At(Units, id)}/restore");
        restored.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
        (await IdsAsync(world, Units)).ShouldContain(id);
    }

    [Fact]
    public async Task A_unit_is_found_by_its_code_its_name_or_an_other_name_so_none_of_them_may_belong_to_two_units()
    {
        var world = await SetUpAsync();
        var each = await CreateAsync(world, Units, new { code = "EA", name = "Each", aliases = new[] { "Pieces" } });

        await RefusedAsync(world, Units, new { code = "ea", name = "Another" }, HttpStatusCode.Conflict, "unit_of_measure.code_taken");
        await RefusedAsync(world, Units, new { code = "PIECES", name = "Another" }, HttpStatusCode.Conflict, "unit_of_measure.code_taken");
        await RefusedAsync(world, Units, new { code = "PC", name = "each" }, HttpStatusCode.Conflict, "unit_of_measure.name_taken");
        await RefusedAsync(world, Units, new { code = "PC", name = "pieces" }, HttpStatusCode.Conflict, "unit_of_measure.name_taken");
        await RefusedAsync(world, Units, new { code = "PC", name = "Piece", aliases = new[] { "EACH" } }, HttpStatusCode.Conflict, "unit_of_measure.alias_taken");
        await RefusedAsync(world, Units, new { code = "PC", name = "Piece", aliases = new[] { "  pieces " } }, HttpStatusCode.Conflict, "unit_of_measure.alias_taken");

        var piece = await CreateAsync(world, Units, new { code = "PC", name = "Piece", aliases = new[] { "Pce", "pce" } });
        NamesOf(piece, "aliases").ShouldBe(["Pce"], "a name given twice is kept once");

        await RefusedSaveAsync(world, Units, piece.Id(), new { code = "PC", name = "Piece", aliases = new[] { "Pieces" }, version = piece.Version() }, HttpStatusCode.Conflict, "unit_of_measure.alias_taken");

        // A deleted unit keeps its rows and gives up its names; bringing it back must not take them from the unit that has them now.
        await DeleteAsync(world, Units, each.Id());
        var taken = await SaveAsync(world, Units, piece.Id(), new { code = "PC", name = "Piece", aliases = new[] { "Pieces" }, version = piece.Version() });
        NamesOf(taken, "aliases").ShouldBe(["Pieces"]);
        using var restore = await world.Person.PostAsync($"{At(Units, each.Id())}/restore", null, world.Company, world.Branch);
        await restore.ProblemAsync(HttpStatusCode.Conflict, "unit_of_measure.alias_taken");
    }

    [Fact]
    public async Task A_unit_items_use_is_switched_off_not_deleted()
    {
        var world = await SetUpAsync();
        var unit = await CreateAsync(world, Units, new { code = UnitCode(), name = "Each" });
        var item = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Gasket", unitId = unit.Id() });

        await DeleteRefusedAsync(world, Units, unit.Id(), "unit_of_measure.in_use");

        await DeleteAsync(world, Items, item.Id());
        await DeleteAsync(world, Units, unit.Id());
    }

    // ---- product groups and manufacturers --------------------------------------------------------------------------------------

    [Fact]
    public async Task A_product_group_cannot_be_deleted_while_an_item_or_a_supplier_is_listed_under_it()
    {
        var world = await SetUpAsync();
        var main = await MainGroupAsync(world);
        var sub = await SubGroupAsync(world, main, description: "Relief valves");
        (await IdsAsync(world, $"{Groups}/options")).ShouldBe([main.Id(), sub.Id()], "a dropdown offers the main groups and the sub groups");

        var item = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Valve", productGroupId = sub.Id() });
        await DeleteRefusedAsync(world, Groups, sub.Id(), "product_group.used_by_items");
        await DeleteAsync(world, Items, item.Id());

        var supplier = await SupplierAsync(world, links: new { productGroupIds = new[] { sub.Id() } });
        await DeleteRefusedAsync(world, Groups, sub.Id(), "product_group.used_by_items");
        await SaveAsync(world, Suppliers, supplier.Id(), new { code = supplier.StringProperty("code"), name = "Falcon Fittings", activeFrom = Since, productGroupIds = Array.Empty<long>(), version = supplier.Version() });

        await DeleteAsync(world, Groups, sub.Id());
        var restored = await PostAsync(world, $"{At(Groups, sub.Id())}/restore");
        restored.StringProperty("description").ShouldBe("Relief valves");
    }

    [Fact]
    public async Task A_manufacturer_is_a_supplier_found_by_its_name_or_an_other_name_and_cannot_be_deleted_while_an_item_or_a_supplier_uses_it()
    {
        var world = await SetUpAsync();
        var comem = await MakerAsync(world, "COMEM", countryCode: "it", aliases: ["COMEM S.p.A."]);
        comem.StringProperty("countryCode").ShouldBe("IT");
        NamesOf(comem, "aliases").ShouldBe(["COMEM S.p.A."]);
        comem.GetProperty("isManufacturer").GetBoolean().ShouldBeTrue();

        // Another manufacturer cannot go by a name a manufacturer already goes by; a name may be shared by two manufacturers (their IDs tell them apart).
        await RefusedAsync(world, Suppliers, await MakerKit.BodyAsync(world.Person, world.Company, world.Branch, "Expo", aliases: ["Comem"]), HttpStatusCode.Conflict, "supplier.alias_taken");
        (await MakerAsync(world, "comem s.p.a.")).StringProperty("code").ShouldNotBeNull();
        (await IdsAsync(world, $"{ManufacturerOptions}?search=s.p.a")).ShouldContain(comem.Id());

        var expo = await MakerAsync(world, "Expo Technologies", aliases: ["Expo Technologies United Kingdom"]);
        var supplier = await SupplierAsync(world, links: new { manufacturerIds = new[] { expo.Id() } });
        await DeleteRefusedAsync(world, Suppliers, expo.Id(), "supplier.used_as_manufacturer");

        await SaveAsync(world, Suppliers, supplier.Id(), new { code = supplier.StringProperty("code"), name = "Falcon Fittings", activeFrom = Since, manufacturerIds = Array.Empty<long>(), version = supplier.Version() });
        await DeleteAsync(world, Suppliers, expo.Id());
        (await IdsAsync(world, $"{Suppliers}?status=deleted")).ShouldContain(expo.Id());
    }

    // ---- items -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_item_is_added_with_its_main_group_and_sub_group_unit_manufacturer_customers_numbers_and_suppliers_and_found_by_any_of_them()
    {
        var world = await SetUpAsync();
        var main = await MainGroupAsync(world);
        var sub = await SubGroupAsync(world, main);
        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        var manufacturer = await MakerAsync(world, "COMEM");
        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas" });
        var supplier = await SupplierAsync(world);

        var item = await CreateAsync(world, Items, new
        {
            code = "ITM-00007",
            name = "BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR",
            specification = "FILTER MEDIA :SILICA GEL\nMATERIAL :ALUMINIUM ALLOY",
            productGroupId = sub.Id(),
            unitId = unit.Id(),
            manufacturers = new[] { new { manufacturerId = manufacturer.Id(), partNumber = "EC2DA" } },
            customerCodes = new[] { new { customerId = customer.Id(), materialNumber = "120013162014" } },
            supplierIds = new[] { supplier.Id() },
        });

        item.GetProperty("productGroupId").GetInt64().ShouldBe(sub.Id());
        item.GetProperty("mainGroup").StringProperty("number").ShouldBe("12");
        item.GetProperty("mainGroup").StringProperty("description").ShouldBe("Air conditioning");
        item.GetProperty("subGroup").StringProperty("number").ShouldBe("1220");
        item.GetProperty("subGroup").StringProperty("description").ShouldBe("Breathers");
        item.StringProperty("unit").ShouldBe("EA");
        item.GetProperty("manufacturers").EnumerateArray().Select(maker => (maker.StringProperty("name"), maker.StringProperty("partNumber"))).ShouldBe([(MakerKit.Label(manufacturer), "EC2DA")]);
        item.StringProperty("specification").ShouldBe("FILTER MEDIA :SILICA GEL\nMATERIAL :ALUMINIUM ALLOY");
        var number = item.GetProperty("customerCodes").EnumerateArray().Single();
        number.StringProperty("customerCode").ShouldBe(customer.StringProperty("code"));
        number.StringProperty("customerName").ShouldBe("Gulf Gas");
        number.StringProperty("materialNumber").ShouldBe("120013162014");
        item.GetProperty("suppliers").EnumerateArray().Single().StringProperty("code").ShouldBe(supplier.StringProperty("code"));

        // What is taken away from the item is gone from it: the customer's number is replaced, then taken away, and so is the supplier.
        var other = await SupplierAsync(world, "Another Supplier");
        var changed = await SaveAsync(
            world,
            Items,
            item.Id(),
            new
            {
                code = "ITM-00007",
                name = "BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR",
                customerCodes = new[] { new { customerId = customer.Id(), materialNumber = "120013162099" } },
                supplierIds = new[] { other.Id() },
                version = item.Version(),
            });
        changed.GetProperty("customerCodes").EnumerateArray().Select(row => row.StringProperty("materialNumber")).ShouldBe(["120013162099"]);
        changed.GetProperty("suppliers").EnumerateArray().Select(row => row.StringProperty("code")).ShouldBe([other.StringProperty("code")]);

        var emptied = await SaveAsync(world, Items, item.Id(), new { code = "ITM-00007", name = "BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR", customerCodes = Array.Empty<object>(), supplierIds = Array.Empty<long>(), version = changed.Version() });
        emptied.GetProperty("customerCodes").GetArrayLength().ShouldBe(0);
        emptied.GetProperty("suppliers").GetArrayLength().ShouldBe(0);
        (await ReadAsync(world, At(Items, item.Id()))).GetProperty("customerCodes").GetArrayLength().ShouldBe(0);
    }

    private static readonly string[] ManufacturerNumberFields = ["partNumber", "modelNumber", "serialNumber", "drawingNumber", "positionNumber", "tagNumber", "assemblyNumber"];

    /// <summary>The manufacturers of an item, by their names (an item names them by label, "MFR-000007 · COMEM"), each with the part number it gives the item.</summary>
    private static List<(string? Name, string? PartNumber)> Makers(JsonElement item) =>
        [.. item.GetProperty("manufacturers").EnumerateArray().Select(maker => (MakerKit.NameOf(maker.StringProperty("name")), maker.StringProperty("partNumber")))];

    /// <summary>The seven numbers of a manufacturer line, in the order of <see cref="ManufacturerNumberFields"/> (null where there is none).</summary>
    private static List<string?> NumbersOf(JsonElement maker) => [.. ManufacturerNumberFields.Select(field => maker.StringProperty(field))];

    [Fact]
    public async Task An_item_has_several_manufacturers_each_with_the_part_number_it_gives_the_item_which_a_save_changes_empties_and_leaves_alone_when_it_leaves_them_out()
    {
        var world = await SetUpAsync();
        var first = await MakerAsync(world, "COMEM");
        var second = await MakerAsync(world, "Expo Valves");
        var third = await MakerAsync(world, "Zeta Seals");

        // Each manufacturer has a number of its own for the item (or none), and is listed once, in the order of their names.
        var item = await CreateAsync(world, Items, new
        {
            code = "ITM-1",
            name = "Breather",
            manufacturers = new object[] { new { manufacturerId = second.Id(), partNumber = " EX-77 " }, new { manufacturerId = first.Id(), partNumber = "EC2DA" } },
        });
        Makers(item).ShouldBe([("COMEM", "EC2DA"), ("Expo Valves", "EX-77")], "each with its own number, tidied, in the order of the names");
        item.GetProperty("manufacturers").EnumerateArray().Select(maker => maker.Id()).ShouldBe([first.Id(), second.Id()]);
        item.TryGetProperty("manufacturerIds", out _).ShouldBeFalse("the lines are the one list");
        item.TryGetProperty("manufacturerPartNumber", out _).ShouldBeFalse("the item has no number of its own any more");

        // The list shows every one of them and their numbers; it can be asked for the items of one of them; what a person types is found in any of the numbers.
        var row = await RowAsync(world, Items, item.Id());
        row.GetProperty("manufacturers").EnumerateArray().Select(maker => MakerKit.NameOf(maker.GetString())).ShouldBe(["COMEM", "Expo Valves"]);
        row.GetProperty("partNumbers").EnumerateArray().Select(number => number.GetString()).ShouldBe(["EC2DA", "EX-77"]);
        row.TryGetProperty("manufacturerPartNumber", out _).ShouldBeFalse();
        (await IdsAsync(world, $"{Items}?manufacturerId={second.Id()}")).ShouldBe([item.Id()]);
        (await IdsAsync(world, $"{Items}?manufacturerId={third.Id()}")).ShouldBeEmpty();
        (await IdsAsync(world, $"{Items}?search=ex-77")).ShouldBe([item.Id()]);
        (await IdsAsync(world, $"{Items}?search=ec2da")).ShouldBe([item.Id()]);
        (await IdsAsync(world, $"{Items}?search=no-such-number")).ShouldBeEmpty();
        (await IdsAsync(world, $"{Items}/options?search=ex-77")).ShouldBe([item.Id()]);
        (await IdsAsync(world, $"{Items}/options?search=no-such-number")).ShouldBeEmpty();

        // A save that leaves the list out leaves it as it is.
        var kept = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather, renamed", version = item.Version() });
        Makers(kept).ShouldBe([("COMEM", "EC2DA"), ("Expo Valves", "EX-77")]);

        // A list is the whole list: one number changes, one manufacturer is taken off, one is added with no number. A blank number is none.
        var changed = await SaveAsync(world, Items, item.Id(), new
        {
            code = "ITM-1",
            name = "Breather, renamed",
            manufacturers = new object[] { new { manufacturerId = first.Id(), partNumber = "EC5DA" }, new { manufacturerId = third.Id(), partNumber = "   " } },
            version = kept.Version(),
        });
        Makers(changed).ShouldBe([("COMEM", "EC5DA"), ("Zeta Seals", null)]);
        (await IdsAsync(world, $"{Items}?search=ex-77")).ShouldBeEmpty("the manufacturer that was taken off took its number with it");
        (await IdsAsync(world, $"{Items}?search=ec5da")).ShouldBe([item.Id()]);

        // A number can be given to the manufacturer that has none, and taken away again.
        var numbered = await SaveAsync(world, Items, item.Id(), new
        {
            code = "ITM-1",
            name = "Breather, renamed",
            manufacturers = new object[] { new { manufacturerId = first.Id(), partNumber = (string?)null }, new { manufacturerId = third.Id(), partNumber = "ZS-1" } },
            version = changed.Version(),
        });
        Makers(numbered).ShouldBe([("COMEM", null), ("Zeta Seals", "ZS-1")]);

        // An empty list takes them all away.
        var emptied = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather, renamed", manufacturers = Array.Empty<object>(), version = numbered.Version() });
        emptied.GetProperty("manufacturers").GetArrayLength().ShouldBe(0);
        var after = await RowAsync(world, Items, item.Id());
        after.GetProperty("manufacturers").GetArrayLength().ShouldBe(0);
        after.GetProperty("partNumbers").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Each_manufacturer_of_an_item_has_seven_numbers_of_its_own_which_are_tidied_read_back_found_by_search_and_changed_one_at_a_time()
    {
        var world = await SetUpAsync();
        var first = await MakerAsync(world, "COMEM");
        var second = await MakerAsync(world, "Expo Valves");

        var item = await CreateAsync(world, Items, new
        {
            code = "ITM-1",
            name = "Breather",
            manufacturers = new object[]
            {
                new { manufacturerId = first.Id(), partNumber = "EC2DA", modelNumber = "MOD-1", serialNumber = "SER-1", drawingNumber = "DWG-1", positionNumber = "POS-1", tagNumber = "TAG-1", assemblyNumber = "ASM-1" },
                new { manufacturerId = second.Id(), partNumber = "EX-77", modelNumber = " MOD  2 ", serialNumber = (string?)null, drawingNumber = "DWG-2", positionNumber = "  ", tagNumber = "TAG-2", assemblyNumber = (string?)null },
            },
        });
        var lines = item.GetProperty("manufacturers").EnumerateArray().ToList();
        NumbersOf(lines[0]).ShouldBe(["EC2DA", "MOD-1", "SER-1", "DWG-1", "POS-1", "TAG-1", "ASM-1"]);
        NumbersOf(lines[1]).ShouldBe(["EX-77", "MOD 2", null, "DWG-2", null, "TAG-2", null], "tidied, a blank is none, and each belongs to its own manufacturer");

        // What a person types is found in any of the numbers, in the list and in the picker; the list shows only the part numbers.
        foreach (var number in new[] { "EC2DA", "mod-1", "ser-1", "dwg-1", "pos-1", "tag-1", "asm-1", "mod 2", "dwg-2", "tag-2" })
        {
            (await IdsAsync(world, $"{Items}?search={Uri.EscapeDataString(number)}")).ShouldBe([item.Id()], $"the list finds it by {number}");
            (await IdsAsync(world, $"{Items}/options?search={Uri.EscapeDataString(number)}")).ShouldBe([item.Id()], $"the picker finds it by {number}");
        }

        (await IdsAsync(world, $"{Items}?search=ser-2")).ShouldBeEmpty("the second manufacturer has no serial number");
        (await RowAsync(world, Items, item.Id())).GetProperty("partNumbers").EnumerateArray().Select(number => number.GetString()).ShouldBe(["EC2DA", "EX-77"]);

        // One number of one line changes; the others, and the other line, are as they were.
        var changed = await SaveAsync(world, Items, item.Id(), new
        {
            code = "ITM-1",
            name = "Breather",
            manufacturers = new object[]
            {
                new { manufacturerId = first.Id(), partNumber = "EC2DA", modelNumber = "MOD-1", serialNumber = "SER-1B", drawingNumber = "DWG-1", positionNumber = "POS-1", tagNumber = "TAG-1", assemblyNumber = "ASM-1" },
                new { manufacturerId = second.Id(), partNumber = "EX-77", modelNumber = "MOD 2", serialNumber = (string?)null, drawingNumber = "DWG-2", positionNumber = (string?)null, tagNumber = "TAG-2", assemblyNumber = (string?)null },
            },
            version = item.Version(),
        });
        changed.Version().ShouldNotBe(item.Version(), "a change of one number is a change of the item");
        var after = changed.GetProperty("manufacturers").EnumerateArray().ToList();
        NumbersOf(after[0]).ShouldBe(["EC2DA", "MOD-1", "SER-1B", "DWG-1", "POS-1", "TAG-1", "ASM-1"]);
        NumbersOf(after[1]).ShouldBe(["EX-77", "MOD 2", null, "DWG-2", null, "TAG-2", null]);

        // Saving the same lines again is no change.
        var same = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather", version = changed.Version() });
        same.Version().ShouldBe(changed.Version());

        // A line that is sent with no numbers has none: the numbers are the line's, and a save is the whole line.
        var cleared = await SaveAsync(world, Items, item.Id(), new
        {
            code = "ITM-1",
            name = "Breather",
            manufacturers = new object[] { new { manufacturerId = first.Id() }, new { manufacturerId = second.Id(), tagNumber = "TAG-2" } },
            version = same.Version(),
        });
        var emptied = cleared.GetProperty("manufacturers").EnumerateArray().ToList();
        NumbersOf(emptied[0]).ShouldBe([null, null, null, null, null, null, null]);
        NumbersOf(emptied[1]).ShouldBe([null, null, null, null, null, "TAG-2", null]);
        (await IdsAsync(world, $"{Items}?search=dwg-1")).ShouldBeEmpty("the numbers that were taken away are no longer found");
        (await IdsAsync(world, $"{Items}?search=tag-2")).ShouldBe([item.Id()]);

        // A manufacturer taken off the item takes its numbers with it.
        var onlySecond = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather", manufacturers = new[] { new { manufacturerId = second.Id(), tagNumber = "TAG-3" } }, version = cleared.Version() });
        onlySecond.GetProperty("manufacturers").EnumerateArray().Select(NumbersOf).ShouldBe([new List<string?> { null, null, null, null, null, "TAG-3", null }]);
        (await IdsAsync(world, $"{Items}?search=tag-2")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_manufacturer_is_listed_once_on_an_item_a_line_needs_a_manufacturer_and_each_number_has_a_limit()
    {
        var world = await SetUpAsync();
        var first = await MakerAsync(world, "COMEM");
        var second = await MakerAsync(world, "Expo Valves");

        var twice = new object[] { new { manufacturerId = first.Id(), partNumber = "A" }, new { manufacturerId = second.Id() }, new { manufacturerId = first.Id(), partNumber = "B" } };
        using var duplicated = await world.Person.PostAsync(Items, new { code = "ITM-1", name = "Item", manufacturers = twice }, world.Company, world.Branch);
        (await duplicated.ProblemAsync(HttpStatusCode.BadRequest, "item.manufacturer_duplicate")).FieldsOf().ShouldBe(["manufacturers"]);

        using var nobody = await world.Person.PostAsync(Items, new { code = "ITM-1", name = "Item", manufacturers = new object[] { new { partNumber = "EC2DA" } } }, world.Company, world.Branch);
        (await nobody.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["manufacturers[0].manufacturerId"]);

        foreach (var field in ManufacturerNumberFields)
        {
            var line = new Dictionary<string, object?> { ["manufacturerId"] = first.Id(), [field] = new string('x', 101) };
            using var tooLong = await world.Person.PostAsync(Items, new { code = "ITM-1", name = "Item", manufacturers = new object[] { line } }, world.Company, world.Branch);
            (await tooLong.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe([$"manufacturers[0].{field}"], $"a {field} of 101 characters is refused");
        }

        // The longest number is taken, as it is.
        var longest = new string('x', 100);
        var item = await CreateAsync(world, Items, new
        {
            code = "ITM-1",
            name = "Item",
            manufacturers = new object[] { new { manufacturerId = first.Id(), partNumber = longest, modelNumber = longest, serialNumber = longest, drawingNumber = longest, positionNumber = longest, tagNumber = longest, assemblyNumber = longest } },
        });
        Makers(item).ShouldBe([("COMEM", longest)]);
        NumbersOf(item.GetProperty("manufacturers").EnumerateArray().Single()).ShouldBe([longest, longest, longest, longest, longest, longest, longest]);

        // A save that lists a manufacturer twice is refused too, and leaves the item as it was.
        using var again = await world.Person.PutAsync(At(Items, item.Id()), new { code = "ITM-1", name = "Item", manufacturers = twice, version = item.Version() }, world.Company, world.Branch);
        await again.ProblemAsync(HttpStatusCode.BadRequest, "item.manufacturer_duplicate");
        Makers(await ReadAsync(world, At(Items, item.Id()))).ShouldBe([("COMEM", longest)]);
    }

    [Fact]
    public async Task A_change_of_an_items_manufacturers_or_of_any_of_their_numbers_is_logged_under_the_item_by_the_IDs_of_the_manufacturers()
    {
        var world = await SetUpAsync();
        var first = await MakerAsync(world, "COMEM");
        var second = await MakerAsync(world, "Expo Valves");
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather", manufacturers = new object[] { new { manufacturerId = first.Id(), partNumber = "EC2DA" } } });

        var seen = await ActivityWatch.DuringAsync(platform, async () =>
        {
            // Only a number changes.
            var renumbered = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather", manufacturers = new object[] { new { manufacturerId = first.Id(), partNumber = "EC5DA" } }, version = item.Version() });
            // Another of its numbers is given.
            var modelled = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather", manufacturers = new object[] { new { manufacturerId = first.Id(), partNumber = "EC5DA", modelNumber = "M-1" } }, version = renumbered.Version() });
            // One more manufacturer.
            await SaveAsync(world, Items, item.Id(), new
            {
                code = "ITM-1",
                name = "Breather",
                manufacturers = new object[] { new { manufacturerId = first.Id(), partNumber = "EC5DA", modelNumber = "M-1" }, new { manufacturerId = second.Id(), partNumber = "EX-1", tagNumber = "T-9" } },
                version = modelled.Version(),
            });
        });

        var entries = seen.Where(entry => entry.Entity == "Item" && entry.Type == "Update").ToList();
        entries.Count.ShouldBe(3, "one entry for each change");
        var text = string.Concat(entries.Select(entry => entry.Old!.Value.GetRawText() + entry.New!.Value.GetRawText()));
        text.ShouldContain(first.StringProperty("code")! + ": part EC2DA");
        text.ShouldContain(first.StringProperty("code")! + ": part EC5DA");
        text.ShouldContain(first.StringProperty("code")! + ": part EC5DA; model M-1");
        text.ShouldContain(second.StringProperty("code")! + ": part EX-1; tag T-9");
        text.ShouldNotContain("COMEM", Case.Insensitive, "a manufacturer is named by its ID");
        text.ShouldNotContain("Expo", Case.Insensitive);
    }

    [Fact]
    public async Task A_manufacturer_that_is_switched_off_or_unknown_cannot_be_added_to_an_item_but_one_it_has_may_stay_and_one_an_item_has_cannot_be_deleted()
    {
        var world = await SetUpAsync();
        var live = await MakerAsync(world, "COMEM");
        var off = await MakerAsync(world, "Idle Ltd");
        await PostAsync(world, $"{At(Suppliers, off.Id())}/deactivate", new { reason = "Idle" });

        await RefusedAsync(world, Items, new { code = "ITM-1", name = "Item", manufacturers = new[] { new { manufacturerId = off.Id() } } }, HttpStatusCode.BadRequest, "item.manufacturer_unavailable");
        await RefusedAsync(world, Items, new { code = "ITM-1", name = "Item", manufacturers = new[] { new { manufacturerId = 123_456_789L } } }, HttpStatusCode.BadRequest, "item.manufacturer_unavailable");

        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Item", manufacturers = new[] { new { manufacturerId = live.Id(), partNumber = "EC2DA" } } });
        await DeleteRefusedAsync(world, Suppliers, live.Id(), "supplier.used_as_manufacturer");

        // Switched off since, the manufacturer is still the item's, named, and the item can be saved with it (and its number changed).
        await PostAsync(world, $"{At(Suppliers, live.Id())}/deactivate", new { reason = "Idle" });
        var saved = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Item, renamed", manufacturers = new[] { new { manufacturerId = live.Id(), partNumber = "EC5DA" } }, version = item.Version() });
        Makers(saved).ShouldBe([("COMEM", "EC5DA")]);

        // Taken off the item, it can be deleted.
        await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Item, renamed", manufacturers = Array.Empty<object>(), version = saved.Version() });
        await DeleteAsync(world, Suppliers, live.Id());
    }

    [Fact]
    public async Task An_item_that_names_no_suppliers_is_asked_of_the_suppliers_that_deal_in_any_of_its_manufacturers()
    {
        var world = await SetUpAsync();
        var first = await MakerAsync(world, "COMEM");
        var second = await MakerAsync(world, "Expo Valves");
        var viaFirst = await SupplierAsync(world, "First Supplier", links: new { manufacturerIds = new[] { first.Id() } });
        var viaSecond = await SupplierAsync(world, "Second Supplier", links: new { manufacturerIds = new[] { second.Id() } });
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather", manufacturers = new[] { new { manufacturerId = first.Id() }, new { manufacturerId = second.Id() } } });

        var asked = await ReadAsync(world, $"{At(Items, item.Id())}/suppliers");

        asked.Text("basis").ShouldBe("manufacturer");
        asked.GetProperty("suppliers").EnumerateArray().Select(supplier => supplier.Text("code")).ShouldBe([viaFirst.StringProperty("code"), viaSecond.StringProperty("code")], ignoreOrder: true);
    }

    [Fact]
    public async Task An_item_is_found_in_the_list_by_its_id_name_part_number_or_a_customers_number_and_shows_what_it_is_made_of()
    {
        var world = await SetUpAsync();
        var main = await MainGroupAsync(world);
        var sub = await SubGroupAsync(world, main);
        var manufacturer = await MakerAsync(world, "COMEM");
        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas" });
        var item = await CreateAsync(world, Items, new
        {
            code = "ITM-00020",
            name = "Silica gel breather",
            productGroupId = sub.Id(),
            manufacturers = new[] { new { manufacturerId = manufacturer.Id(), partNumber = "EC5DA" } },
            customerCodes = new[] { new { customerId = customer.Id(), materialNumber = "120013162015" } },
        });
        var other = await CreateAsync(world, Items, new { code = "ITM-00021", name = "Thermometer" });

        foreach (var search in new[] { "itm-00020", "silica", "ec5da", "120013162015" })
        {
            var found = await IdsAsync(world, $"{Items}?search={search}");
            found.ShouldContain(item.Id(), search);
            found.ShouldNotContain(other.Id(), search);
        }

        var row = await RowAsync(world, Items, item.Id());
        row.GetProperty("mainGroup").StringProperty("description").ShouldBe("Air conditioning");
        row.GetProperty("subGroup").StringProperty("description").ShouldBe("Breathers");
        row.GetProperty("manufacturers").EnumerateArray().Select(maker => MakerKit.NameOf(maker.GetString())).ShouldBe(["COMEM"]);
        row.GetProperty("partNumbers").EnumerateArray().Select(number => number.GetString()).ShouldBe(["EC5DA"]);
        (await IdsAsync(world, $"{Items}?manufacturerId={manufacturer.Id()}")).ShouldBe([item.Id()]);

        // By group: a sub group holds its own items, a main group holds those of every sub group under it, and another group holds none of them.
        (await IdsAsync(world, $"{Items}?productGroupId={sub.Id()}")).ShouldBe([item.Id()]);
        (await IdsAsync(world, $"{Items}?productGroupId={main.Id()}")).ShouldBe([item.Id()]);
        var elsewhere = await SubGroupAsync(world, main, "1230", "Other things");
        (await IdsAsync(world, $"{Items}?productGroupId={elsewhere.Id()}")).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_next_item_id_follows_the_pattern_of_the_newest_one_and_does_not_reuse_a_deleted_id()
    {
        var world = await SetUpAsync();
        (await ReadAsync(world, $"{Items}/next-code")).StringProperty("code").ShouldBeNull("there is no pattern to follow yet");

        var first = await CreateAsync(world, Items, new { code = "ITM-00007", name = "Gasket" });
        (await ReadAsync(world, $"{Items}/next-code")).StringProperty("code").ShouldBe("ITM-00008");

        await DeleteAsync(world, Items, first.Id());
        (await ReadAsync(world, $"{Items}/next-code")).StringProperty("code").ShouldBe("ITM-00008", "a deleted item's number is not given to another");
    }

    [Fact]
    public async Task An_items_id_is_one_item_and_a_customers_part_number_is_one_item_even_after_the_first_is_deleted_and_brought_back()
    {
        var world = await SetUpAsync();
        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas" });
        var other = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Desert Oil" });
        var number = new[] { new { customerId = customer.Id(), materialNumber = "120013162014" } };

        var first = await CreateAsync(world, Items, new { code = "ITM-1", name = "First", customerCodes = number });
        await RefusedAsync(world, Items, new { code = "itm-1", name = "Same ID" }, HttpStatusCode.Conflict, "item.code_taken");
        await RefusedAsync(world, Items, new { code = "ITM-2", name = "Same number", customerCodes = new[] { new { customerId = customer.Id(), materialNumber = " 120013162014 " } } }, HttpStatusCode.Conflict, "item.customer_code_taken");
        await RefusedAsync(
            world,
            Items,
            new { code = "ITM-2", name = "Twice", customerCodes = new[] { new { customerId = customer.Id(), materialNumber = "77" }, new { customerId = customer.Id(), materialNumber = "77" } } },
            HttpStatusCode.BadRequest,
            "item.customer_code_duplicate");

        // The same number is another customer's own, and means another item.
        var second = await CreateAsync(world, Items, new { code = "ITM-3", name = "Other customer", customerCodes = new[] { new { customerId = other.Id(), materialNumber = "120013162014" } } });

        // A deleted item gives up its numbers; bringing it back must not take them from whoever has them now.
        await DeleteAsync(world, Items, first.Id());
        var taker = await CreateAsync(world, Items, new { code = "ITM-4", name = "Takes the number", customerCodes = number });
        using var restore = await world.Person.PostAsync($"{At(Items, first.Id())}/restore", null, world.Company, world.Branch);
        await restore.ProblemAsync(HttpStatusCode.Conflict, "item.customer_code_taken");

        await DeleteAsync(world, Items, taker.Id());
        (await PostAsync(world, $"{At(Items, first.Id())}/restore")).GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
        (await ReadAsync(world, At(Items, second.Id()))).GetProperty("customerCodes").GetArrayLength().ShouldBe(1);

        // Restoring over a taken ID is refused too.
        await DeleteAsync(world, Items, first.Id());
        await CreateAsync(world, Items, new { code = "ITM-1", name = "Reuses the ID" });
        using var taken = await world.Person.PostAsync($"{At(Items, first.Id())}/restore", null, world.Company, world.Branch);
        await taken.ProblemAsync(HttpStatusCode.Conflict, "item.code_taken");
    }

    [Fact]
    public async Task An_item_chooses_only_what_exists_and_is_offered_and_keeps_what_it_has_when_that_is_switched_off()
    {
        var world = await SetUpAsync();
        var main = await MainGroupAsync(world);
        var sub = await SubGroupAsync(world, main);
        var inactive = await SubGroupAsync(world, main, "1299", "Old", active: false);
        var product = await ThirdLevelGroupAsync(world, sub);

        await RefusedAsync(world, Items, new { code = "ITM-1", name = "Item", productGroupId = inactive.Id() }, HttpStatusCode.BadRequest, "item.product_group_unavailable");
        await RefusedAsync(world, Items, new { code = "ITM-1", name = "Item", productGroupId = product }, HttpStatusCode.BadRequest, "item.product_group_unavailable");
        await RefusedAsync(world, Items, new { code = "ITM-1", name = "Item", productGroupId = 123_456_789L }, HttpStatusCode.BadRequest, "item.product_group_unavailable");
        await RefusedAsync(world, Items, new { code = "ITM-1", name = "Item", unitId = 123_456_789L }, HttpStatusCode.BadRequest, "item.unit_unavailable");
        await RefusedAsync(world, Items, new { code = "ITM-1", name = "Item", manufacturers = new[] { new { manufacturerId = 123_456_789L } } }, HttpStatusCode.BadRequest, "item.manufacturer_unavailable");
        await RefusedAsync(world, Items, new { code = "ITM-1", name = "Item", customerCodes = new[] { new { customerId = 123_456_789L, materialNumber = "1" } } }, HttpStatusCode.BadRequest, "item.customer_unavailable");
        await RefusedAsync(world, Items, new { code = "ITM-1", name = "Item", supplierIds = new[] { 123_456_789L } }, HttpStatusCode.BadRequest, "item.supplier_unavailable");

        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Item", productGroupId = sub.Id() });
        await PostAsync(world, $"{At(Groups, sub.Id())}/deactivate");

        // The group is switched off now, and the item still has it.
        var saved = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Item, renamed", productGroupId = sub.Id(), version = item.Version() });
        saved.GetProperty("productGroupId").GetInt64().ShouldBe(sub.Id());
        saved.GetProperty("subGroup").StringProperty("number").ShouldBe("1220");

        // An item with no sub group is listed under a main group alone, and has no sub group.
        var direct = await CreateAsync(world, Items, new { code = "ITM-2", name = "Direct", productGroupId = main.Id() });
        direct.GetProperty("mainGroup").Id().ShouldBe(main.Id());
        direct.GetProperty("subGroup").ValueKind.ShouldBe(JsonValueKind.Null);
        (await PostAsync(world, $"{At(Items, item.Id())}/deactivate")).GetProperty("isActive").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task The_masters_belong_to_the_company_so_no_branch_is_needed_and_another_company_never_sees_them()
    {
        var world = await SetUpAsync();

        // No branch: a unit, a product group and an item are all added, and read, with the company alone. (A manufacturer is a supplier, which is added in a branch.)
        var unit = await CreateAsync(world, Units, new { code = UnitCode(), name = "Each" }, withBranch: false);
        var group = await MainGroupAsync(world, withBranch: false);
        var manufacturer = await MakerAsync(world, "COMEM");
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Item", unitId = unit.Id(), productGroupId = group.Id(), manufacturers = new[] { new { manufacturerId = manufacturer.Id() } } }, withBranch: false);
        using (var read = await world.Person.GetAsync(At(Items, item.Id()), world.Company))
        {
            read.StatusCode.ShouldBe(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(Ct));
        }

        // Another branch of the same company sees them too: nothing is kept per branch.
        var elsewhere = (await world.Person.MakeBranchAsync(world.Company)).Id();
        using (var read = await world.Person.GetAsync(At(Items, item.Id()), world.Company, elsewhere))
        {
            read.StatusCode.ShouldBe(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(Ct));
        }

        // Another company sees none of it, and may use the same IDs and names.
        var otherCompany = (await world.Person.MakeCompanyAsync()).Id();
        world.Person.UseCompany(otherCompany);
        foreach (var url in new[] { At(Items, item.Id()), At(Units, unit.Id()), At(Groups, group.Id()), At(Suppliers, manufacturer.Id()) })
        {
            using var response = await world.Person.GetAsync(url, otherCompany);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, url);
        }

        using var list = await world.Person.GetAsync(Items, otherCompany);
        (await list.ReadJsonAsync()).GetProperty("items").GetArrayLength().ShouldBe(0);
        using var sameId = await world.Person.PostAsync(Items, new { code = "ITM-1", name = "Item" }, otherCompany);
        sameId.StatusCode.ShouldBe(HttpStatusCode.Created, await sameId.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task What_a_person_may_do_with_the_masters_is_what_they_were_given_and_the_dropdowns_are_open_to_anybody_signed_in()
    {
        var world = await SetUpAsync();
        var unit = await CreateAsync(world, Units, new { code = UnitCode(), name = "Each" });

        var reader = await AdminPerson.CreateAsync(platform);
        reader.UseCompany(world.Company);
        reader.AddBranch(world.Company, world.Branch);
        foreach (var url in new[] { Items, Units, Groups, At(Units, unit.Id()) })
        {
            using var list = await reader.GetAsync(url, world.Company, world.Branch);
            await list.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using var refused = await reader.PostAsync(Units, new { code = UnitCode(), name = "Metre" }, world.Company, world.Branch);
        await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");

        foreach (var url in new[] { $"{Units}/options", $"{Groups}/options", ManufacturerOptions, $"{Customers}/options", $"{Suppliers}/id-options" })
        {
            using var options = await reader.GetAsync(url, world.Company, world.Branch);
            options.StatusCode.ShouldBe(HttpStatusCode.OK, $"{url}: whoever fills in a form needs the dropdown");
        }

        // Somebody who may see items but not change them.
        reader.Allow(PermissionCodes.Procurement.Basic.Items.Item.View);
        using var seen = await reader.GetAsync(Items, world.Company, world.Branch);
        seen.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var changed = await reader.PostAsync(Items, new { code = "ITM-1", name = "Item" }, world.Company, world.Branch);
        await changed.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    // ---- the activity log ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_changes_a_master_is_in_the_activity_log_under_procurement_basic_and_never_names_a_supplier()
    {
        var world = await SetUpAsync();
        var supplier = await SupplierAsync(world, "Secret Trading LLC");
        var supplierCode = supplier.StringProperty("code")!;

        // A new item with a supplier: the item, and what was added to it, each one entry about the item.
        JsonElement item = default;
        var added = await ActivityWatch.DuringAsync(platform, async () => item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather", supplierIds = new[] { supplier.Id() } }));
        added.Select(seen => seen.Type).ShouldBe(["Create", "Update"], ignoreOrder: true);
        foreach (var seen in added)
        {
            (seen.Module, seen.Section, seen.Entity, seen.RecordId).ShouldBe(("Procurement", "Basic", "Item", ActivityWatch.Id(item.Id())));
            seen.CompanyId.ShouldBe(world.Company);
            seen.Label("record").ShouldBe("Breather");
            ((seen.Old?.GetRawText() ?? string.Empty) + (seen.New?.GetRawText() ?? string.Empty)).ShouldNotContain("Secret Trading", Case.Insensitive);
        }

        var related = added.Single(seen => seen.Type == "Update");
        related.Description.ShouldBe("Added the suppliers of Item 'Breather'");
        related.New!.Value.GetRawText().ShouldContain(supplierCode);

        // Switching it off is one entry; so is a change of a unit's other names.
        var off = (await ActivityWatch.DuringAsync(platform, async () => await PostAsync(world, $"{At(Items, item.Id())}/deactivate"))).ShouldHaveSingleItem();
        (off.Type, off.Module, off.Section, off.Entity).ShouldBe(("ChangeStatus", "Procurement", "Basic", "Item"));
        off.Description.ShouldBe("Deactivated Item 'Breather'");

        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        var names = (await ActivityWatch.DuringAsync(platform, async () => await SaveAsync(world, Units, unit.Id(), new { code = "EA", name = "Each", aliases = new[] { "Pieces" }, version = unit.Version() }))).ShouldHaveSingleItem();
        (names.Type, names.Module, names.Section, names.Entity).ShouldBe(("Update", "Procurement", "Basic", "UnitOfMeasure"));
        names.Description.ShouldBe("Updated the other names of Unit of measure 'Each'");
        names.Label("record").ShouldBe("Each");
    }

    // ---- suppliers: who is asked, and shown by ID only -------------------------------------------------------------------------

    [Fact]
    public async Task A_supplier_names_the_manufacturers_and_product_groups_it_deals_in_and_a_form_that_leaves_them_out_keeps_them()
    {
        var world = await SetUpAsync();
        var manufacturer = await MakerAsync(world, "COMEM");
        var main = await MainGroupAsync(world);
        var sub = await SubGroupAsync(world, main);
        var product = await ThirdLevelGroupAsync(world, sub);

        var supplier = await SupplierAsync(world, links: new { manufacturerIds = new[] { manufacturer.Id() }, productGroupIds = new[] { sub.Id() } });
        LongsOf(supplier, "manufacturerIds").ShouldBe([manufacturer.Id()]);
        LongsOf(supplier, "productGroupIds").ShouldBe([sub.Id()]);
        var code = supplier.StringProperty("code");

        // A client that does not know the two lists cannot wipe them.
        var kept = await SaveAsync(world, Suppliers, supplier.Id(), new { code, name = "Falcon Fittings (renamed)", activeFrom = Since, version = supplier.Version() });
        LongsOf(kept, "manufacturerIds").ShouldBe([manufacturer.Id()]);
        LongsOf(kept, "productGroupIds").ShouldBe([sub.Id()]);

        // An empty list takes one of them away and leaves the other.
        var cleared = await SaveAsync(world, Suppliers, supplier.Id(), new { code, name = "Falcon Fittings", activeFrom = Since, manufacturerIds = Array.Empty<long>(), version = kept.Version() });
        LongsOf(cleared, "manufacturerIds").ShouldBeEmpty();
        LongsOf(cleared, "productGroupIds").ShouldBe([sub.Id()]);

        // A choice that is new must exist and be offered.
        await DeactivateSupplierAsync(world, manufacturer.Id());
        await RefusedSaveAsync(
            world,
            Suppliers,
            supplier.Id(),
            new { code, name = "Falcon Fittings", activeFrom = Since, manufacturerIds = new[] { manufacturer.Id() }, version = cleared.Version() },
            HttpStatusCode.BadRequest,
            "supplier.manufacturer_unavailable");
        await RefusedSaveAsync(
            world,
            Suppliers,
            supplier.Id(),
            new { code, name = "Falcon Fittings", activeFrom = Since, productGroupIds = new[] { 123_456_789L }, version = cleared.Version() },
            HttpStatusCode.BadRequest,
            "supplier.product_group_unavailable");

        // Nor can a group of the third level: those are the items.
        await RefusedSaveAsync(
            world,
            Suppliers,
            supplier.Id(),
            new { code, name = "Falcon Fittings", activeFrom = Since, productGroupIds = new[] { product }, version = cleared.Version() },
            HttpStatusCode.BadRequest,
            "supplier.product_group_unavailable");
    }

    [Fact]
    public async Task A_supplier_still_names_what_it_deals_in_after_that_is_switched_off()
    {
        var world = await SetUpAsync();
        var manufacturer = await MakerAsync(world, "COMEM");
        var main = await MainGroupAsync(world);
        var sub = await SubGroupAsync(world, main);
        var supplier = await SupplierAsync(world, links: new { manufacturerIds = new[] { manufacturer.Id() }, productGroupIds = new[] { sub.Id() } });

        // A manufacturer or a product group a supplier deals in cannot be deleted, so it is switched off; the supplier's window must still say what it is.
        await DeactivateSupplierAsync(world, manufacturer.Id());
        await PostAsync(world, $"{At(Groups, sub.Id())}/deactivate");
        (await IdsAsync(world, ManufacturerOptions)).ShouldNotContain(manufacturer.Id());

        var read = await ReadAsync(world, At(Suppliers, supplier.Id()));
        LongsOf(read, "manufacturerIds").ShouldBe([manufacturer.Id()]);
        LongsOf(read, "productGroupIds").ShouldBe([sub.Id()]);
        read.GetProperty("manufacturers").EnumerateArray().Select(row => (row.Id(), row.StringProperty("name"))).ShouldBe([(manufacturer.Id(), MakerKit.Label(manufacturer))]);
        read.GetProperty("productGroups").EnumerateArray().Select(row => (row.Id(), row.StringProperty("name"))).ShouldBe([(sub.Id(), "1220 — Breathers")]);
    }

    [Fact]
    public async Task An_enquiry_for_an_item_goes_to_the_suppliers_named_on_it_then_to_its_manufacturers_then_to_its_sub_groups_then_to_its_main_groups_and_never_to_one_that_is_switched_off()
    {
        var world = await SetUpAsync();
        var manufacturer = await MakerAsync(world, "COMEM");
        var main = await MainGroupAsync(world);
        var sub = await SubGroupAsync(world, main);
        var named = await SupplierAsync(world, "Named Supplier");
        var viaManufacturer = await SupplierAsync(world, "Manufacturer Supplier", new { manufacturerIds = new[] { manufacturer.Id() } });
        var viaSub = await SupplierAsync(world, "Sub Group Supplier", new { productGroupIds = new[] { sub.Id() } });
        var viaMain = await SupplierAsync(world, "Main Group Supplier", new { productGroupIds = new[] { main.Id() } });
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather", productGroupId = sub.Id(), manufacturers = new[] { new { manufacturerId = manufacturer.Id() } } });
        var suppliersUrl = $"{At(Items, item.Id())}/suppliers";

        async Task AskedAsync(string? basis, params string?[] codes)
        {
            var asked = await ReadAsync(world, suppliersUrl);
            asked.StringProperty("basis").ShouldBe(basis);
            asked.GetProperty("suppliers").EnumerateArray().Select(supplier => supplier.StringProperty("code")).ShouldBe(codes);
        }

        await AskedAsync("manufacturer", viaManufacturer.StringProperty("code"));

        // Naming a supplier on the item narrows the enquiry to it.
        await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather", productGroupId = sub.Id(), manufacturerIds = new[] { manufacturer.Id() }, supplierIds = new[] { named.Id() }, version = item.Version() });
        await AskedAsync("item", named.StringProperty("code"));

        // A supplier that is switched off is not asked, and the next level is.
        await DeactivateSupplierAsync(world, named.Id());
        await AskedAsync("manufacturer", viaManufacturer.StringProperty("code"));

        await DeactivateSupplierAsync(world, viaManufacturer.Id());
        await AskedAsync("sub_group", viaSub.StringProperty("code"));

        // An item listed directly under a main group is asked of that group's suppliers.
        var direct = await CreateAsync(world, Items, new { code = "ITM-2", name = "Direct", productGroupId = main.Id() });
        (await ReadAsync(world, $"{At(Items, direct.Id())}/suppliers")).StringProperty("basis").ShouldBe("main_group");

        await DeactivateSupplierAsync(world, viaSub.Id());
        await AskedAsync("main_group", viaMain.StringProperty("code"));

        await DeactivateSupplierAsync(world, viaMain.Id());
        await AskedAsync(null);

        using var missing = await world.Person.GetAsync($"{At(Items, 123_456_789L)}/suppliers", world.Company, world.Branch);
        await missing.ProblemAsync(HttpStatusCode.NotFound, "item.not_found");
    }

    [Fact]
    public async Task Those_who_work_with_items_see_a_supplier_by_its_id_and_nothing_else()
    {
        var world = await SetUpAsync();
        var manufacturer = await MakerAsync(world, "COMEM");
        var supplier = await SupplierAsync(world, "Secret Trading LLC", new { manufacturerIds = new[] { manufacturer.Id() } }, email: "sales@secret-trading.example");
        var switchedOff = await SupplierAsync(world, "Dormant Trading LLC");
        await DeactivateSupplierAsync(world, switchedOff.Id());
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather", manufacturerIds = new[] { manufacturer.Id() }, supplierIds = new[] { supplier.Id() } });

        // A person who may see items and nothing of suppliers.
        var buyer = await AdminPerson.CreateAsync(platform, PermissionCodes.Procurement.Basic.Items.Item.View, PermissionCodes.Procurement.Basic.Items.Item.Create, PermissionCodes.Procurement.Basic.Items.Item.Edit);
        buyer.UseCompany(world.Company);
        buyer.AddBranch(world.Company, world.Branch);

        // The supplier list, with its names, is the Supplier screen's.
        using var supplierList = await buyer.GetAsync(Suppliers, world.Company, world.Branch);
        await supplierList.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");

        using var ids = await buyer.GetAsync($"{Suppliers}/id-options", world.Company, world.Branch);
        ids.StatusCode.ShouldBe(HttpStatusCode.OK, await ids.Content.ReadAsStringAsync(Ct));
        var offered = await ids.ReadJsonAsync();
        var codes = offered.EnumerateArray().Select(row => row.StringProperty("code")).ToList();
        codes.ShouldContain(supplier.StringProperty("code"));
        codes.ShouldNotContain(switchedOff.StringProperty("code"), "a supplier that is switched off is not offered");
        offered.EnumerateArray().ShouldAllBe(row => row.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).SequenceEqual(new[] { "code", "id", "name" }));
        offered.EnumerateArray().Single(row => row.Id() == supplier.Id()).StringProperty("name").ShouldBe("Secret Trading LLC");

        // Any signed-in person may ask, but somebody who works with neither items nor suppliers is told IDs alone, and cannot find out a name by searching for it.
        var stranger = await AdminPerson.CreateAsync(platform);
        stranger.UseCompany(world.Company);
        stranger.AddBranch(world.Company, world.Branch);
        using (var unnamed = await stranger.GetAsync($"{Suppliers}/id-options", world.Company, world.Branch))
        {
            var text = await unnamed.Content.ReadAsStringAsync(Ct);
            text.ShouldContain(supplier.StringProperty("code")!, Case.Sensitive);
            text.ShouldNotContain("Secret Trading", Case.Insensitive);
        }

        using (var guessed = await stranger.GetAsync($"{Suppliers}/id-options?search=secret", world.Company, world.Branch))
        {
            (await guessed.ReadJsonAsync()).GetArrayLength().ShouldBe(0);
        }

        // What the item says about its suppliers, and who is asked about it, is their IDs and names and nothing else of them.
        foreach (var url in new[] { At(Items, item.Id()), $"{At(Items, item.Id())}/suppliers", Items })
        {
            using var response = await buyer.GetAsync(url, world.Company, world.Branch);
            var text = await response.Content.ReadAsStringAsync(Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
            text.ShouldNotContain("secret-trading", Case.Insensitive);

            // The item and who is asked about it name the supplier, by its ID and name; the list of items does not name suppliers at all.
            if (url != Items)
            {
                text.ShouldContain(supplier.StringProperty("code")!, Case.Sensitive);
                var body = JsonDocument.Parse(text).RootElement.Clone();
                // The item also says what each supplier is approved for (manufacturers, by label); who is asked about it is the ID and name.
                var expected = url.EndsWith("/suppliers", StringComparison.Ordinal) ? new[] { "code", "id", "name" } : new[] { "approvals", "code", "id", "name" };
                body.GetProperty("suppliers").EnumerateArray().Single().EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToList().ShouldBe(expected);
            }
            else
            {
                text.ShouldNotContain("Secret Trading", Case.Insensitive);
            }
        }

        // They may name a supplier on an item, by its ID.
        using var current = await buyer.GetAsync(At(Items, item.Id()), world.Company, world.Branch);
        var version = (await current.ReadJsonAsync()).Version();
        var other = await SupplierAsync(world, "Another Trading LLC");
        using var saved = await buyer.PutAsync(At(Items, item.Id()), new { code = "ITM-1", name = "Breather", manufacturerIds = new[] { manufacturer.Id() }, supplierIds = new[] { supplier.Id(), other.Id() }, version }, world.Company, world.Branch);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    // ---- the same link, written from the supplier's window ---------------------------------------------------------------------

    [Fact]
    public async Task A_supplier_is_named_for_items_from_its_own_window_and_the_item_names_it_back_and_a_form_that_leaves_the_list_out_keeps_it()
    {
        var world = await SetUpAsync();
        var first = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather" });
        var second = await CreateAsync(world, Items, new { code = "ITM-2", name = "Relief valve" });
        var supplier = await SupplierAsync(world, "Falcon Fittings", new { itemIds = new[] { first.Id() } });
        var code = supplier.StringProperty("code")!;

        // The supplier names the item by its ID and name; the item names the supplier by its ID, and an enquiry for the item goes to it.
        LongsOf(supplier, "itemIds").ShouldBe([first.Id()]);
        supplier.GetProperty("items").EnumerateArray().Select(row => (row.Id(), row.StringProperty("code"), row.StringProperty("name"))).ShouldBe([(first.Id(), "ITM-1", "Breather")]);
        var named = await ReadAsync(world, At(Items, first.Id()));
        named.GetProperty("suppliers").EnumerateArray().Select(row => row.StringProperty("code")).ShouldBe([code]);
        (await ReadAsync(world, $"{At(Items, first.Id())}/suppliers")).StringProperty("basis").ShouldBe("item");
        named.Version().ShouldNotBe(first.Version(), "the item has changed, so a window of it that was open before is out of date");

        // A client that does not know the list cannot wipe it.
        var kept = await SaveAsync(world, Suppliers, supplier.Id(), new { code, name = "Falcon Fittings (renamed)", activeFrom = Since, version = supplier.Version() });
        LongsOf(kept, "itemIds").ShouldBe([first.Id()]);

        // One item taken away and another added in the same save: both items say so.
        var moved = await SaveAsync(world, Suppliers, supplier.Id(), new { code, name = "Falcon Fittings", activeFrom = Since, itemIds = new[] { second.Id() }, version = kept.Version() });
        LongsOf(moved, "itemIds").ShouldBe([second.Id()]);
        (await ReadAsync(world, At(Items, first.Id()))).GetProperty("suppliers").GetArrayLength().ShouldBe(0);
        (await ReadAsync(world, At(Items, second.Id()))).GetProperty("suppliers").EnumerateArray().Select(row => row.Id()).ShouldBe([supplier.Id()]);

        // An empty list takes them all away.
        var cleared = await SaveAsync(world, Suppliers, supplier.Id(), new { code, name = "Falcon Fittings", activeFrom = Since, itemIds = Array.Empty<long>(), version = moved.Version() });
        LongsOf(cleared, "itemIds").ShouldBeEmpty();
        (await ReadAsync(world, At(Items, second.Id()))).GetProperty("suppliers").GetArrayLength().ShouldBe(0);

        // The window of an item that was open before the supplier changed its list is refused, rather than undoing what was done.
        await RefusedSaveAsync(world, Items, first.Id(), new { code = "ITM-1", name = "Breather", version = first.Version() }, HttpStatusCode.Conflict, "conflict.stale_record");
    }

    [Fact]
    public async Task An_item_lists_the_supplier_named_last_first_whichever_window_named_it_and_the_ones_named_in_one_save_by_their_ids()
    {
        var world = await SetUpAsync();
        var first = await SupplierAsync(world, "Alpha Alloys", new { code = "SUP-A" });
        var second = await SupplierAsync(world, "Bravo Bearings", new { code = "SUP-B" });
        var third = await SupplierAsync(world, "Coral Couplings", new { code = "SUP-C" });
        static List<string?> NamedOn(JsonElement item) => [.. item.GetProperty("suppliers").EnumerateArray().Select(row => row.StringProperty("code"))];

        // Named in one save, they share its moment: they are in the order of their IDs, whatever order the form sent them in.
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather", supplierIds = new[] { third.Id(), first.Id() } });
        var other = await CreateAsync(world, Items, new { code = "ITM-2", name = "Relief valve", supplierIds = new[] { third.Id() } });
        NamedOn(item).ShouldBe(["SUP-A", "SUP-C"]);

        // A supplier that is added with items picked in its own window is at the top of each of them as soon as it is saved, although its ID comes last.
        var added = await SupplierAsync(world, "Zenith Valves", new { code = "SUP-Z", itemIds = new[] { item.Id(), other.Id() } });
        var named = await ReadAsync(world, At(Items, item.Id()));
        NamedOn(named).ShouldBe(["SUP-Z", "SUP-A", "SUP-C"]);
        NamedOn(await ReadAsync(world, At(Items, other.Id()))).ShouldBe(["SUP-Z", "SUP-C"]);

        // One that is named in the item's window after it goes above it.
        var saved = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather", supplierIds = new[] { second.Id(), added.Id(), first.Id(), third.Id() }, version = named.Version() });
        NamedOn(saved).ShouldBe(["SUP-B", "SUP-Z", "SUP-A", "SUP-C"]);

        // A save that names nobody new moves nobody, whatever order it sends them in.
        var renamed = await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather, silica gel", supplierIds = new[] { third.Id(), first.Id(), second.Id(), added.Id() }, version = saved.Version() });
        NamedOn(renamed).ShouldBe(["SUP-B", "SUP-Z", "SUP-A", "SUP-C"]);
    }

    [Fact]
    public async Task A_supplier_is_named_only_for_items_that_exist_and_are_offered_and_keeps_one_that_is_switched_off_and_one_that_is_deleted_comes_back_with_the_item()
    {
        var world = await SetUpAsync();
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather" });
        var other = await CreateAsync(world, Items, new { code = "ITM-2", name = "Relief valve" });
        var supplier = await SupplierAsync(world, "Falcon Fittings", new { itemIds = new[] { item.Id() } });
        var code = supplier.StringProperty("code")!;
        object Form(long[] items, uint version) => new { code, name = "Falcon Fittings", activeFrom = Since, itemIds = items, version };

        // A choice that is new must exist and be offered.
        await RefusedSaveAsync(world, Suppliers, supplier.Id(), Form([item.Id(), 123_456_789L], supplier.Version()), HttpStatusCode.BadRequest, "supplier.item_unavailable");
        await PostAsync(world, $"{At(Items, other.Id())}/deactivate");
        await RefusedSaveAsync(world, Suppliers, supplier.Id(), Form([item.Id(), other.Id()], supplier.Version()), HttpStatusCode.BadRequest, "supplier.item_unavailable");

        // An item the supplier is named for may be switched off, and stays named: the window can say what it is, and a save may keep it.
        await PostAsync(world, $"{At(Items, item.Id())}/deactivate");
        var read = await ReadAsync(world, At(Suppliers, supplier.Id()));
        read.GetProperty("items").EnumerateArray().Select(row => (row.Id(), row.GetProperty("isActive").GetBoolean())).ShouldBe([(item.Id(), false)]);
        var kept = await SaveAsync(world, Suppliers, supplier.Id(), Form([item.Id()], read.Version()));
        LongsOf(kept, "itemIds").ShouldBe([item.Id()]);

        // A deleted item is not shown, a save does not take it away, and it is named again when it is brought back.
        await DeleteAsync(world, Items, item.Id());
        var hidden = await ReadAsync(world, At(Suppliers, supplier.Id()));
        LongsOf(hidden, "itemIds").ShouldBeEmpty();
        var saved = await SaveAsync(world, Suppliers, supplier.Id(), Form([], hidden.Version()));
        LongsOf(saved, "itemIds").ShouldBeEmpty();
        await PostAsync(world, $"{At(Items, item.Id())}/restore");
        LongsOf(await ReadAsync(world, At(Suppliers, supplier.Id())), "itemIds").ShouldBe([item.Id()]);
    }

    [Fact]
    public async Task Naming_an_item_on_a_supplier_takes_the_right_to_change_items_but_saving_the_supplier_as_it_is_does_not()
    {
        var world = await SetUpAsync();
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather" });
        var supplier = await SupplierAsync(world, "Falcon Fittings");
        var code = supplier.StringProperty("code")!;

        // A person who may change suppliers and not items.
        var clerk = await AdminPerson.CreateAsync(platform, Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page));
        clerk.UseCompany(world.Company);
        clerk.AddBranch(world.Company, world.Branch);

        Task<HttpResponseMessage> SaveAsClerkAsync(string name, long[]? items, uint version)
        {
            var body = new Dictionary<string, object?> { ["code"] = code, ["name"] = name, ["activeFrom"] = Since, ["version"] = version };
            if (items is not null)
            {
                body["itemIds"] = items;
            }

            return clerk.PutAsync(At(Suppliers, supplier.Id()), body, world.Company, world.Branch);
        }

        using (var refused = await SaveAsClerkAsync("Falcon Fittings", [item.Id()], supplier.Version()))
        {
            await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        // The form without the list, or with the list as it is, is theirs to save.
        JsonElement saved;
        using (var plain = await SaveAsClerkAsync("Falcon Fittings and Sons", null, supplier.Version()))
        {
            plain.StatusCode.ShouldBe(HttpStatusCode.OK, await plain.Content.ReadAsStringAsync(Ct));
            saved = await plain.ReadJsonAsync();
        }

        using (var same = await SaveAsClerkAsync("Falcon Fittings", [], saved.Version()))
        {
            same.StatusCode.ShouldBe(HttpStatusCode.OK, await same.Content.ReadAsStringAsync(Ct));
            saved = await same.ReadJsonAsync();
        }

        // Given the right to change items, they may.
        clerk.Allow(PermissionCodes.Procurement.Basic.Items.Item.Edit);
        using var allowed = await SaveAsClerkAsync("Falcon Fittings", [item.Id()], saved.Version());
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK, await allowed.Content.ReadAsStringAsync(Ct));
        LongsOf(await allowed.ReadJsonAsync(), "itemIds").ShouldBe([item.Id()]);
    }

    [Fact]
    public async Task Naming_items_on_a_supplier_is_in_the_log_of_the_supplier_and_of_each_item_and_names_a_supplier_only_by_its_id()
    {
        var world = await SetUpAsync();
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather" });
        var other = await SupplierAsync(world, "Another Trading LLC");
        var otherCode = other.StringProperty("code")!;
        await SaveAsync(world, Items, item.Id(), new { code = "ITM-1", name = "Breather", supplierIds = new[] { other.Id() }, version = item.Version() });
        var supplier = await SupplierAsync(world, "Secret Trading LLC");
        var supplierCode = supplier.StringProperty("code")!;

        var seen = await ActivityWatch.DuringAsync(
            platform,
            async () => await SaveAsync(world, Suppliers, supplier.Id(), new { code = supplierCode, name = "Secret Trading LLC", activeFrom = Since, itemIds = new[] { item.Id() }, version = supplier.Version() }));

        // The supplier's own log says which items, by their IDs.
        var aboutSupplier = seen.Where(entry => entry.Entity == "Supplier" && entry.Description.StartsWith("Updated the items", StringComparison.Ordinal)).ShouldHaveSingleItem();
        aboutSupplier.Description.ShouldBe("Updated the items of Supplier 'Secret Trading LLC'");
        aboutSupplier.New!.Value.GetRawText().ShouldContain("ITM-1");

        // The item's own log says its suppliers as they were and as they are, by their IDs and by nothing else.
        var aboutItem = seen.Where(entry => entry.Entity == "Item").ShouldHaveSingleItem();
        (aboutItem.Type, aboutItem.Module, aboutItem.Section, aboutItem.RecordId).ShouldBe(("Update", "Procurement", "Basic", ActivityWatch.Id(item.Id())));
        aboutItem.Description.ShouldBe("Updated the suppliers of Item 'Breather'");
        var before = aboutItem.Old!.Value.GetRawText();
        var after = aboutItem.New!.Value.GetRawText();
        before.ShouldContain(otherCode);
        before.ShouldNotContain(supplierCode);
        after.ShouldContain(otherCode);
        after.ShouldContain(supplierCode);
        (before + after).ShouldNotContain("Trading", Case.Insensitive);
    }
}
