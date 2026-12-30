using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>/api/v1/operations/rfqs</c> and <c>rfq-files</c> through real HTTP, on the real database: an RFQ is made in a branch with the company's own number, keeps its lines and its
/// customer's files, finds its items and the suppliers that supply them (by ID and name), and cannot be changed once others rely on it.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class RfqsTests(PlatformFixture platform)
{
    private const string Rfqs = "/api/v1/operations/rfqs";
    private const string Uploads = "/api/v1/operations/rfq-files";
    private const string Customers = "/api/v1/operations/customers";
    private const string Suppliers = "/api/v1/operations/suppliers";
    private const string Units = "/api/v1/procurement/units-of-measure";
    private const string Groups = "/api/v1/procurement/product-groups";
    private const string Items = "/api/v1/procurement/items";
    private const string Since = "2026-03-01";

    private static readonly byte[] Pdf = "%PDF-1.4\n1 0 obj << >> endobj\ntrailer << >>\n%%EOF\n"u8.ToArray();

    /// <summary>16 x 8 pixels.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAABbElEQVR42gXBAasIQRAA4Cml1BPrRRHRKI7juHaz2WytdlqtjuMYiohoicirpxFRREQREUVEFBFRREQREaWU8nN8H0AFk2uY1cDCFoyB1RbWO9juYX+AoxHOJLiS4U4HT3p4M8AXBphQqam1mtOoxa2yRpFVG53a6dXBoI5FdS6pa1nd69SzXr0b1DdWMLHC0RrnNbi0RWdwjcXNDnd7PBzwRMQLCW9kfNDhix4/DPiDESZVekat5zd6eau90Wut3ur0Xq/Hgj4V9aWkb2X9qNOvev1p0L9Yw0hFM2ta0JBuKRhaZ2mbo32exgOdjnQ50e1Mjzt63dPngX4zwZSKZ9e8qOEVLUfDGyzvcHzAswQ+G/lq4ruZn3b8tuevA/9hhmlVmVuXJU1Z2ZZkyiZbdrlyyJfjoZyP5Xoq93N53pX3ffk+lL9cYHolWMuyRla1ko1ssbLHyREvJ4NcjHIzycMsLzv52MvPQf6x/AcfvHMBqWZOUgAAAABJRU5ErkJggg==");

    private static byte[] Xls() => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0, 0, 0, 0, 0];

    private static byte[] Zip(params string[] names)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in names)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open());
                writer.Write("<x/>");
            }
        }

        return stream.ToArray();
    }

    private static byte[] Xlsx() => Zip("[Content_Types].xml", "xl/workbook.xml");

    private static byte[] Docx() => Zip("[Content_Types].xml", "word/document.xml");

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] RfqRights() =>
    [
        .. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page),
        PermissionCodes.Operations.Activity.Rfqs.Rfq.Send,
        PermissionCodes.Operations.Activity.Rfqs.Rfq.Export,
        PermissionCodes.Operations.Activity.Rfqs.Rfq.Print,
    ];

    private static string[] Keeper() =>
    [
        .. RfqRights(),
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Records(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page),
        .. Records(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Page),
    ];

    private sealed record World(AdminPerson Person, long Company, long First, long Second, long Customer, long Unit);

    private async Task<World> SetUpAsync()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var first = (await person.MakeBranchAsync(company)).Id();
        var second = (await person.MakeBranchAsync(company)).Id();
        var world = new World(person, company, first, second, 0, 0);
        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas" });
        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        return world with { Customer = customer.Id(), Unit = unit.Id() };
    }

    /// <summary>A manufacturer: a supplier of the Manufacturer category (docs/adr/0063), made in the world's first branch.</summary>
    private static Task<JsonElement> MakerAsync(World world, string name, string? code = null, bool active = true, IEnumerable<string>? aliases = null) =>
        MakerKit.MakeAsync(world.Person, world.Company, world.First, name, code, aliases: aliases, active: active);

    private static bool Nothing(JsonElement record, string name) => !record.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null;

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static Dictionary<string, object?> Body(World world, params (string Key, object? Value)[] more)
    {
        var body = new Dictionary<string, object?> { ["customerId"] = world.Customer };
        foreach (var (key, value) in more)
        {
            body[key] = value;
        }

        return body;
    }

    private static Dictionary<string, object?> Line(string description, decimal quantity = 1, params (string Key, object? Value)[] more)
    {
        var line = new Dictionary<string, object?> { ["description"] = description, ["quantity"] = quantity };
        foreach (var (key, value) in more)
        {
            line[key] = value;
        }

        return line;
    }

    private static async Task<JsonElement> CreateAsync(World world, string url, object body, long? branch = null)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static Task<JsonElement> CreateRfqAsync(World world, object? body = null, long? branch = null) => CreateAsync(world, Rfqs, body ?? Body(world), branch);

    private static async Task<JsonElement> ReadAsync(World world, string url, long? branch = null)
    {
        using var response = await world.Person.GetAsync(url, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static Task<JsonElement> GetRfqAsync(World world, long id, long? branch = null, bool includeDeleted = false) =>
        ReadAsync(world, includeDeleted ? $"{At(Rfqs, id)}?includeDeleted=true" : At(Rfqs, id), branch);

    private static async Task<JsonElement> SaveAsync(World world, long id, object body, long? branch = null)
    {
        using var response = await world.Person.PutAsync(At(Rfqs, id), body, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> RefusedCreateAsync(World world, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PostAsync(Rfqs, body, world.Company, world.First);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> RefusedSaveAsync(World world, long id, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PutAsync(At(Rfqs, id), body, world.Company, world.First);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> PostAsync(World world, string url, object? body = null)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task DeleteAsync(World world, string url)
    {
        using var response = await world.Person.DeleteAsync(url, world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
    }

    private static List<JsonElement> Rows(JsonElement record, string list) => [.. record.GetProperty(list).EnumerateArray()];

    private static async Task<List<long>> ListAsync(World world, string query = "", long? branch = null, bool withBranch = true)
    {
        using var response = withBranch
            ? await world.Person.GetAsync(Rfqs + query, world.Company, branch ?? world.First)
            : await world.Person.GetAsync(Rfqs + query, world.Company);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(row => row.Id())];
    }

    /// <summary>The running part of an RFQ's number (<c>RFQ-26-00007</c> is 7).</summary>
    private static int Sequence(JsonElement rfq) => int.Parse(rfq.Text("number")![^5..], CultureInfo.InvariantCulture);

    private static Task SetStatusAsync(long id, string status) =>
        AdminDb.ExecuteAsync("UPDATE administration.rfqs SET status = @status WHERE id = @id", ("status", status), ("id", id));

    private async Task<long> UploadAsync(World world, string name, byte[] content, string? purpose = null)
    {
        using var response = await UploadRawAsync(world.Person, world, name, content, purpose);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.ReadJsonAsync()).Id();
    }

    private async Task<HttpResponseMessage> UploadRawAsync(AdminPerson person, World world, string name, byte[] content, string? purpose = null)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Uploads);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", person.Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(ErpHeaders.BranchId, world.First.ToString(CultureInfo.InvariantCulture));
        var form = new MultipartFormDataContent { { new ByteArrayContent(content), "file", name } };
        if (purpose is not null)
        {
            form.Add(new StringContent(purpose), "purpose");
        }

        request.Content = form;
        return await client.SendAsync(request, Ct);
    }

    /// <summary>A person who may do something with RFQs and nothing else, working in the company's branches.</summary>
    private async Task<AdminPerson> PersonAsync(World world, params string[] permissions)
    {
        var person = await AdminPerson.CreateAsync(platform, permissions);
        person.UseCompany(world.Company);
        person.AddBranch(world.Company, world.First);
        person.AddBranch(world.Company, world.Second);
        return person;
    }

    // ---- making one ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_RFQ_is_made_with_the_companys_own_number_and_everything_its_form_holds()
    {
        var world = await SetUpAsync();
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather", unitId = world.Unit });

        var rfq = await CreateRfqAsync(world, Body(
            world,
            ("customerRfqNumber", " 6000158172 "),
            ("rfqDate", "2026-11-27"),
            ("title", "Transformers"),
            ("buyerName", "Elena Marsh"),
            ("buyerEmail", "buyer@example.test"),
            ("currency", "usd"),
            ("incoterm", "DDU"),
            ("incotermPlace", "Micco Store"),
            ("shipTo", "Site 4"),
            ("remarks", "Urgent"),
            ("lines", new object[]
            {
                Line(
                    "BREATHER, OLTC",
                    1,
                    ("customerLineReference", "00010"),
                    ("itemId", item.Id()),
                    ("customerMaterialNumber", "120013161910"),
                    ("unitId", world.Unit),
                    ("requiredDate", "2027-01-15"),
                    ("specification", "Class: BREATHER"),
                    ("manufacturerName", "COMEM"),
                    ("partNumber", "EC2DA"),
                    ("details", new[] { new { label = "Tag", value = "T-101" }, new { label = "Plant", value = "Habshan" } })),
                Line("Gasket", 2.5m),
            })));

        rfq.Text("number")!.ShouldMatch(@"^RFQ-\d{2}-\d{5}$");
        rfq.Text("number")![4..6].ShouldBe((TimeProvider.System.GetUtcNow().Year % 100).ToString("D2", CultureInfo.InvariantCulture));
        rfq.Text("status").ShouldBe("draft");
        rfq.Flag("isChangeable").ShouldBeTrue();
        rfq.GetProperty("customerId").GetInt64().ShouldBe(world.Customer);
        rfq.Text("customerName").ShouldBe("Gulf Gas");
        rfq.Text("customerRfqNumber").ShouldBe("6000158172");
        rfq.Text("rfqDate").ShouldBe("2026-11-27");
        rfq.Text("currency").ShouldBe("USD");
        rfq.Text("incoterm").ShouldBe("DDU");
        rfq.Text("buyerEmail").ShouldBe("buyer@example.test");
        rfq.Text("createdByName").ShouldBe($"Test {world.Person.Username}");
        rfq.GetProperty("branchId").GetInt64().ShouldBe(world.First);

        var lines = Rows(rfq, "lines");
        lines.Select(line => line.GetProperty("lineNumber").GetInt32()).ShouldBe([1, 2]);
        lines[0].Text("itemCode").ShouldBe("ITM-1");
        lines[0].Text("itemName").ShouldBe("Breather");
        lines[0].Text("unitCode").ShouldBe("EA");
        lines[0].Text("customerLineReference").ShouldBe("00010");
        lines[0].Text("customerMaterialNumber").ShouldBe("120013161910");
        lines[0].Text("requiredDate").ShouldBe("2027-01-15");
        lines[0].GetProperty("details").EnumerateArray().Select(detail => (detail.Text("label"), detail.Text("value"))).ShouldBe([("Tag", "T-101"), ("Plant", "Habshan")]);
        lines[1].Text("description").ShouldBe("Gasket");
        lines[1].GetProperty("quantity").GetDecimal().ShouldBe(2.5m);
        Nothing(lines[1], "itemId").ShouldBeTrue();
        Nothing(lines[1], "suppliers").ShouldBeTrue("a line with no item has no suppliers to name");

        (await GetRfqAsync(world, rfq.Id())).ShouldBeTheSameRecordAs(rfq);
    }

    [Fact]
    public async Task The_numbers_follow_one_another_in_the_company_whichever_branch_and_however_many_are_made_at_once_and_each_company_numbers_its_own()
    {
        var world = await SetUpAsync();

        // Six at once, from two branches, the very first ones of the company: each takes a number of its own, and there is no gap.
        var made = await Task.WhenAll(Enumerable.Range(0, 6).Select(index => CreateRfqAsync(world, Body(world, ("title", $"At once {index}")), index % 2 == 0 ? world.First : world.Second)));

        made.Select(Sequence).Order().ToList().ShouldBe([1, 2, 3, 4, 5, 6]);
        made.Select(rfq => rfq.Text("number")).Distinct().Count().ShouldBe(6);
        Sequence(await CreateRfqAsync(world)).ShouldBe(7);

        // Another company starts again at one, and has its own customer.
        var other = (await world.Person.MakeCompanyAsync()).Id();
        world.Person.UseCompany(other);
        var branch = (await world.Person.MakeBranchAsync(other)).Id();
        var otherWorld = new World(world.Person, other, branch, branch, 0, 0);
        var customer = await CreateAsync(otherWorld, Customers, new { code = AdminNames.Code("CUS"), name = "Desert Oil" });
        Sequence(await CreateRfqAsync(otherWorld with { Customer = customer.Id() }, Body(otherWorld with { Customer = customer.Id() }))).ShouldBe(1);
    }

    [Fact]
    public async Task A_deleted_RFQs_number_is_never_given_to_another()
    {
        var world = await SetUpAsync();
        var first = await CreateRfqAsync(world);
        await DeleteAsync(world, At(Rfqs, first.Id()));

        Sequence(await CreateRfqAsync(world)).ShouldBe(Sequence(first) + 1);

        // Brought back, it has its own number still.
        await PostAsync(world, $"{At(Rfqs, first.Id())}/restore");
        (await GetRfqAsync(world, first.Id())).Text("number").ShouldBe(first.Text("number"));
    }

    // ---- the customer, the items and the units ---------------------------------------------------------------------------------

    [Fact]
    public async Task An_RFQ_needs_a_customer()
    {
        var world = await SetUpAsync();

        var missing = await RefusedCreateAsync(world, new { title = "No customer" }, HttpStatusCode.BadRequest, null!);
        missing.FieldErrors("customerId").ShouldNotBeEmpty();

        // Nothing was made: the first RFQ of the company is number one.
        Sequence(await CreateRfqAsync(world)).ShouldBe(1);
    }

    [Fact]
    public async Task Choosing_a_customer_that_is_unknown_switched_off_or_another_companys_is_refused()
    {
        var world = await SetUpAsync();
        var off = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Old Customer" });
        await PostAsync(world, $"{At(Customers, off.Id())}/deactivate", new { reason = "Closed" });

        await RefusedCreateAsync(world, new Dictionary<string, object?> { ["customerId"] = 999_999_999_999 }, HttpStatusCode.BadRequest, "rfq.customer_unavailable");
        await RefusedCreateAsync(world, new Dictionary<string, object?> { ["customerId"] = off.Id() }, HttpStatusCode.BadRequest, "rfq.customer_unavailable");

        var other = (await world.Person.MakeCompanyAsync()).Id();
        world.Person.UseCompany(other);
        var otherBranch = (await world.Person.MakeBranchAsync(other)).Id();
        var otherWorld = new World(world.Person, other, otherBranch, otherBranch, 0, 0);
        var foreign = await CreateAsync(otherWorld, Customers, new { code = AdminNames.Code("CUS"), name = "Foreign" });
        await RefusedCreateAsync(world, new Dictionary<string, object?> { ["customerId"] = foreign.Id() }, HttpStatusCode.BadRequest, "rfq.customer_unavailable");
    }

    [Fact]
    public async Task An_RFQ_keeps_the_customer_it_has_when_the_customer_is_switched_off_later()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world, Body(world, ("title", "First")));
        await PostAsync(world, $"{At(Customers, world.Customer)}/deactivate", new { reason = "Closed" });

        var saved = await SaveAsync(world, rfq.Id(), Body(world, ("title", "Second"), ("version", rfq.Version())));

        saved.Text("title").ShouldBe("Second");
        saved.Text("customerName").ShouldBe("Gulf Gas", "an RFQ shows the customer it has");
    }

    [Fact]
    public async Task A_line_chooses_only_items_and_units_that_are_offered_and_keeps_what_it_has_when_that_is_switched_off()
    {
        var world = await SetUpAsync();
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather" });
        var off = await CreateAsync(world, Items, new { code = "ITM-2", name = "Old item" });
        await PostAsync(world, $"{At(Items, off.Id())}/deactivate");
        var offUnit = await CreateAsync(world, Units, new { code = "OLD", name = "Old unit" });
        await PostAsync(world, $"{At(Units, offUnit.Id())}/deactivate");

        await RefusedCreateAsync(world, Body(world, ("lines", new object[] { Line("A", 1, ("itemId", off.Id())) })), HttpStatusCode.BadRequest, "rfq.item_unavailable");
        await RefusedCreateAsync(world, Body(world, ("lines", new object[] { Line("A", 1, ("itemId", 999_999_999_999)) })), HttpStatusCode.BadRequest, "rfq.item_unavailable");
        await RefusedCreateAsync(world, Body(world, ("lines", new object[] { Line("A", 1, ("unitId", offUnit.Id())) })), HttpStatusCode.BadRequest, "rfq.unit_unavailable");

        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[] { Line("A", 1, ("itemId", item.Id()), ("unitId", world.Unit)) })));
        await PostAsync(world, $"{At(Items, item.Id())}/deactivate");
        await PostAsync(world, $"{At(Units, world.Unit)}/deactivate");

        // What the line already has may stay; a new line cannot choose them.
        var line = Rows(rfq, "lines").Single();
        var kept = await SaveAsync(world, rfq.Id(), Body(world, ("version", rfq.Version()), ("lines", new object[] { Line("A changed", 3, ("id", line.Id()), ("itemId", item.Id()), ("unitId", world.Unit)) })));
        Rows(kept, "lines").Single().Text("itemCode").ShouldBe("ITM-1");
        await RefusedSaveAsync(
            world,
            rfq.Id(),
            Body(world, ("version", kept.Version()), ("lines", new object[] { Line("A", 1, ("id", line.Id()), ("itemId", item.Id())), Line("B", 1, ("itemId", item.Id())) })),
            HttpStatusCode.BadRequest,
            "rfq.item_unavailable");
    }

    // ---- a line that asks for a new item ---------------------------------------------------------------------------------------

    [Fact]
    public async Task A_line_that_asks_for_a_new_item_has_it_made_with_the_RFQ_and_the_customers_number_is_remembered_on_it()
    {
        var world = await SetUpAsync();
        var main = await CreateAsync(world, Groups, new { level = "main", number = "12", description = "Air conditioning" });
        var sub = await CreateAsync(world, Groups, new { level = "sub", number = "1220", description = "Breathers", parentId = main.Id() });
        var manufacturer = await MakerAsync(world, "COMEM");

        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[]
        {
            Line(
                "BREATHER, OLTC,PWR XFMR",
                1,
                ("customerMaterialNumber", "120013161910"),
                ("specification", "Class: BREATHER"),
                ("unitId", world.Unit),
                ("partNumber", "EC2DA"),
                ("newItem", new { code = "ITM-00001", name = "Breather", productGroupId = sub.Id(), manufacturerId = manufacturer.Id() })),
        })));

        var line = Rows(rfq, "lines").Single();
        line.GetProperty("itemId").GetInt64().ShouldBeGreaterThan(0);
        line.Text("itemCode").ShouldBe("ITM-00001");
        line.Text("itemName").ShouldBe("Breather");

        // The item is as the line says, and knows the customer's number.
        var item = await ReadAsync(world, At(Items, line.GetProperty("itemId").GetInt64()));
        item.Text("specification").ShouldBe("Class: BREATHER");
        item.Text("unit").ShouldBe("EA");
        Rows(item, "manufacturers").Select(maker => maker.Text("partNumber")).ShouldBe(["EC2DA"], "the line's part number is the number the manufacturer it names gives the item");
        item.GetProperty("subGroup").Text("description").ShouldBe("Breathers");
        item.GetProperty("mainGroup").Text("description").ShouldBe("Air conditioning");
        Rows(item, "manufacturers").Select(maker => MakerKit.NameOf(maker.Text("name"))).ShouldBe(["COMEM"]);
        var number = Rows(item, "customerCodes").Single();
        number.Text("materialNumber").ShouldBe("120013161910");
        number.Text("customerName").ShouldBe("Gulf Gas");

        // Saving the RFQ again does not make it again: the line names the item.
        var saved = await SaveAsync(world, rfq.Id(), Body(world, ("version", rfq.Version()), ("lines", new object[]
        {
            Line("BREATHER, OLTC,PWR XFMR", 1, ("id", line.Id()), ("itemId", line.GetProperty("itemId").GetInt64()), ("customerMaterialNumber", "120013161910")),
        })));
        Rows(saved, "lines").Single().Text("itemCode").ShouldBe("ITM-00001");
        (await ReadAsync(world, $"{Items}?search=breather")).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task A_new_item_takes_the_manufacturer_its_line_names_when_the_company_has_one_by_that_name_and_otherwise_none()
    {
        // Found by importing a customer's RFQ: its new items had no manufacturer, so nobody could be asked about them (suppliers are found through the item's manufacturer).
        // Two manufacturers may share a name (their IDs tell them apart) and then it finds none: nothing is guessed; a switched-off one is not offered for a new item.
        var world = await SetUpAsync();
        await MakerAsync(world, "COMEM", aliases: ["COMEM S.p.A."]);
        await MakerAsync(world, "Idle Ltd", active: false);
        var chosen = await MakerAsync(world, "Chosen Maker");

        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[]
        {
            Line("By its name", 1, ("manufacturerName", "comem"), ("newItem", new { name = "By its name" })),
            Line("By another name", 1, ("manufacturerName", "Comem S.P.A."), ("newItem", new { name = "By another name" })),
            Line("Switched off", 1, ("manufacturerName", "Idle Ltd"), ("newItem", new { name = "Switched off" })),
            Line("Nobody", 1, ("manufacturerName", "Nobody Ltd"), ("newItem", new { name = "Nobody" })),
            Line("Chosen", 1, ("manufacturerName", "COMEM"), ("newItem", new { name = "Chosen", manufacturerId = chosen.Id() })),
        })));

        var made = new List<string?>();
        foreach (var line in Rows(rfq, "lines"))
        {
            var item = await ReadAsync(world, At(Items, line.GetProperty("itemId").GetInt64()));
            made.Add(Rows(item, "manufacturers").Select(maker => MakerKit.NameOf(maker.Text("name"))).SingleOrDefault());
        }

        made.ShouldBe(["COMEM", "COMEM", null, null, "Chosen Maker"], "by its name, by another name, not a switched-off one, not a name nobody goes by, and what the person chose wins");
    }

    [Fact]
    public async Task A_line_with_no_item_says_which_manufacturer_it_names_by_its_own_name_or_another_one_and_a_line_with_an_item_does_not()
    {
        // The window that makes an item for a line starts it with the manufacturer the customer's file names, found in the words the company knows its manufacturers by (the same rule that
        // gives a line's new item its manufacturer): none for a name nobody goes by, a switched-off manufacturer, a line with no name, and a line that already has its item.
        var world = await SetUpAsync();
        var comem = await MakerAsync(world, "COMEM", aliases: ["COMEM S.p.A.: ITALY"]);
        await MakerAsync(world, "Idle Ltd", active: false);
        var held = await CreateAsync(world, Items, new { code = "ITM-1", name = "Existing" });

        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[]
        {
            Line("By its name", 1, ("manufacturerName", "comem")),
            Line("By another name", 1, ("manufacturerName", "Comem S.P.A.: Italy")),
            Line("Switched off", 1, ("manufacturerName", "Idle Ltd")),
            Line("Nobody", 1, ("manufacturerName", "Nobody Ltd")),
            Line("Names none"),
            Line("Has its item", 1, ("itemId", held.Id()), ("manufacturerName", "COMEM")),
        })));

        static List<long?> Makers(JsonElement record) =>
            [.. Rows(record, "lines").Select(line => Nothing(line, "manufacturerId") ? (long?)null : line.GetProperty("manufacturerId").GetInt64())];

        var expected = new List<long?> { comem.Id(), comem.Id(), null, null, null, null };
        Makers(rfq).ShouldBe(expected);
        Makers(await ReadAsync(world, At(Rfqs, rfq.Id()))).ShouldBe(expected, "read again, it says the same");
    }

    [Fact]
    public async Task A_line_that_gives_the_manufacturers_number_finds_it_by_its_ID_first_and_a_name_two_manufacturers_share_finds_neither()
    {
        // ADNOC's SAP form writes the manufacturer as "0029019327 -COMEM": its number is the manufacturer's ID in the approved vendor list, and two manufacturers of one name tell themselves apart
        // by it. The number is looked for first (leading zeros do not count); a name both go by finds none of them, because nothing is guessed.
        var world = await SetUpAsync();
        var first = await MakerAsync(world, "COMEM", "29019327");
        var second = await MakerAsync(world, "COMEM", "29035265");
        object[] Number(string value) => [new { label = "Manufacturer number", value }];

        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[]
        {
            Line("By its number", 1, ("manufacturerName", "COMEM"), ("details", Number("0029019327 -COMEM"))),
            Line("By the other number", 1, ("manufacturerName", "COMEM"), ("details", Number("29035265"))),
            Line("By a number alone", 1, ("details", Number("0029035265 -SOMEBODY"))),
            Line("By a name two share", 1, ("manufacturerName", "COMEM")),
            Line("A number nobody has", 1, ("manufacturerName", "COMEM"), ("details", Number("0099999999 -COMEM"))),
        })));

        static List<long?> Makers(JsonElement record) =>
            [.. Rows(record, "lines").Select(line => Nothing(line, "manufacturerId") ? (long?)null : line.GetProperty("manufacturerId").GetInt64())];

        var expected = new List<long?> { first.Id(), second.Id(), second.Id(), null, null };
        Makers(rfq).ShouldBe(expected);
        Makers(await ReadAsync(world, At(Rfqs, rfq.Id()))).ShouldBe(expected, "read again, it says the same");
    }

    [Fact]
    public async Task An_item_made_on_its_own_is_named_for_a_line_that_had_none_by_saving_the_RFQ_and_a_customer_number_it_already_has_is_not_added_twice()
    {
        // What the import does after the person has made the missing items in the item's own window: the RFQ is saved with those items named on its lines. The line keeps its place,
        // the item keeps the customer's number it was made with (once), and the RFQ's own save asked nothing of the person that the item window had not.
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[]
        {
            Line("BREATHER, OLTC,PWR XFMR", 2, ("customerMaterialNumber", "120013161910"), ("partNumber", "EC2DA"), ("unitId", world.Unit)),
        })));
        var line = Rows(rfq, "lines").Single();
        Nothing(line, "itemId").ShouldBeTrue();

        var item = await CreateAsync(world, Items, new
        {
            code = "ITM-00001",
            name = "Breather",
            unitId = world.Unit,
            customerCodes = new[] { new { customerId = world.Customer, materialNumber = "120013161910" } },
        });

        var saved = await SaveAsync(world, rfq.Id(), Body(world, ("version", rfq.Version()), ("lines", new object[]
        {
            Line("BREATHER, OLTC,PWR XFMR", 2, ("id", line.Id()), ("itemId", item.Id()), ("customerMaterialNumber", "120013161910"), ("partNumber", "EC2DA"), ("unitId", world.Unit)),
        })));

        var linked = Rows(saved, "lines").Single();
        linked.Id().ShouldBe(line.Id());
        linked.Text("itemCode").ShouldBe("ITM-00001");
        Nothing(linked, "manufacturerId").ShouldBeTrue("a line that has its item names no manufacturer to start one with");
        Rows(await ReadAsync(world, At(Items, item.Id())), "customerCodes").Select(code => code.Text("materialNumber")).ShouldBe(["120013161910"]);
        (await ReadAsync(world, $"{Items}?search=breather")).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task A_new_item_is_refused_when_its_id_or_the_customers_number_is_already_taken_or_asked_for_twice_and_then_nothing_is_made()
    {
        var world = await SetUpAsync();
        var first = await CreateRfqAsync(world, Body(world, ("lines", new object[]
        {
            Line("First", 1, ("customerMaterialNumber", "777"), ("newItem", new { code = "ITM-1", name = "First item" })),
        })));
        first.Id().ShouldBeGreaterThan(0);

        // The ID is taken.
        await RefusedCreateAsync(world, Body(world, ("lines", new object[] { Line("A", 1, ("newItem", new { code = "itm-1", name = "Another" })) })), HttpStatusCode.BadRequest, "rfq.new_item_code_taken");

        // The customer's number is another item's: the message says which, so the line can name it instead.
        var taken = await RefusedCreateAsync(
            world,
            Body(world, ("lines", new object[] { Line("A", 1, ("customerMaterialNumber", " 777 "), ("newItem", new { code = "ITM-2", name = "Second item" })) })),
            HttpStatusCode.BadRequest,
            "rfq.customer_number_taken");
        taken.GetProperty("detail").GetString()!.ShouldContain("ITM-1");

        // Two lines ask for the same item ID, or for items with one number.
        await RefusedCreateAsync(
            world,
            Body(world, ("lines", new object[] { Line("A", 1, ("newItem", new { code = "ITM-3", name = "Third" })), Line("B", 1, ("newItem", new { code = "itm-3", name = "Third again" })) })),
            HttpStatusCode.BadRequest,
            "rfq.new_item_repeated");
        await RefusedCreateAsync(
            world,
            Body(world, ("lines", new object[]
            {
                Line("A", 1, ("customerMaterialNumber", "900"), ("newItem", new { code = "ITM-4", name = "Fourth" })),
                Line("B", 1, ("customerMaterialNumber", "900"), ("newItem", new { code = "ITM-5", name = "Fifth" })),
            })),
            HttpStatusCode.BadRequest,
            "rfq.customer_number_repeated");

        // A line that names an item and asks for a new one is not a line.
        var item = await CreateAsync(world, Items, new { code = "ITM-6", name = "Sixth" });
        var both = await RefusedCreateAsync(
            world,
            Body(world, ("lines", new object[] { Line("A", 1, ("itemId", item.Id()), ("newItem", new { code = "ITM-7", name = "Seventh" })) })),
            HttpStatusCode.BadRequest,
            null!);
        both.FieldsOf().ShouldContain(field => field.StartsWith("lines[0]", StringComparison.OrdinalIgnoreCase));

        // None of the refused requests made an item.
        var names = (await ReadAsync(world, Items)).GetProperty("items").EnumerateArray().Select(row => row.Text("code")).Order().ToList();
        names.ShouldBe(["ITM-1", "ITM-6"]);
    }

    [Fact]
    public async Task Lines_that_ask_for_new_items_without_an_ID_are_given_the_next_IDs_the_companys_items_follow_one_after_another()
    {
        var world = await SetUpAsync();
        await CreateAsync(world, Items, new { code = "ITM-00007", name = "Existing" });

        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[]
        {
            Line("Valve", 1, ("newItem", new { name = "Valve" })),
            Line("Gasket", 2, ("newItem", new { code = "OTHER-1", name = "Gasket" })),
            Line("Pump", 1, ("newItem", new { name = "Pump" })),
        })));

        Rows(rfq, "lines").Select(line => line.Text("itemCode")).ShouldBe(["ITM-00008", "OTHER-1", "ITM-00009"]);

        // The next RFQ carries on from them; and a company with no pattern yet starts at one.
        var again = await CreateRfqAsync(world, Body(world, ("lines", new object[] { Line("Bolt", 1, ("newItem", new { name = "Bolt" })) })));
        Rows(again, "lines").Single().Text("itemCode").ShouldBe("ITM-00010");

        var fresh = await SetUpAsync();
        var first = await CreateRfqAsync(fresh, Body(fresh, ("lines", new object[] { Line("Valve", 1, ("newItem", new { name = "Valve" })), Line("Pump", 1, ("newItem", new { name = "Pump" })) })));
        Rows(first, "lines").Select(line => line.Text("itemCode")).ShouldBe(["ITM-00001", "ITM-00002"]);
    }

    [Fact]
    public async Task Only_somebody_who_may_make_items_can_ask_for_a_new_one()
    {
        var world = await SetUpAsync();
        var clerk = await PersonAsync(world, RfqRights());

        using var refused = await clerk.PostAsync(Rfqs, Body(world, ("lines", new object[] { Line("A", 1, ("newItem", new { code = "ITM-1", name = "Item" })) })), world.Company, world.First);
        await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");

        // The same person can make the RFQ without asking for an item.
        using var made = await clerk.PostAsync(Rfqs, Body(world, ("lines", new object[] { Line("A") })), world.Company, world.First);
        made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task The_customers_number_on_a_line_is_remembered_on_the_item_it_names_only_by_somebody_who_may_change_items_and_never_taken_from_another_item()
    {
        var world = await SetUpAsync();
        var first = await CreateAsync(world, Items, new { code = "ITM-1", name = "First" });
        var second = await CreateAsync(world, Items, new { code = "ITM-2", name = "Second" });
        var third = await CreateAsync(world, Items, new { code = "ITM-3", name = "Third" });

        // Somebody who may change items: the item learns the number, and the log of the item says where it came from.
        JsonElement rfq = default;
        var seen = await ActivityWatch.DuringAsync(platform, async () =>
            rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[] { Line("A", 1, ("itemId", first.Id()), ("customerMaterialNumber", "777")) }))));
        Rows(await ReadAsync(world, At(Items, first.Id())), "customerCodes").Select(code => code.Text("materialNumber")).ShouldBe(["777"]);
        seen.ShouldContain(entry => entry.Entity == "Item" && entry.Description.StartsWith("Remembered the customer part number", StringComparison.Ordinal) && entry.Description.Contains(rfq.Text("number")!, StringComparison.Ordinal));

        // Another item cannot take it away, and the RFQ is saved all the same.
        var another = await CreateRfqAsync(world, Body(world, ("lines", new object[] { Line("B", 1, ("itemId", second.Id()), ("customerMaterialNumber", "777")) })));
        another.Id().ShouldBeGreaterThan(0);
        Rows(await ReadAsync(world, At(Items, second.Id())), "customerCodes").ShouldBeEmpty();

        // Somebody who may not change items saves the RFQ, and the item learns nothing.
        var clerk = await PersonAsync(world, RfqRights());
        using var made = await clerk.PostAsync(Rfqs, Body(world, ("lines", new object[] { Line("C", 1, ("itemId", third.Id()), ("customerMaterialNumber", "888")) })), world.Company, world.First);
        made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync(Ct));
        Rows(await ReadAsync(world, At(Items, third.Id())), "customerCodes").ShouldBeEmpty();
    }

    // ---- the suppliers of a line, by ID and name -------------------------------------------------------------------------------

    [Fact]
    public async Task A_line_shows_the_suppliers_of_its_item_by_their_IDs_and_names_and_never_by_an_address()
    {
        var world = await SetUpAsync();
        var manufacturer = await MakerAsync(world, "COMEM");
        var dealer = await CreateAsync(world, Suppliers, new Dictionary<string, object?>
        {
            ["code"] = "SED-S001",
            ["name"] = "Secret Trading LLC",
            ["activeFrom"] = Since,
            ["email"] = "sales@secret-trading.example",
            ["manufacturerIds"] = new[] { manufacturer.Id() },
        });
        var named = await CreateAsync(world, Suppliers, new Dictionary<string, object?> { ["code"] = "SED-S002", ["name"] = "Hidden Supplies FZE", ["activeFrom"] = Since, ["phone"] = "04 555 0100" });
        var byManufacturer = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather", manufacturers = new[] { new { manufacturerId = manufacturer.Id() } } });
        var byItself = await CreateAsync(world, Items, new { code = "ITM-2", name = "Gasket", manufacturers = new[] { new { manufacturerId = manufacturer.Id() } }, supplierIds = new[] { named.Id() } });
        var nobody = await CreateAsync(world, Items, new { code = "ITM-3", name = "Bolt" });

        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[]
        {
            Line("A", 1, ("itemId", byManufacturer.Id())),
            Line("B", 1, ("itemId", byItself.Id())),
            Line("C", 1, ("itemId", nobody.Id())),
            Line("D"),
        })));

        var lines = Rows(rfq, "lines");
        lines[0].GetProperty("suppliers").Text("basis").ShouldBe("manufacturer");
        Rows(lines[0].GetProperty("suppliers"), "suppliers").Select(supplier => supplier.Text("code")).ShouldBe(["SED-S001"]);
        // The one the item names and the one that deals in its manufacturer are asked together.
        lines[1].GetProperty("suppliers").Text("basis").ShouldBe("several");
        Rows(lines[1].GetProperty("suppliers"), "suppliers").Select(supplier => supplier.Text("code")).ShouldBe(["SED-S001", "SED-S002"]);
        Nothing(lines[2].GetProperty("suppliers"), "basis").ShouldBeTrue();
        Rows(lines[2].GetProperty("suppliers"), "suppliers").ShouldBeEmpty();
        Nothing(lines[3], "suppliers").ShouldBeTrue();

        // Each supplier is its ID and its name and nothing else, in the RFQ and in the list.
        Rows(lines[0].GetProperty("suppliers"), "suppliers").Single().PropertyNames().ShouldBe(["id", "code", "name"], ignoreOrder: true);
        Rows(lines[0].GetProperty("suppliers"), "suppliers").Single().Text("name").ShouldBe("Secret Trading LLC");
        Rows(lines[1].GetProperty("suppliers"), "suppliers")[1].Text("name").ShouldBe("Hidden Supplies FZE");
        var everything = rfq.GetRawText() + (await ReadAsync(world, Rfqs)).GetRawText() + (await GetRfqAsync(world, rfq.Id())).GetRawText();
        foreach (var secret in new[] { "secret-trading", "555 0100" })
        {
            everything.ShouldNotContain(secret, Case.Insensitive);
        }

        // A line whose item has only just been chosen is told the same, before the RFQ is saved; so is the item's own window.
        var chosen = await ReadAsync(world, At($"{Rfqs}/item-suppliers", byManufacturer.Id()));
        chosen.Text("basis").ShouldBe("manufacturer");
        Rows(chosen, "suppliers").Select(supplier => (supplier.Text("code"), supplier.Text("name"))).ShouldBe([("SED-S001", "Secret Trading LLC")]);
        chosen.GetRawText().ShouldNotContain("secret-trading", Case.Insensitive);
        Nothing(await ReadAsync(world, At($"{Rfqs}/item-suppliers", nobody.Id())), "basis").ShouldBeTrue();
        (await ReadAsync(world, $"{At(Items, byManufacturer.Id())}/suppliers")).GetRawText().ShouldNotContain("secret-trading", Case.Insensitive);
        using (var missing = await world.Person.GetAsync(At($"{Rfqs}/item-suppliers", 1), world.Company, world.First))
        {
            await missing.ProblemAsync(HttpStatusCode.NotFound, "item.not_found");
        }

        // A supplier that is switched off is not one an enquiry would go to.
        await PostAsync(world, $"{At(Suppliers, dealer.Id())}/deactivate", new { reason = "Closed" });
        Rows((await GetRfqAsync(world, rfq.Id())).GetProperty("lines")[0].GetProperty("suppliers"), "suppliers").ShouldBeEmpty();
    }

    // ---- the lists of an RFQ ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_lines_are_the_whole_list_so_a_form_that_leaves_them_out_keeps_them_and_one_that_sends_fewer_removes_the_rest()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[] { Line("A", 1), Line("B", 2), Line("C", 3) })));
        var ids = Rows(rfq, "lines").Select(line => line.Id()).ToList();

        // No list at all: nothing is touched.
        var untouched = await SaveAsync(world, rfq.Id(), Body(world, ("title", "Renamed"), ("version", rfq.Version())));
        Rows(untouched, "lines").Select(line => line.Text("description")).ShouldBe(["A", "B", "C"]);

        // Fewer and in another order: the rows that are named keep their ids, the rest are gone, the numbers follow the order.
        var reordered = await SaveAsync(world, rfq.Id(), Body(world, ("version", untouched.Version()), ("lines", new object[] { Line("C", 3, ("id", ids[2])), Line("A", 1, ("id", ids[0])) })));
        Rows(reordered, "lines").Select(line => (line.GetProperty("lineNumber").GetInt32(), line.Text("description"), line.Id())).ShouldBe([(1, "C", ids[2]), (2, "A", ids[0])]);

        // A new row has an id of its own; an empty list takes everything away.
        var added = await SaveAsync(world, rfq.Id(), Body(world, ("version", reordered.Version()), ("lines", new object[] { Line("C", 3, ("id", ids[2])), Line("D", 4) })));
        Rows(added, "lines").Select(line => line.Text("description")).ShouldBe(["C", "D"]);
        Rows(added, "lines")[1].Id().ShouldNotBe(ids[1]);
        var cleared = await SaveAsync(world, rfq.Id(), Body(world, ("version", added.Version()), ("lines", Array.Empty<object>())));
        Rows(cleared, "lines").ShouldBeEmpty();
    }

    [Fact]
    public async Task What_a_line_must_say_is_judged_before_anything_is_saved()
    {
        var world = await SetUpAsync();

        (await RefusedCreateAsync(world, Body(world, ("lines", new object[] { Line("", 1) })), HttpStatusCode.BadRequest, null!)).FieldsOf().ShouldContain("lines[0].description");
        (await RefusedCreateAsync(world, Body(world, ("lines", new object[] { Line("A", 0) })), HttpStatusCode.BadRequest, null!)).FieldsOf().ShouldContain("lines[0].quantity");
        (await RefusedCreateAsync(world, Body(world, ("lines", new object[] { Line("A", 1.0001m) })), HttpStatusCode.BadRequest, null!)).FieldsOf().ShouldContain("lines[0].quantity");
        (await RefusedCreateAsync(world, Body(world, ("lines", new object[] { Line("A", 1, ("details", new[] { new { label = "", value = "T-101" } })) })), HttpStatusCode.BadRequest, null!))
            .FieldsOf().ShouldContain(field => field.StartsWith("lines[0].details", StringComparison.OrdinalIgnoreCase));
        (await RefusedCreateAsync(world, Body(world, ("currency", "US")), HttpStatusCode.BadRequest, null!)).FieldsOf().ShouldContain("currency");
        (await RefusedCreateAsync(world, Body(world, ("buyerEmail", "not an address")), HttpStatusCode.BadRequest, null!)).FieldsOf().ShouldContain("buyerEmail");
        (await RefusedCreateAsync(world, Body(world, ("title", new string('x', 201))), HttpStatusCode.BadRequest, null!)).FieldsOf().ShouldContain("title");

        // No RFQ was made by any of them: the first one the company makes is number one.
        Sequence(await CreateRfqAsync(world)).ShouldBe(1);
    }

    [Fact]
    public async Task An_update_needs_the_version_and_somebody_elses_change_in_between_is_not_overwritten()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        await RefusedSaveAsync(world, rfq.Id(), Body(world, ("title", "No version")), HttpStatusCode.BadRequest, null!);
        var first = await SaveAsync(world, rfq.Id(), Body(world, ("title", "First"), ("version", rfq.Version())));
        await RefusedSaveAsync(world, rfq.Id(), Body(world, ("title", "Second"), ("version", rfq.Version())), HttpStatusCode.Conflict, "conflict.stale_record");
        (await SaveAsync(world, rfq.Id(), Body(world, ("title", "Second"), ("version", first.Version())))).Text("title").ShouldBe("Second");
    }

    // ---- who may change it, and when -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Submitted", "submitted", false)]
    [InlineData("Approved", "approved", false)]
    [InlineData("Sent", "sent", false)]
    [InlineData("Returned", "returned", true)]
    public async Task An_RFQ_can_be_changed_and_deleted_only_while_it_is_a_draft_or_has_been_returned(string stored, string shown, bool changeable)
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[] { Line("A") })));
        await SetStatusAsync(rfq.Id(), stored);

        var read = await GetRfqAsync(world, rfq.Id());
        read.Text("status").ShouldBe(shown);
        read.Flag("isChangeable").ShouldBe(changeable);

        if (changeable)
        {
            (await SaveAsync(world, rfq.Id(), Body(world, ("title", "Changed"), ("version", read.Version())))).Text("title").ShouldBe("Changed");
            await DeleteAsync(world, At(Rfqs, rfq.Id()));
            return;
        }

        await RefusedSaveAsync(world, rfq.Id(), Body(world, ("title", "Changed"), ("version", read.Version())), HttpStatusCode.Conflict, "rfq.not_changeable");
        using var refused = await world.Person.DeleteAsync(At(Rfqs, rfq.Id()), world.Company, world.First);
        await refused.ProblemAsync(HttpStatusCode.Conflict, "rfq.not_changeable");
        (await GetRfqAsync(world, rfq.Id())).Text("title").ShouldBeNull("nothing was changed");
        Rows(await GetRfqAsync(world, rfq.Id()), "lines").Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_RFQ_is_deleted_and_brought_back_and_a_deleted_one_is_still_looked_at_from_the_list_of_deleted_ones()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world, Body(world, ("title", "Deleted one")));

        await DeleteAsync(world, At(Rfqs, rfq.Id()));
        await DeleteAsync(world, At(Rfqs, rfq.Id()));
        using (var gone = await world.Person.GetAsync(At(Rfqs, rfq.Id()), world.Company, world.First))
        {
            await gone.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");
        }

        (await ListAsync(world)).ShouldNotContain(rfq.Id());
        (await ListAsync(world, "?status=deleted")).ShouldContain(rfq.Id());
        var looked = await GetRfqAsync(world, rfq.Id(), includeDeleted: true);
        looked.Flag("isDeleted").ShouldBeTrue();
        looked.Text("title").ShouldBe("Deleted one");

        (await PostAsync(world, $"{At(Rfqs, rfq.Id())}/restore")).Flag("isDeleted").ShouldBeFalse();
        (await ListAsync(world)).ShouldContain(rfq.Id());
        (await ListAsync(world, "?status=deleted")).ShouldNotContain(rfq.Id());

        using var unknown = await world.Person.DeleteAsync(At(Rfqs, 999_999_999_999), world.Company, world.First);
        await unknown.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");
    }

    [Fact]
    public async Task An_item_or_a_unit_that_a_line_uses_cannot_be_deleted_until_the_RFQ_is()
    {
        var world = await SetUpAsync();
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather" });
        var rfq = await CreateRfqAsync(world, Body(world, ("lines", new object[] { Line("A", 1, ("itemId", item.Id()), ("unitId", world.Unit)) })));

        using (var unit = await world.Person.DeleteAsync(At(Units, world.Unit), world.Company, world.First))
        {
            await unit.ProblemAsync(HttpStatusCode.Conflict, "unit_of_measure.in_use");
        }

        using (var used = await world.Person.DeleteAsync(At(Items, item.Id()), world.Company, world.First))
        {
            await used.ProblemAsync(HttpStatusCode.Conflict, "item.in_use");
        }

        await DeleteAsync(world, At(Rfqs, rfq.Id()));
        await DeleteAsync(world, At(Items, item.Id()));
        await DeleteAsync(world, At(Units, world.Unit));
    }

    // ---- the files of an RFQ ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_RFQ_keeps_the_customers_PDF_and_Excel_sheets_and_gives_them_back_only_as_downloads_to_somebody_who_may_see_the_RFQ()
    {
        var world = await SetUpAsync();
        var pdf = await UploadAsync(world, "RFQ 6000158172.pdf", Pdf);
        var xlsx = await UploadAsync(world, "RFQ 6000158172 - TRANSFORMERS.xlsx", Xlsx());
        var xls = await UploadAsync(world, "RFQ 6000158172-TRANSFORMERS - RFQ.xls", Xls(), purpose: "document");

        var rfq = await CreateRfqAsync(world, Body(world, ("fileIds", new[] { pdf, xlsx, xls })));

        var files = Rows(rfq, "files");
        files.Select(file => file.Text("fileName")).ShouldBe(["RFQ 6000158172.pdf", "RFQ 6000158172 - TRANSFORMERS.xlsx", "RFQ 6000158172-TRANSFORMERS - RFQ.xls"]);
        files.Select(file => file.Text("contentType")).ShouldBe(["application/pdf", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/vnd.ms-excel"]);
        files[0].GetProperty("size").GetInt64().ShouldBe(Pdf.Length);

        using var downloaded = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/files/{pdf}", world.Company, world.First);
        downloaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await downloaded.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Pdf);
        downloaded.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        downloaded.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        downloaded.Content.Headers.ContentDisposition.ToString().ShouldContain("6000158172.pdf");
        downloaded.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        downloaded.Headers.CacheControl!.NoStore.ShouldBeTrue();

        // A file is read through its own RFQ only.
        var other = await CreateRfqAsync(world);
        using var elsewhere = await world.Person.GetAsync($"{At(Rfqs, other.Id())}/files/{pdf}", world.Company, world.First);
        await elsewhere.ProblemAsync(HttpStatusCode.NotFound, "rfq_file.not_found");

        // Somebody who may not see RFQs may not read its files, and one who sees them in another branch does not find it.
        var stranger = await PersonAsync(world);
        using var refused = await stranger.GetAsync($"{At(Rfqs, rfq.Id())}/files/{pdf}", world.Company, world.First);
        await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        using var otherBranch = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/files/{pdf}", world.Company, world.Second);
        await otherBranch.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");

        // The files are a whole list too: one that is left out is taken away, and no list leaves them as they are.
        var fewer = await SaveAsync(world, rfq.Id(), Body(world, ("version", rfq.Version()), ("fileIds", new[] { xlsx })));
        Rows(fewer, "files").Select(file => file.Id()).ShouldBe([xlsx]);
        using var removed = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/files/{pdf}", world.Company, world.First);
        await removed.ProblemAsync(HttpStatusCode.NotFound, "rfq_file.not_found");
        var untouched = await SaveAsync(world, rfq.Id(), Body(world, ("title", "Still has it"), ("version", fewer.Version())));
        Rows(untouched, "files").Select(file => file.Id()).ShouldBe([xlsx]);
    }

    [Fact]
    public async Task Only_a_PDF_or_an_Excel_sheet_is_kept_judged_by_its_bytes_and_a_file_nobody_may_use_is_refused()
    {
        var world = await SetUpAsync();

        foreach (var (name, content) in new[] { ("picture.png", Png), ("letter.docx", Docx()), ("renamed.pdf", "just text"u8.ToArray()), ("macro.xlsx", Zip("[Content_Types].xml", "xl/workbook.xml", "xl/vbaProject.bin")) })
        {
            using var response = await UploadRawAsync(world.Person, world, name, content);
            await response.ProblemAsync(HttpStatusCode.BadRequest, "rfq_file.unsupported_type");
        }

        using (var empty = await UploadRawAsync(world.Person, world, "empty.pdf", []))
        {
            await empty.ProblemAsync(HttpStatusCode.BadRequest, "rfq_file.empty");
        }

        using (var picture = await UploadRawAsync(world.Person, world, "rfq.pdf", Pdf, purpose: "picture"))
        {
            await picture.ProblemAsync(HttpStatusCode.BadRequest, "rfq_file.unknown_purpose");
        }

        using (var huge = await UploadRawAsync(world.Person, world, "big.pdf", [.. Pdf, .. new byte[10 * 1024 * 1024]]))
        {
            await huge.ProblemAsync(HttpStatusCode.BadRequest, "rfq_file.too_large");
        }

        // Somebody who may only look at RFQs cannot give one a file.
        var reader = await PersonAsync(world, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        using (var refused = await UploadRawAsync(reader, world, "rfq.pdf", Pdf))
        {
            await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        // A file belongs to whoever uploaded it until an RFQ takes it: nobody else may name it, and one that was never uploaded is not there.
        var mine = await UploadAsync(world, "rfq.pdf", Pdf);
        var colleague = await PersonAsync(world, RfqRights());
        using (var stolen = await colleague.PostAsync(Rfqs, Body(world, ("fileIds", new[] { mine })), world.Company, world.First))
        {
            await stolen.ProblemAsync(HttpStatusCode.BadRequest, "rfq.file_unavailable");
        }

        await RefusedCreateAsync(world, Body(world, ("fileIds", new long[] { 999_999_999_999 })), HttpStatusCode.BadRequest, "rfq.file_unavailable");
        var rfq = await CreateRfqAsync(world, Body(world, ("fileIds", new[] { mine })));
        Rows(rfq, "files").Count.ShouldBe(1);

        // Once an RFQ has it, another RFQ cannot take it.
        await RefusedCreateAsync(world, Body(world, ("fileIds", new[] { mine })), HttpStatusCode.BadRequest, "rfq.file_unavailable");
    }

    // ---- branches, permissions, and the list -----------------------------------------------------------------------------------

    [Fact]
    public async Task An_RFQ_is_the_branchs_that_made_it_and_is_made_with_a_branch_selected()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world, Body(world, ("title", "First branch's")));

        // Seen in its own branch; not in another; and with no branch selected, by somebody who may use both.
        (await ListAsync(world)).ShouldContain(rfq.Id());
        (await ListAsync(world, branch: world.Second)).ShouldNotContain(rfq.Id());
        (await ListAsync(world, withBranch: false)).ShouldContain(rfq.Id());
        using (var elsewhere = await world.Person.GetAsync(At(Rfqs, rfq.Id()), world.Company, world.Second))
        {
            await elsewhere.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");
        }

        using (var changed = await world.Person.PutAsync(At(Rfqs, rfq.Id()), Body(world, ("title", "Changed"), ("version", rfq.Version())), world.Company, world.Second))
        {
            await changed.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");
        }

        using (var deleted = await world.Person.DeleteAsync(At(Rfqs, rfq.Id()), world.Company, world.Second))
        {
            await deleted.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");
        }

        // One may be changed with no branch selected, as far as the person's branches go.
        using (var unselected = await world.Person.PutAsync(At(Rfqs, rfq.Id()), Body(world, ("title", "From the list"), ("version", rfq.Version())), world.Company))
        {
            unselected.StatusCode.ShouldBe(HttpStatusCode.OK, await unselected.Content.ReadAsStringAsync(Ct));
        }

        // Making one needs a branch, which the RFQ then belongs to.
        using var noBranch = await world.Person.PostAsync(Rfqs, Body(world), world.Company);
        await noBranch.ProblemAsync(HttpStatusCode.BadRequest, "context.branch_required");
        var second = await CreateRfqAsync(world, Body(world, ("title", "Second branch's")), world.Second);
        second.GetProperty("branchId").GetInt64().ShouldBe(world.Second);
        (await ListAsync(world, branch: world.Second)).ShouldBe([second.Id()]);

        // A person limited to the second branch never sees the first one's, whatever they select.
        var limited = await AdminPerson.CreateAsync(platform, RfqRights());
        limited.UseCompany(world.Company, allBranches: false, world.Second);
        using var theirs = await limited.GetAsync(Rfqs, world.Company);
        (await theirs.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(row => row.Id()).ShouldBe([second.Id()]);
        using var hidden = await limited.GetAsync(At(Rfqs, rfq.Id()), world.Company);
        await hidden.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");
    }

    [Fact]
    public async Task Another_company_never_sees_an_RFQ_nor_its_files()
    {
        var world = await SetUpAsync();
        var file = await UploadAsync(world, "rfq.pdf", Pdf);
        var rfq = await CreateRfqAsync(world, Body(world, ("fileIds", new[] { file })));

        var other = (await world.Person.MakeCompanyAsync()).Id();
        world.Person.UseCompany(other);
        var otherBranch = (await world.Person.MakeBranchAsync(other)).Id();

        using var read = await world.Person.GetAsync(At(Rfqs, rfq.Id()), other, otherBranch);
        await read.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");
        using var download = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/files/{file}", other, otherBranch);
        await download.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");
        using var list = await world.Person.GetAsync(Rfqs, other, otherBranch);
        (await list.ReadJsonAsync()).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task What_a_person_may_do_with_RFQs_is_what_they_were_given()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        var nobody = await PersonAsync(world);
        foreach (var path in new[] { Rfqs, At(Rfqs, rfq.Id()) })
        {
            using var read = await nobody.GetAsync(path, world.Company, world.First);
            await read.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        var reader = await PersonAsync(world, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        using (var read = await reader.GetAsync(Rfqs, world.Company, world.First))
        {
            read.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using (var made = await reader.PostAsync(Rfqs, Body(world), world.Company, world.First))
        {
            await made.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using (var changed = await reader.PutAsync(At(Rfqs, rfq.Id()), Body(world, ("version", rfq.Version())), world.Company, world.First))
        {
            await changed.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using (var deleted = await reader.DeleteAsync(At(Rfqs, rfq.Id()), world.Company, world.First))
        {
            await deleted.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        await DeleteAsync(world, At(Rfqs, rfq.Id()));
        using var restored = await reader.PostAsync($"{At(Rfqs, rfq.Id())}/restore", null, world.Company, world.First);
        await restored.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");

        // The item dropdown, like the other lists to choose from, is open to anybody signed in.
        using var options = await nobody.GetAsync($"{Items}/options", world.Company, world.First);
        options.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_list_is_found_filtered_sorted_and_paged_and_shows_the_customer_and_how_many_lines_there_are()
    {
        var world = await SetUpAsync();
        var oil = await CreateAsync(world, Customers, new { code = "OIL-1", name = "Desert Oil" });
        var a = await CreateRfqAsync(world, Body(world, ("title", "Transformers"), ("customerRfqNumber", "6000158172"), ("buyerName", "Elena Marsh"), ("lines", new object[] { Line("A"), Line("B") })));
        var b = await CreateRfqAsync(world, new Dictionary<string, object?> { ["customerId"] = oil.Id(), ["title"] = "Valves" });
        var c = await CreateRfqAsync(world, Body(world, ("title", "Switchgear")));
        await SetStatusAsync(c.Id(), "Approved");

        // Each row says what it is.
        var customerCode = (await ReadAsync(world, At(Customers, world.Customer))).Text("code");
        var row = (await ReadAsync(world, Rfqs)).GetProperty("items").EnumerateArray().Single(candidate => candidate.Id() == a.Id());
        (row.Text("number"), row.Text("status"), row.Text("customerName"), row.Text("customerCode"), row.GetProperty("lineCount").GetInt32())
            .ShouldBe((a.Text("number"), "draft", "Gulf Gas", customerCode, 2));
        row.Text("createdByName").ShouldBe($"Test {world.Person.Username}");
        row.Text("customerRfqNumber").ShouldBe("6000158172");

        // Found by the number, the title, the customer's number, the buyer, the customer's ID or its name.
        (await ListAsync(world, $"?search={a.Text("number")}")).ShouldBe([a.Id()]);
        (await ListAsync(world, "?search=valves")).ShouldBe([b.Id()]);
        (await ListAsync(world, "?search=6000158")).ShouldBe([a.Id()]);
        (await ListAsync(world, "?search=marsh")).ShouldBe([a.Id()]);
        (await ListAsync(world, "?search=oil-1")).ShouldBe([b.Id()]);
        (await ListAsync(world, "?search=desert")).ShouldBe([b.Id()]);
        (await ListAsync(world, "?search=nothing-like-it")).ShouldBeEmpty();

        // Filtered by where it stands, or by customer.
        (await ListAsync(world, "?status=draft")).Order().ShouldBe(new[] { a.Id(), b.Id() }.Order());
        (await ListAsync(world, "?status=approved")).ShouldBe([c.Id()]);
        (await ListAsync(world, "?status=sent")).ShouldBeEmpty();
        (await ListAsync(world, $"?customerId={oil.Id()}")).ShouldBe([b.Id()]);
        using (var unknown = await world.Person.GetAsync($"{Rfqs}?status=nonsense", world.Company, world.First))
        {
            await unknown.ProblemAsync(HttpStatusCode.BadRequest);
        }

        // In the order of the numbers, the newest first when asked, and a page at a time.
        (await ListAsync(world)).ShouldBe([a.Id(), b.Id(), c.Id()]);
        (await ListAsync(world, "?sortDirection=desc")).ShouldBe([c.Id(), b.Id(), a.Id()]);
        (await ListAsync(world, "?sortBy=title")).ShouldBe([c.Id(), a.Id(), b.Id()]);
        (await ListAsync(world, "?sortBy=status")).First().ShouldBe(c.Id());
        (await ListAsync(world, "?pageSize=2&page=2")).ShouldBe([c.Id()]);
        (await ReadAsync(world, "/api/v1/operations/rfqs?pageSize=2")).GetProperty("totalCount").GetInt64().ShouldBe(3);
    }

    // ---- the activity log ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_changes_an_RFQ_is_in_the_activity_log_under_operations_activity()
    {
        var world = await SetUpAsync();

        JsonElement rfq = default;
        var made = await ActivityWatch.DuringAsync(platform, async () => rfq = await CreateRfqAsync(world, Body(world, ("title", "Logged"), ("lines", new object[] { Line("A") }))));
        made.Select(seen => seen.Type).ShouldBe(["Create", "Update"], ignoreOrder: true);
        foreach (var seen in made)
        {
            (seen.Module, seen.Section, seen.Entity, seen.RecordId).ShouldBe(("Operations", "Activity", "Rfq", ActivityWatch.Id(rfq.Id())));
            seen.CompanyId.ShouldBe(world.Company);
            seen.BranchId.ShouldBe(world.First);
            seen.Label("record").ShouldBe(rfq.Text("number"));
        }

        made.Single(seen => seen.Type == "Update").Description.ShouldBe($"Added the lines of RFQ '{rfq.Text("number")}'");

        var changed = await ActivityWatch.DuringAsync(platform, async () =>
            await SaveAsync(world, rfq.Id(), Body(world, ("title", "Logged again"), ("version", rfq.Version()), ("lines", new object[] { Line("B") }))));
        changed.Select(seen => seen.Description).ShouldContain($"Updated the lines of RFQ '{rfq.Text("number")}'");

        var deleted = (await ActivityWatch.DuringAsync(platform, async () => await DeleteAsync(world, At(Rfqs, rfq.Id())))).ShouldHaveSingleItem();
        (deleted.Type, deleted.Module, deleted.Section, deleted.Entity).ShouldBe(("Delete", "Operations", "Activity", "Rfq"));
    }
}
