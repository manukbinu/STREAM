using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Product certificates (<c>/api/v1/procurement/product-certificates</c>, docs/adr/0065) through real HTTP on the real database: the list and its record, which certificates a product is offered, what an RFQ
/// line asks for, and what may not be done to a certificate or a group that is in use.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ProductCertificatesTests(PlatformFixture platform)
{
    private const string Certificates = "/api/v1/procurement/product-certificates";
    private const string Groups = "/api/v1/procurement/product-groups";
    private const string Items = "/api/v1/procurement/items";
    private const string Rfqs = "/api/v1/operations/rfqs";
    private const string Customers = "/api/v1/operations/customers";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Page),
        .. Records(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page),
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page),
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
    ];

    private sealed record World(AdminPerson Person, long Company, long Branch);

    /// <summary>Two main groups, each with a sub group, one item under each of them (and one under the first main group itself, and one under none), and a customer.</summary>
    private sealed record Catalogue(long Transformers, long Breathers, long Valves, long Relief, long BreatherItem, long TransformerItem, long ReliefItem, long LooseItem, long Customer);

    private async Task<World> SetUpAsync(string[]? permissions = null)
    {
        var person = await AdminPerson.ManagerAsync(platform, permissions ?? Keeper());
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

    private static async Task<JsonElement> RefusedAsync(World world, string url, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.Branch);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> RefusedSaveAsync(World world, string url, long id, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PutAsync(At(url, id), body, world.Company, world.Branch);
        return await response.ProblemAsync(status, code);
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

    private static async Task<List<string>> CodesAsync(World world, string url) =>
        [.. (await ReadAsync(world, url)).EnumerateArray().Select(option => option.Text("code")!)];

    private static List<string> Numbers(JsonElement record, string groups) =>
        [.. record.GetProperty(groups).EnumerateArray().Select(group => group.Text("number")!)];

    private static Task<JsonElement> CertificateAsync(World world, string code, string name, long[]? mains = null, long[]? subs = null, string? description = null, string? remarks = null) =>
        CreateAsync(world, Certificates, new { code, name, description, remarks, mainGroupIds = mains, subGroupIds = subs });

    private static async Task<Catalogue> CatalogueAsync(World world)
    {
        var transformers = (await CreateAsync(world, Groups, new { level = "main", number = "12", description = "Transformers" })).Id();
        var breathers = (await CreateAsync(world, Groups, new { level = "sub", number = "1220", description = "Breathers", parentId = transformers })).Id();
        var valves = (await CreateAsync(world, Groups, new { level = "main", number = "30", description = "Valves" })).Id();
        var relief = (await CreateAsync(world, Groups, new { level = "sub", number = "3010", description = "Relief valves", parentId = valves })).Id();
        var breatherItem = (await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Breather", productGroupId = breathers })).Id();
        var transformerItem = (await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Transformer", productGroupId = transformers })).Id();
        var reliefItem = (await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Relief valve", productGroupId = relief })).Id();
        var looseItem = (await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Loose part" })).Id();
        var customer = (await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas Operations" })).Id();
        return new Catalogue(transformers, breathers, valves, relief, breatherItem, transformerItem, reliefItem, looseItem, customer);
    }

    // ---- the list and the record ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_certificate_is_made_with_its_main_groups_and_sub_groups_changed_and_switched_off_and_every_change_is_logged()
    {
        var world = await SetUpAsync();
        var catalogue = await CatalogueAsync(world);

        JsonElement made = default;
        var creation = await ActivityWatch.DuringAsync(platform, async () => made = await CertificateAsync(
            world, "CE", "CE marking", [catalogue.Transformers], [catalogue.Relief], "Conforms to the European directives.", "Ask for the declaration of conformity."));

        made.Text("code").ShouldBe("CE");
        made.Text("description").ShouldBe("Conforms to the European directives.");
        made.Text("remarks").ShouldBe("Ask for the declaration of conformity.");
        made.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        Numbers(made, "mainGroups").ShouldBe(["12"]);
        Numbers(made, "subGroups").ShouldBe(["3010"]);
        creation.ShouldContain(entry => entry.Type == "Create" && entry.Description == "Created ProductCertificate 'CE marking'");
        creation.ShouldContain(entry => entry.Description == "Added the groups of Product certificate 'CE marking'");

        // Leaving a list of groups out keeps it, an empty one takes them away, and the change is logged by the numbers.
        JsonElement saved = default;
        var changes = await ActivityWatch.DuringAsync(platform, async () => saved = await SaveAsync(
            world, Certificates, made.Id(), new { code = "CE", name = "CE marking", subGroupIds = Array.Empty<long>(), isActive = true, version = made.Version() }));
        Numbers(saved, "mainGroups").ShouldBe(["12"]);
        Numbers(saved, "subGroups").ShouldBeEmpty();
        saved.Text("description").ShouldBeNull("what a form leaves out of a text is cleared, as it is for every list");
        changes.ShouldContain(entry => entry.Description == "Updated the groups of Product certificate 'CE marking'");
        saved.Version().ShouldNotBe(made.Version());

        // A second look, and the list, say the same.
        Numbers(await ReadAsync(world, At(Certificates, made.Id())), "mainGroups").ShouldBe(["12"]);
        var row = (await ReadAsync(world, $"{Certificates}?search=ce+mark")).GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        row.Id().ShouldBe(made.Id());

        using (var off = await world.Person.PostAsync($"{At(Certificates, made.Id())}/deactivate", null, world.Company, world.Branch))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await ReadAsync(world, $"{Certificates}?status=inactive")).GetProperty("items").EnumerateArray().ShouldContain(entry => entry.Id() == made.Id());
        (await CodesAsync(world, $"{Certificates}/options")).ShouldNotContain("CE", "a certificate that is switched off is offered to nobody");

        await DeleteAsync(world, Certificates, made.Id());
        (await ReadAsync(world, $"{Certificates}?status=deleted")).GetProperty("items").EnumerateArray().ShouldContain(entry => entry.Id() == made.Id());
        using var restored = await world.Person.PostAsync($"{At(Certificates, made.Id())}/restore", null, world.Company, world.Branch);
        restored.StatusCode.ShouldBe(HttpStatusCode.OK, await restored.Content.ReadAsStringAsync(Ct));
        Numbers(await restored.ReadJsonAsync(), "mainGroups").ShouldBe(["12"]);
    }

    [Fact]
    public async Task Its_code_and_name_are_one_of_the_company_and_only_groups_of_the_right_level_that_are_switched_on_can_be_newly_chosen()
    {
        var world = await SetUpAsync();
        var catalogue = await CatalogueAsync(world);
        await CertificateAsync(world, "ISO-9001", "ISO 9001", [catalogue.Valves]);

        await RefusedAsync(world, Certificates, new { code = "iso-9001", name = "Another" }, HttpStatusCode.Conflict, "product_certificate.code_taken");
        await RefusedAsync(world, Certificates, new { code = "Q", name = "iso  9001" }, HttpStatusCode.Conflict, "product_certificate.name_taken");
        await RefusedAsync(world, Certificates, new { code = "A B", name = "Spaced" }, HttpStatusCode.BadRequest, "validation_failed");
        await RefusedAsync(world, Certificates, new { code = "", name = "" }, HttpStatusCode.BadRequest, "validation_failed");

        // A sub group is not a main group, and a main group is not a sub group.
        await RefusedAsync(world, Certificates, new { code = "Q1", name = "Q1", mainGroupIds = new[] { catalogue.Breathers } }, HttpStatusCode.BadRequest, "product_certificate.group_unavailable");
        await RefusedAsync(world, Certificates, new { code = "Q2", name = "Q2", subGroupIds = new[] { catalogue.Valves } }, HttpStatusCode.BadRequest, "product_certificate.group_unavailable");

        // A group that is switched off cannot be newly chosen, but a certificate that already names it keeps it.
        var held = await CertificateAsync(world, "HELD", "Held", [catalogue.Valves]);
        using (var off = await world.Person.PostAsync($"{At(Groups, catalogue.Valves)}/deactivate", null, world.Company, world.Branch))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));
        }

        await RefusedAsync(world, Certificates, new { code = "NEW", name = "New", mainGroupIds = new[] { catalogue.Valves } }, HttpStatusCode.BadRequest, "product_certificate.group_unavailable");
        var kept = await SaveAsync(world, Certificates, held.Id(), new { code = "HELD", name = "Held still", mainGroupIds = new[] { catalogue.Valves }, version = held.Version() });
        Numbers(kept, "mainGroups").ShouldBe(["30"]);

        await RefusedSaveAsync(world, Certificates, held.Id(), new { code = "HELD", name = "Stale", version = held.Version() }, HttpStatusCode.Conflict, "conflict.stale_record");
    }

    [Fact]
    public async Task The_list_is_exported_in_the_words_of_the_screen()
    {
        var world = await SetUpAsync([.. Keeper(), PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Export]);
        var catalogue = await CatalogueAsync(world);
        await CertificateAsync(world, "ALL", "For every product");
        await CertificateAsync(world, "VLV", "For valves", mains: [catalogue.Valves], subs: [catalogue.Breathers]);

        using var response = await world.Person.GetAsync($"{Certificates}/export?format=xlsx", world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var loaded = await new SourceDocumentLoader().LoadAsync(
            "certificates.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", await response.Content.ReadAsByteArrayAsync(Ct), Ct);
        loaded.IsSuccess.ShouldBeTrue();
        var cells = loaded.Value.Sheets.SelectMany(sheet => sheet.Rows.SelectMany(row => row.Select(cell => cell.Text))).ToList();

        cells.ShouldContain("Every product");
        cells.ShouldContain("30 — Valves");
        cells.ShouldContain("1220 — Breathers");

        // A certificate for many groups is named by the first two and a count, as its row on the screen is.
        var more = new List<long> { catalogue.Breathers, catalogue.Relief };
        foreach (var number in new[] { "1230", "1240" })
        {
            more.Add((await CreateAsync(world, Groups, new { level = "sub", number, description = $"Group {number}", parentId = catalogue.Transformers })).Id());
        }

        await CertificateAsync(world, "MANY", "For many groups", subs: [.. more]);
        using var again = await world.Person.GetAsync($"{Certificates}/export?format=xlsx", world.Company, world.Branch);
        var reloaded = await new SourceDocumentLoader().LoadAsync(
            "certificates.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", await again.Content.ReadAsByteArrayAsync(Ct), Ct);
        reloaded.Value.Sheets.SelectMany(sheet => sheet.Rows.SelectMany(row => row.Select(cell => cell.Text))).ShouldContain("1220 — Breathers, 1230 — Group 1230 +2 more");
    }

    // ---- which certificates a product is offered --------------------------------------------------------------------------------

    [Fact]
    public async Task A_product_is_offered_the_certificates_for_its_main_group_or_sub_group_and_those_for_every_product()
    {
        var world = await SetUpAsync();
        var catalogue = await CatalogueAsync(world);
        await CertificateAsync(world, "ALL", "For every product");
        await CertificateAsync(world, "TRF", "For transformers", mains: [catalogue.Transformers]);
        await CertificateAsync(world, "BRE", "For breathers", subs: [catalogue.Breathers]);
        await CertificateAsync(world, "VLV", "For valves", mains: [catalogue.Valves]);

        (await CodesAsync(world, $"{Certificates}/options")).ShouldBe(["ALL", "BRE", "TRF", "VLV"], "with nothing named, every certificate is offered");
        (await CodesAsync(world, $"{Certificates}/options?itemId={catalogue.BreatherItem}")).ShouldBe(["ALL", "BRE", "TRF"], "its sub group and the main group above it");
        (await CodesAsync(world, $"{Certificates}/options?itemId={catalogue.TransformerItem}")).ShouldBe(["ALL", "TRF"], "a sub group's certificate is not for the whole main group");
        (await CodesAsync(world, $"{Certificates}/options?itemId={catalogue.ReliefItem}")).ShouldBe(["ALL", "VLV"]);
        (await CodesAsync(world, $"{Certificates}/options?itemId={catalogue.LooseItem}")).ShouldBe(["ALL"], "an item under no group is offered only what is for every product");
        (await CodesAsync(world, $"{Certificates}/options?productGroupId={catalogue.Breathers}")).ShouldBe(["ALL", "BRE", "TRF"], "an item about to be made is offered what its group will be");

        using var missing = await world.Person.GetAsync($"{Certificates}/options?itemId=999999999", world.Company, world.Branch);
        await missing.ProblemAsync(HttpStatusCode.NotFound, "item.not_found");
    }

    [Fact]
    public async Task Whoever_fills_in_a_form_is_offered_the_certificates_but_the_list_takes_its_own_right()
    {
        var keeper = await SetUpAsync();
        await CertificateAsync(keeper, "CE", "CE marking");
        var other = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        other.UseCompany(keeper.Company);
        other.AddBranch(keeper.Company, keeper.Branch);

        using var options = await other.GetAsync($"{Certificates}/options", keeper.Company, keeper.Branch);
        options.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var list = await other.GetAsync(Certificates, keeper.Company, keeper.Branch);
        await list.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        using var made = await other.PostAsync(Certificates, new { code = "X", name = "X" }, keeper.Company, keeper.Branch);
        await made.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    // ---- on an RFQ line ----------------------------------------------------------------------------------------------------------

    private static object Line(Catalogue catalogue, long? id = null, long[]? certificates = null, long? item = null, string description = "BREATHER, OLTC") =>
        new { id, description, quantity = 1, itemId = item ?? catalogue.BreatherItem, certificateIds = certificates };

    private static List<string> AskedFor(JsonElement rfq, int line = 0) =>
        [.. rfq.GetProperty("lines")[line].GetProperty("certificates").EnumerateArray().Select(certificate => certificate.Text("code")!)];

    [Fact]
    public async Task A_line_asks_for_certificates_which_are_named_and_logged_left_alone_by_a_save_that_says_nothing_of_them_and_cleared_by_an_empty_list()
    {
        var world = await SetUpAsync();
        var catalogue = await CatalogueAsync(world);
        var ce = (await CertificateAsync(world, "CE", "CE marking")).Id();
        var breathing = (await CertificateAsync(world, "BRE", "Breathing test", subs: [catalogue.Breathers])).Id();

        JsonElement rfq = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => rfq = await CreateAsync(
            world, Rfqs, new { customerId = catalogue.Customer, lines = new[] { Line(catalogue, certificates: [ce, breathing, ce]) } }));
        AskedFor(rfq).ShouldBe(["BRE", "CE"], "by code, and each once");
        rfq.GetProperty("lines")[0].GetProperty("certificates")[0].Text("name").ShouldBe("Breathing test");
        string.Join('\n', entries.Select(entry => $"{entry.Description} {entry.New}")).ShouldContain("certificates: BRE, CE");

        var line = rfq.GetProperty("lines")[0].GetProperty("id").GetInt64();
        var untouched = await SaveAsync(world, Rfqs, rfq.Id(), new { customerId = catalogue.Customer, version = rfq.Version(), lines = new[] { Line(catalogue, line) } });
        AskedFor(untouched).ShouldBe(["BRE", "CE"], "a save that says nothing of the certificates keeps them");

        JsonElement fewer = default;
        var change = await ActivityWatch.DuringAsync(platform, async () => fewer = await SaveAsync(
            world, Rfqs, rfq.Id(), new { customerId = catalogue.Customer, version = untouched.Version(), lines = new[] { Line(catalogue, line, [ce]) } }));
        AskedFor(fewer).ShouldBe(["CE"]);
        fewer.Version().ShouldNotBe(untouched.Version());
        change.ShouldContain(entry => entry.Type == "Update" && $"{entry.Old} {entry.New}".Contains("certificates: CE", StringComparison.Ordinal));

        var none = await SaveAsync(world, Rfqs, rfq.Id(), new { customerId = catalogue.Customer, version = fewer.Version(), lines = new[] { Line(catalogue, line, []) } });
        AskedFor(none).ShouldBeEmpty();

        // A line that is taken away takes its certificates with it, so they can be deleted.
        var again = await SaveAsync(world, Rfqs, rfq.Id(), new { customerId = catalogue.Customer, version = none.Version(), lines = new[] { Line(catalogue, line, [breathing]) } });
        await SaveAsync(world, Rfqs, rfq.Id(), new { customerId = catalogue.Customer, version = again.Version(), lines = Array.Empty<object>() });
        await DeleteAsync(world, Certificates, breathing);
    }

    [Fact]
    public async Task A_certificate_new_on_a_line_must_be_switched_on_and_be_for_the_lines_product_but_one_it_already_asks_for_stays()
    {
        var world = await SetUpAsync();
        var catalogue = await CatalogueAsync(world);
        var forValves = (await CertificateAsync(world, "VLV", "Valve test", mains: [catalogue.Valves])).Id();
        var forBreathers = (await CertificateAsync(world, "BRE", "Breathing test", subs: [catalogue.Breathers])).Id();
        var switchedOff = (await CertificateAsync(world, "OLD", "Old test")).Id();
        using (var off = await world.Person.PostAsync($"{At(Certificates, switchedOff)}/deactivate", null, world.Company, world.Branch))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        object Rfq(params object[] lines) => new { customerId = catalogue.Customer, lines };

        await RefusedAsync(world, Rfqs, Rfq(Line(catalogue, certificates: [forValves])), HttpStatusCode.BadRequest, "rfq.certificate_not_for_item");
        await RefusedAsync(world, Rfqs, Rfq(Line(catalogue, certificates: [switchedOff])), HttpStatusCode.BadRequest, "rfq.certificate_unavailable");
        await RefusedAsync(world, Rfqs, Rfq(Line(catalogue, certificates: [999999999L])), HttpStatusCode.BadRequest, "rfq.certificate_unavailable");

        // A line with no item takes any certificate.
        var loose = await CreateAsync(world, Rfqs, Rfq(new { description = "Something", quantity = 1, certificateIds = new[] { forValves } }));
        AskedFor(loose).ShouldBe(["VLV"]);

        // What a line already asks for stays when the item on it changes and the certificate is no longer offered for it, and when it is switched off.
        var rfq = await CreateAsync(world, Rfqs, Rfq(Line(catalogue, certificates: [forBreathers])));
        var line = rfq.GetProperty("lines")[0].GetProperty("id").GetInt64();
        using (var off = await world.Person.PostAsync($"{At(Certificates, forBreathers)}/deactivate", null, world.Company, world.Branch))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var moved = await SaveAsync(world, Rfqs, rfq.Id(), new { customerId = catalogue.Customer, version = rfq.Version(), lines = new[] { Line(catalogue, line, [forBreathers], catalogue.ReliefItem) } });
        AskedFor(moved).ShouldBe(["BRE"]);
        await RefusedSaveAsync(
            world,
            Rfqs,
            rfq.Id(),
            new { customerId = catalogue.Customer, version = moved.Version(), lines = new[] { Line(catalogue, line, [forBreathers, switchedOff], catalogue.ReliefItem) } },
            HttpStatusCode.BadRequest,
            "rfq.certificate_unavailable");
    }

    [Fact]
    public async Task A_certificate_a_line_asks_for_cannot_be_deleted_and_a_group_that_certificates_are_for_cannot_be_either()
    {
        var world = await SetUpAsync();
        var catalogue = await CatalogueAsync(world);
        var ce = (await CertificateAsync(world, "CE", "CE marking", mains: [catalogue.Valves])).Id();

        await DeleteRefusedAsync(world, Groups, catalogue.Valves, "product_group.in_use");

        // A group with nothing under it but a certificate's choice stays, or the certificate would be offered for every product.
        var alone = (await CreateAsync(world, Groups, new { level = "main", number = "99", description = "Alone" })).Id();
        var pinned = (await CertificateAsync(world, "PIN", "Pinned", mains: [alone])).Id();
        await DeleteRefusedAsync(world, Groups, alone, "product_group.used_by_certificates");
        await DeleteAsync(world, Certificates, pinned);
        await DeleteAsync(world, Groups, alone);

        var rfq = await CreateAsync(world, Rfqs, new { customerId = catalogue.Customer, lines = new[] { new { description = "Valve", quantity = 1, itemId = catalogue.ReliefItem, certificateIds = new[] { ce } } } });
        await DeleteRefusedAsync(world, Certificates, ce, "product_certificate.in_use");

        await DeleteAsync(world, Rfqs, rfq.Id());
        await DeleteAsync(world, Certificates, ce);
    }
}
