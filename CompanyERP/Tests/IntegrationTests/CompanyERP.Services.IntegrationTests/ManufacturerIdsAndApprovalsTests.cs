using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What an approved vendor list needs of the masters, through real HTTP on the real database: the dropdowns that search the server instead of listing everything, and what a supplier is approved for
/// on an item (one of the manufacturers it deals in, or local manufacture). A manufacturer is a supplier of the Manufacturer category (docs/adr/0063).
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ManufacturerIdsAndApprovalsTests(PlatformFixture platform)
{
    private const string ManufacturerOptions = "/api/v1/procurement/manufacturers/options";
    private const string Items = "/api/v1/procurement/items";
    private const string Suppliers = "/api/v1/operations/suppliers";
    private const string Since = "2026-03-01";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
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

    private static Task<JsonElement> MakerAsync(World world, string name, string? code = null, string? countryCode = null, bool active = true) =>
        MakerKit.MakeAsync(world.Person, world.Company, world.Branch, name, code, countryCode, active: active);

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

    private static async Task<JsonElement> RefusedAsync(World world, string url, object body, HttpStatusCode status, string? code = null)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.Branch);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> RefusedSaveAsync(World world, string url, long id, object body, HttpStatusCode status, string? code = null)
    {
        using var response = await world.Person.PutAsync(At(url, id), body, world.Company, world.Branch);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<List<JsonElement>> ListAsync(World world, string url) => [.. (await ReadAsync(world, url)).EnumerateArray()];

    private static async Task<List<long>> IdsAsync(World world, string url)
    {
        var body = await ReadAsync(world, url);
        var rows = body.ValueKind == JsonValueKind.Array ? body : body.GetProperty("items");
        return [.. rows.EnumerateArray().Select(row => row.Id())];
    }

    private static Task<JsonElement> SupplierAsync(World world, string code, string name = "Falcon Fittings", object? links = null)
    {
        var body = new Dictionary<string, object?> { ["code"] = code, ["name"] = name, ["activeFrom"] = Since };
        foreach (var property in links?.GetType().GetProperties() ?? [])
        {
            body[property.Name] = property.GetValue(links);
        }

        return CreateAsync(world, Suppliers, body);
    }

    private static object Approval(long? manufacturerId, string? remarks = null) => new { manufacturerId, remarks };

    private static object Named(long supplierId, params object[]? approvals) => approvals is null ? new { supplierId } : new { supplierId, approvals };

    private static Task<JsonElement> NameSuppliersAsync(World world, JsonElement item, params object[] suppliers) =>
        SaveAsync(world, Items, item.Id(), new { code = item.StringProperty("code"), name = item.StringProperty("name"), version = item.Version(), suppliers });

    private static JsonElement[] ApprovalsOf(JsonElement record, string list, long id) =>
        [.. record.GetProperty(list).EnumerateArray().Single(row => row.Id() == id).GetProperty("approvals").EnumerateArray()];

    private static bool IsNull(JsonElement record, string name) => record.GetProperty(name).ValueKind == JsonValueKind.Null;

    // ---- the dropdowns that search the server ---------------------------------------------------------------------------------

    [Fact]
    public async Task The_manufacturer_options_are_a_search_of_at_most_fifty_and_name_what_a_form_already_holds()
    {
        var world = await SetUpAsync();
        var makers = new List<JsonElement>();
        for (var number = 1; number <= 55; number++)
        {
            makers.Add(await MakerAsync(world, $"Cap Maker {number:D2}", $"CAP{number:D2}", "IT"));
        }

        var idle = await MakerAsync(world, "Cap Idle", "CAPIDLE", active: false);
        var plain = await SupplierAsync(world, "CAP-PLAIN", "Cap Plain Trading");

        var all = await ListAsync(world, ManufacturerOptions);
        all.Count.ShouldBe(50, "no more than fifty are ever offered");
        all.Select(option => option.StringProperty("name")).ShouldBe(all.Select(option => option.StringProperty("name")).Order(StringComparer.Ordinal), "by name");
        all.ShouldAllBe(option => option.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).SequenceEqual(new[] { "code", "countryCode", "id", "name" }));
        all.ShouldAllBe(option => option.StringProperty("code") != null, "a manufacturer always has an ID now");
        all.Select(option => option.Id()).ShouldNotContain(plain.Id(), "a supplier that is not a manufacturer is never offered as one");

        (await ListAsync(world, $"{ManufacturerOptions}?take=3")).Count.ShouldBe(3);
        (await ListAsync(world, $"{ManufacturerOptions}?take=500")).Count.ShouldBe(50);
        (await ListAsync(world, $"{ManufacturerOptions}?search=cap")).Count.ShouldBe(50);

        // Found by its ID or its name; a switched-off one is not offered by a search, and a supplier of another category is not found by its name or its ID.
        (await ListAsync(world, $"{ManufacturerOptions}?search=CAP17")).Select(option => option.Id()).ShouldBe([makers[16].Id()]);
        (await ListAsync(world, $"{ManufacturerOptions}?search=Maker%2042")).Select(option => option.Id()).ShouldBe([makers[41].Id()]);
        (await ListAsync(world, $"{ManufacturerOptions}?search=idle")).ShouldBeEmpty();
        (await ListAsync(world, $"{ManufacturerOptions}?search=plain")).ShouldBeEmpty("neither by its name nor by its ID");

        // What a form holds is named whatever its status, and alone when nothing is searched for; a supplier that is no manufacturer is named by nobody.
        var held = await ListAsync(world, $"{ManufacturerOptions}?ids={idle.Id()},{makers[3].Id()}");
        held.Select(option => option.Id()).ShouldBe([idle.Id(), makers[3].Id()], ignoreOrder: true);
        (await ListAsync(world, $"{ManufacturerOptions}?ids={idle.Id()}&search=CAP05")).Select(option => option.Id()).ShouldBe([idle.Id(), makers[4].Id()], ignoreOrder: true);
        (await ListAsync(world, $"{ManufacturerOptions}?ids=oops,,-4")).ShouldBeEmpty("an address that names no id names nobody");
        (await ListAsync(world, $"{ManufacturerOptions}?ids={plain.Id()}")).ShouldBeEmpty("another supplier's name cannot be read through here");
    }

    [Fact]
    public async Task The_supplier_ID_options_are_a_search_of_at_most_fifty_by_ID_or_name_and_show_nothing_else()
    {
        var world = await SetUpAsync();
        var suppliers = new List<JsonElement>();
        for (var number = 1; number <= 12; number++)
        {
            suppliers.Add(await SupplierAsync(world, $"V-{number:D4}", $"Secret Trading {number}"));
        }

        var idle = await SupplierAsync(world, "V-IDLE", "Idle Trading");
        using (var off = await world.Person.PostAsync($"{At(Suppliers, idle.Id())}/deactivate", new { reason = "No longer trading" }, world.Company, world.Branch))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var offered = await ListAsync(world, $"{Suppliers}/id-options");
        offered.Count.ShouldBe(12, "the switched-off one is not offered");
        offered.ShouldAllBe(option => option.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).SequenceEqual(new[] { "code", "id", "name" }));
        offered[0].StringProperty("name").ShouldBe("Secret Trading 1");

        (await ListAsync(world, $"{Suppliers}/id-options?take=5")).Count.ShouldBe(5);
        (await ListAsync(world, $"{Suppliers}/id-options?search=v-000")).Count.ShouldBe(9);
        (await ListAsync(world, $"{Suppliers}/id-options?search=0011")).Select(option => option.Id()).ShouldBe([suppliers[10].Id()]);
        (await ListAsync(world, $"{Suppliers}/id-options?search=idle")).ShouldBeEmpty();
        (await ListAsync(world, $"{Suppliers}/id-options?search=TRADING%2012")).Select(option => option.Id()).ShouldBe([suppliers[11].Id()], "a name is searched as well");
        (await ListAsync(world, $"{Suppliers}/id-options?ids={idle.Id()}")).Select(option => option.Id()).ShouldBe([idle.Id()], "what a form holds is named whatever its status");
    }

    [Fact]
    public async Task The_next_ID_proposed_for_a_supplier_or_an_item_follows_the_companys_own_pattern_not_the_numbers_a_list_brought()
    {
        var world = await SetUpAsync();
        await SupplierAsync(world, "SED-S001");
        await SupplierAsync(world, "91000020", "A vendor of ADNOC's list");
        await SupplierAsync(world, "91092547", "Another vendor of the list");
        (await ReadAsync(world, $"{Suppliers}/next-code")).StringProperty("code").ShouldBe("SED-S002");

        await CreateAsync(world, Items, new { code = "ITM-00001", name = "Mine" });
        await CreateAsync(world, Items, new { code = "122010", name = "From the list" });
        await CreateAsync(world, Items, new { code = "900085", name = "From the list too" });
        (await ReadAsync(world, $"{Items}/next-code")).StringProperty("code").ShouldBe("ITM-00002");
    }

    // ---- what a supplier is approved for on an item -----------------------------------------------------------------------------

    [Fact]
    public async Task A_supplier_is_approved_on_an_item_for_manufacturers_it_deals_in_or_for_local_manufacture_and_the_supplier_window_shows_it()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "CARRIER", "29010420");
        var harbour = await MakerAsync(world, "HARBOUR", "29002571");
        var supplier = await SupplierAsync(world, "91000020", "Falcon Fittings", new { manufacturerIds = new[] { carrier.Id() } });
        var item = await CreateAsync(world, Items, new { code = "122010", name = "COOLING UNITS" });

        var saved = await NameSuppliersAsync(world, item, Named(supplier.Id(), Approval(carrier.Id(), " Migrated "), Approval(null, "Its own make")));
        var named = saved.GetProperty("suppliers").EnumerateArray().Single();
        named.StringProperty("code").ShouldBe("91000020");
        // A supplier is shown by its ID and name and nothing else.
        named.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToList().ShouldBe(["approvals", "code", "id", "name"]);
        var approvals = named.GetProperty("approvals").EnumerateArray().ToArray();
        approvals.Length.ShouldBe(2);
        approvals[0].GetProperty("manufacturerId").GetInt64().ShouldBe(carrier.Id());
        approvals[0].StringProperty("manufacturer").ShouldBe("29010420 · CARRIER");
        approvals[0].StringProperty("remarks").ShouldBe("Migrated");
        IsNull(approvals[1], "manufacturerId").ShouldBeTrue("local manufacture has no manufacturer");
        IsNull(approvals[1], "manufacturer").ShouldBeTrue();
        approvals[1].StringProperty("remarks").ShouldBe("Its own make");

        // What the supplier deals in is the supplier's: nothing else can be approved.
        await RefusedSaveAsync(world, Items, item.Id(), new { code = "122010", name = "COOLING UNITS", version = saved.Version(), suppliers = new[] { Named(supplier.Id(), Approval(harbour.Id())) } }, HttpStatusCode.BadRequest, "item.approval_manufacturer_not_dealt");
        await RefusedSaveAsync(world, Items, item.Id(), new { code = "122010", name = "COOLING UNITS", version = saved.Version(), suppliers = new[] { Named(supplier.Id(), Approval(carrier.Id()), Approval(carrier.Id())) } }, HttpStatusCode.BadRequest, "item.approval_duplicate");
        await RefusedSaveAsync(world, Items, item.Id(), new { code = "122010", name = "COOLING UNITS", version = saved.Version(), suppliers = new[] { Named(supplier.Id(), Approval(null), Approval(null)) } }, HttpStatusCode.BadRequest, "item.approval_duplicate");
        var tooLong = await RefusedSaveAsync(world, Items, item.Id(), new { code = "122010", name = "COOLING UNITS", version = saved.Version(), suppliers = new[] { Named(supplier.Id(), Approval(carrier.Id(), new string('x', 501))) } }, HttpStatusCode.BadRequest);
        tooLong.FieldsOf().ShouldNotBeEmpty();

        // The supplier's window shows the same, and says it is changed in the item's.
        var window = await ReadAsync(world, At(Suppliers, supplier.Id()));
        ApprovalsOf(window, "items", item.Id()).Select(approval => approval.StringProperty("remarks")).ShouldBe(["Migrated", "Its own make"]);

        // An older form that names only the suppliers leaves what they are approved for; a list left out of a supplier does the same; a list changes it, an empty one clears it.
        var plain = await SaveAsync(world, Items, item.Id(), new { code = "122010", name = "COOLING UNITS", version = saved.Version(), supplierIds = new[] { supplier.Id() } });
        plain.GetProperty("suppliers").EnumerateArray().Single().GetProperty("approvals").GetArrayLength().ShouldBe(2);
        var left = await NameSuppliersAsync(world, plain, Named(supplier.Id(), null));
        left.GetProperty("suppliers").EnumerateArray().Single().GetProperty("approvals").GetArrayLength().ShouldBe(2);
        var reworded = await NameSuppliersAsync(world, left, Named(supplier.Id(), Approval(carrier.Id(), "Approved"), Approval(null, "Its own make")));
        ApprovalsOf(reworded, "suppliers", supplier.Id()).Select(approval => approval.StringProperty("remarks")).ShouldBe(["Approved", "Its own make"]);
        var cleared = await NameSuppliersAsync(world, reworded, Named(supplier.Id(), []));
        cleared.GetProperty("suppliers").EnumerateArray().Single().GetProperty("approvals").GetArrayLength().ShouldBe(0);

        // Taking the supplier off the item takes what it was approved for there; naming it again starts from nothing.
        var again = await NameSuppliersAsync(world, cleared, Named(supplier.Id(), Approval(carrier.Id())));
        ApprovalsOf(again, "suppliers", supplier.Id()).Length.ShouldBe(1);
        var gone = await NameSuppliersAsync(world, again);
        gone.GetProperty("suppliers").GetArrayLength().ShouldBe(0);
        var back = await NameSuppliersAsync(world, gone, Named(supplier.Id()));
        ApprovalsOf(back, "suppliers", supplier.Id()).Length.ShouldBe(0);
    }

    [Fact]
    public async Task What_a_supplier_is_approved_for_goes_with_a_manufacturer_taken_off_the_supplier_and_with_the_item_taken_off_it_and_that_is_in_the_items_log()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "CARRIER", "29010420");
        var harbour = await MakerAsync(world, "HARBOUR", "29002571");
        var supplier = await SupplierAsync(world, "91000020", "Secret Trading LLC", new { manufacturerIds = new[] { carrier.Id(), harbour.Id() } });
        var first = await CreateAsync(world, Items, new { code = "122010", name = "COOLING UNITS" });
        var second = await CreateAsync(world, Items, new { code = "122020", name = "A/C PACKAGES" });
        await NameSuppliersAsync(world, first, Named(supplier.Id(), Approval(carrier.Id()), Approval(harbour.Id())));
        await NameSuppliersAsync(world, second, Named(supplier.Id(), Approval(harbour.Id()), Approval(null)));
        var window = await ReadAsync(world, At(Suppliers, supplier.Id()));

        // Taking Harbour off the supplier takes it off both items, and says so once in the log of each, by IDs and nothing else.
        var seen = await ActivityWatch.DuringAsync(
            platform,
            async () => await SaveAsync(world, Suppliers, supplier.Id(), new { code = "91000020", name = "Secret Trading LLC", activeFrom = Since, manufacturerIds = new[] { carrier.Id() }, version = window.Version() }));
        var items = seen.Where(entry => entry.Entity == "Item").ToList();
        items.Count.ShouldBe(2);
        items.ShouldAllBe(entry => entry.Description.StartsWith("Updated the supplier approvals of Item", StringComparison.Ordinal));
        items.Select(entry => entry.Old!.Value.GetRawText() + entry.New!.Value.GetRawText()).ShouldAllBe(text => text.Contains("91000020: 29002571", StringComparison.Ordinal) && !text.Contains("Secret", StringComparison.OrdinalIgnoreCase));

        ApprovalsOf(await ReadAsync(world, At(Items, first.Id())), "suppliers", supplier.Id()).Select(approval => approval.GetProperty("manufacturerId").GetInt64()).ShouldBe([carrier.Id()]);
        var kept = ApprovalsOf(await ReadAsync(world, At(Items, second.Id())), "suppliers", supplier.Id());
        kept.Length.ShouldBe(1);
        IsNull(kept[0], "manufacturerId").ShouldBeTrue("local manufacture is not a manufacturer the supplier deals in");

        // Taking an item off the supplier takes what it was approved for there with it.
        var narrowed = await ReadAsync(world, At(Suppliers, supplier.Id()));
        await SaveAsync(world, Suppliers, supplier.Id(), new { code = "91000020", name = "Secret Trading LLC", activeFrom = Since, itemIds = new[] { second.Id() }, version = narrowed.Version() });
        ApprovalsOf(await ReadAsync(world, At(Items, second.Id())), "suppliers", supplier.Id()).Length.ShouldBe(1);
        (await ReadAsync(world, At(Items, first.Id()))).GetProperty("suppliers").GetArrayLength().ShouldBe(0);

        // A manufacturer nothing uses any more can be deleted; one the supplier deals in cannot.
        using var inUse = await world.Person.DeleteAsync(At(Suppliers, carrier.Id()), world.Company, world.Branch);
        await inUse.ProblemAsync(HttpStatusCode.Conflict, "supplier.used_as_manufacturer");
        var wider = await ReadAsync(world, At(Suppliers, supplier.Id()));
        await SaveAsync(world, Suppliers, supplier.Id(), new { code = "91000020", name = "Secret Trading LLC", activeFrom = Since, manufacturerIds = Array.Empty<long>(), version = wider.Version() });
        using var deleted = await world.Person.DeleteAsync(At(Suppliers, carrier.Id()), world.Company, world.Branch);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Taking_a_manufacturer_off_a_supplier_that_is_approved_for_items_by_it_takes_the_right_to_change_items()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "CARRIER", "29010420");
        var harbour = await MakerAsync(world, "HARBOUR", "29002571");
        var supplier = await SupplierAsync(world, "91000020", "Falcon Fittings", new { manufacturerIds = new[] { carrier.Id(), harbour.Id() } });
        var item = await CreateAsync(world, Items, new { code = "122010", name = "COOLING UNITS" });
        await NameSuppliersAsync(world, item, Named(supplier.Id(), Approval(carrier.Id())));

        // A person who may change suppliers and not items.
        var clerk = await AdminPerson.CreateAsync(platform, Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page));
        clerk.UseCompany(world.Company);
        clerk.AddBranch(world.Company, world.Branch);

        Task<HttpResponseMessage> SaveAsClerkAsync(long[] makers, uint version) =>
            clerk.PutAsync(At(Suppliers, supplier.Id()), new { code = "91000020", name = "Falcon Fittings", activeFrom = Since, manufacturerIds = makers, version }, world.Company, world.Branch);

        var window = await ReadAsync(world, At(Suppliers, supplier.Id()));

        // Harbour is approved nowhere: taking it off is the supplier's own business. Carrier is: that changes the item.
        JsonElement saved;
        using (var free = await SaveAsClerkAsync([carrier.Id()], window.Version()))
        {
            free.StatusCode.ShouldBe(HttpStatusCode.OK, await free.Content.ReadAsStringAsync(Ct));
            saved = await free.ReadJsonAsync();
        }

        using (var refused = await SaveAsClerkAsync([], saved.Version()))
        {
            await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        ApprovalsOf(await ReadAsync(world, At(Items, item.Id())), "suppliers", supplier.Id()).Length.ShouldBe(1, "nothing was taken");

        clerk.Allow(PermissionCodes.Procurement.Basic.Items.Item.Edit);
        using var allowed = await SaveAsClerkAsync([], saved.Version());
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK, await allowed.Content.ReadAsStringAsync(Ct));
        ApprovalsOf(await ReadAsync(world, At(Items, item.Id())), "suppliers", supplier.Id()).Length.ShouldBe(0);
    }

    [Fact]
    public async Task An_items_log_says_what_a_supplier_is_approved_for_by_IDs_only()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "CARRIER", "29010420");
        var supplier = await SupplierAsync(world, "91000020", "Secret Trading LLC", new { manufacturerIds = new[] { carrier.Id() } });
        var item = await CreateAsync(world, Items, new { code = "122010", name = "COOLING UNITS" });

        var seen = await ActivityWatch.DuringAsync(
            platform,
            async () => await NameSuppliersAsync(world, item, Named(supplier.Id(), Approval(carrier.Id(), "Migrated"), Approval(null))));
        var entry = seen.Where(row => row.Entity == "Item").ShouldHaveSingleItem();
        entry.Description.ShouldBe("Updated the suppliers, supplier approvals of Item 'COOLING UNITS'");
        var after = entry.New!.Value.GetRawText();
        after.ShouldContain("91000020");
        after.ShouldContain("91000020: 29010420");
        after.ShouldContain("91000020: local");
        (entry.Old!.Value.GetRawText() + after).ShouldNotContain("Secret", Case.Insensitive);
    }

    [Fact]
    public async Task The_manufacturers_a_supplier_deals_in_are_read_for_the_item_window_by_whoever_may_view_items_and_an_unknown_supplier_is_not_found()
    {
        var world = await SetUpAsync();
        var carrier = await MakerAsync(world, "CARRIER", "29010420", "US");
        var harbour = await MakerAsync(world, "HARBOUR", "29002571");
        await MakerAsync(world, "NOBODY'S", "29000001");
        var supplier = await SupplierAsync(world, "91000020", "Secret Trading LLC", new { manufacturerIds = new[] { carrier.Id(), harbour.Id() } });

        // A manufacturer the supplier deals in that has been switched off since is still read: it may be approved for already.
        await MakerKit.DeactivateAsync(world.Person, world.Company, world.Branch, harbour.Id());

        var read = await ListAsync(world, $"{Items}/suppliers/{supplier.Id()}/manufacturers");
        read.Select(option => option.Id()).ShouldBe([carrier.Id(), harbour.Id()], "the ones it deals in by name, a switched-off one too (it may be approved already)");
        read.ShouldAllBe(option => option.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).SequenceEqual(new[] { "code", "countryCode", "id", "name" }));

        using var unknown = await world.Person.GetAsync($"{Items}/suppliers/999999999/manufacturers", world.Company, world.Branch);
        await unknown.ProblemAsync(HttpStatusCode.NotFound, "supplier.not_found");

        // It takes the right to view items, and shows no supplier but by the ID the caller already has.
        var supplierClerk = await AdminPerson.CreateAsync(platform, Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page));
        supplierClerk.UseCompany(world.Company);
        supplierClerk.AddBranch(world.Company, world.Branch);
        using var refused = await supplierClerk.GetAsync($"{Items}/suppliers/{supplier.Id()}/manufacturers", world.Company, world.Branch);
        await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        using var plainRead = await world.Person.GetAsync($"{Items}/suppliers/{supplier.Id()}/manufacturers", world.Company, world.Branch);
        (await plainRead.Content.ReadAsStringAsync(Ct)).ShouldNotContain("Secret", Case.Insensitive);
    }
}
