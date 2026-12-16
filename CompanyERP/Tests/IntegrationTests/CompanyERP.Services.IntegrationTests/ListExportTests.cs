using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Printing and exporting the lists of the Procurement masters and the RFQs (docs/adr/0050), through real HTTP: what comes out is the list itself (the same filter, search and sort, every row, in the
/// words of the screen), each file kind needs its own right, a list that is too long is refused and never cut short, and a print is a PDF shown in the browser.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ListExportTests(PlatformFixture platform)
{
    private const string Units = "/api/v1/procurement/units-of-measure";
    private const string Groups = "/api/v1/procurement/product-groups";
    private const string Makers = "/api/v1/procurement/manufacturers";
    private const string Items = "/api/v1/procurement/items";
    private const string Rfqs = "/api/v1/operations/rfqs";
    private const string Customers = "/api/v1/operations/customers";
    private const string Suppliers = "/api/v1/operations/suppliers";

    private const string Pdf = "application/pdf";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static string[] Everything(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore", $"{page}.export", $"{page}.print"];

    private static string[] Keeper() =>
    [
        .. Everything(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Everything(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page),
        .. Everything(PermissionCodes.Procurement.Basic.Manufacturers.Manufacturer.Page),
        .. Everything(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Page),
        .. Everything(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page),
        .. Everything(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Everything(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
    ];

    private sealed record World(AdminPerson Person, long Company, long Branch, long Unit, long Sub, long Maker);

    private async Task<World> SetUpAsync()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var branch = (await person.MakeBranchAsync(company)).Id();
        var world = new World(person, company, branch, 0, 0, 0);
        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each", aliases = new[] { "Pieces", "PCS" } });
        var main = await CreateAsync(world, Groups, new { level = "main", number = "12", description = "Valves" });
        var sub = await CreateAsync(world, Groups, new { level = "sub", number = "1220", description = "Relief valves", parentId = main.Id() });
        var maker = await CreateAsync(world, Makers, new { name = "COMEM", countryCode = "IT", aliases = new[] { "COMEM S.p.A." } });
        return world with { Unit = unit.Id(), Sub = sub.Id(), Maker = maker.Id() };
    }

    private static async Task<JsonElement> CreateAsync(World world, string url, object body)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<(byte[] Bytes, HttpResponseMessage Response)> GetFileAsync(AdminPerson person, World world, string url)
    {
        var response = await person.GetAsync(url, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadAsByteArrayAsync(Ct), response);
    }

    private static async Task<SourceDocument> LoadAsync(string name, string type, byte[] content)
    {
        var loaded = await new SourceDocumentLoader().LoadAsync(name, type, content, Ct);
        loaded.IsSuccess.ShouldBeTrue(loaded.IsFailure ? loaded.Error.Message : string.Empty);
        return loaded.Value;
    }

    /// <summary>The rows of the sheet under its headings, as the text of each cell.</summary>
    private static (List<string> Headings, List<List<string>> Rows) Table(SourceDocument document, string firstHeading)
    {
        var sheet = document.Sheets.ShouldHaveSingleItem();
        var header = sheet.Rows.ToList().FindIndex(row => row.Count > 0 && row[0].Text == firstHeading);
        header.ShouldBeGreaterThanOrEqualTo(0, $"a row of headings that starts with '{firstHeading}'");
        var headings = sheet.Rows[header].Select(cell => cell.Text).Where(text => !string.IsNullOrEmpty(text)).ToList();
        var rows = sheet.Rows.Skip(header + 1).Select(row => row.Take(headings.Count).Select(cell => cell.Text).ToList()).Where(row => row.Any(text => !string.IsNullOrEmpty(text))).ToList();
        return (headings, rows);
    }

    private static async Task<List<JsonElement>> ListedAsync(World world, string url)
    {
        using var response = await world.Person.GetAsync($"{url}{(url.Contains('?', StringComparison.Ordinal) ? "&" : "?")}pageSize=200", world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray()];
    }

    // ---- what comes out is the list ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_items_come_out_as_the_list_shows_them_with_its_search_and_sort_and_in_the_words_of_the_screen()
    {
        var world = await SetUpAsync();
        foreach (var (code, name) in new[] { ("ITM-0001", "Valve, relief"), ("ITM-0002", "Gasket, flange"), ("ITM-0003", "Valve, ball"), ("ITM-0004", "Valve, gate") })
        {
            await CreateAsync(world, Items, new { code, name, unitId = world.Unit, productGroupId = world.Sub, manufacturers = new[] { new { manufacturerId = world.Maker, partNumber = $"PN-{code}" } } });
        }

        var query = "search=valve&sortBy=name&sortDirection=desc";
        var listed = await ListedAsync(world, $"{Items}?{query}");
        listed.Count.ShouldBe(3);

        var (bytes, response) = await GetFileAsync(world.Person, world, $"{Items}/export?{query}&format=xlsx");
        response.Content.Headers.ContentType?.MediaType.ShouldBe(Xlsx);
        response.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        response.Content.Headers.ContentDisposition?.FileName?.Trim('"').ShouldStartWith("Items ");
        var (headings, rows) = Table(await LoadAsync("items.xlsx", Xlsx, bytes), "Item ID");

        headings.ShouldBe(["Item ID", "Name", "Main group", "Sub group", "Unit", "Manufacturers", "Part numbers", "Status"]);
        rows.Select(row => row[0]).ShouldBe([.. listed.Select(item => item.Text("code")!)], "the same rows in the same order as the list");
        rows[0].ShouldBe(["ITM-0001", "Valve, relief", "12 — Valves", "1220 — Relief valves", "EA", "COMEM", "PN-ITM-0001", "Active"], "what the screen shows: the names, not the ids");
        rows.Select(row => row[1]).ShouldNotContain("Gasket, flange", "the search of the screen is kept");

        var sheetText = string.Join('\n', (await LoadAsync("items.xlsx", Xlsx, bytes)).Sheets[0].Rows.SelectMany(row => row.Select(cell => cell.Text)));
        sheetText.ShouldContain("Search: valve");
        sheetText.ShouldContain("3 rows");
    }

    [Fact]
    public async Task The_other_lists_come_out_too_and_a_status_filter_is_kept()
    {
        var world = await SetUpAsync();
        await CreateAsync(world, Units, new { code = "M", name = "Metre", isActive = false });
        await CreateAsync(world, Groups, new { level = "main", number = "14", description = "Gaskets" });
        await CreateAsync(world, Makers, new { name = "Expo Technologies", countryCode = "GB" });
        await AdministrationDatabase.SeedEmiratesAsync(platform.Administration.Services, NullLogger.Instance, Ct);
        await CreateAsync(world, Makers, new { name = "Gulf Valves", countryCode = "AE", emirateCode = "DXB" });

        var (units, _) = await GetFileAsync(world.Person, world, $"{Units}/export?format=xlsx&status=inactive");
        var unitTable = Table(await LoadAsync("u.xlsx", Xlsx, units), "Code");
        unitTable.Headings.ShouldBe(["Code", "Name", "Other names", "Status"]);
        unitTable.Rows.ShouldBe([["M", "Metre", string.Empty, "Inactive"]], "only the inactive units, as the filter asked");

        var (allUnits, _) = await GetFileAsync(world.Person, world, $"{Units}/export?format=xlsx&sortBy=code");
        Table(await LoadAsync("u.xlsx", Xlsx, allUnits), "Code").Rows.Select(row => (row[0], row[2])).ShouldBe([("EA", "PCS, Pieces"), ("M", string.Empty)]);

        var (groups, _) = await GetFileAsync(world.Person, world, $"{Groups}/export?format=xlsx&sortBy=number");
        Table(await LoadAsync("g.xlsx", Xlsx, groups), "Number").Rows.Select(row => (row[0], row[1])).ShouldBe([("12", "Valves"), ("1220", "Relief valves"), ("14", "Gaskets")]);

        var (makers, _) = await GetFileAsync(world.Person, world, $"{Makers}/export?format=xlsx&sortBy=name");
        var makerTable = Table(await LoadAsync("m.xlsx", Xlsx, makers), "Manufacturer ID");
        makerTable.Headings.ShouldBe(["Manufacturer ID", "Name", "Country", "Emirate", "Other names", "Status"]);
        makerTable.Rows.Select(row => (row[0], row[1], row[2], row[3], row[4])).ShouldBe(
            [(string.Empty, "COMEM", "IT", string.Empty, "COMEM S.p.A."), (string.Empty, "Expo Technologies", "GB", string.Empty, string.Empty), (string.Empty, "Gulf Valves", "AE", "Dubai", string.Empty)],
            "the emirate is said by its name, as the screen says it, and a manufacturer that has no ID has an empty first cell");
    }

    [Fact]
    public async Task The_supplier_list_comes_out_with_its_status_and_country_filters_and_a_print_is_a_pdf()
    {
        var world = await SetUpAsync();
        await CreateAsync(world, Suppliers, new { code = "SUP-001", name = "Gulf Valves LLC", countryCode = "AE", activeFrom = "2026-01-01", isActive = true });
        await CreateAsync(world, Suppliers, new { code = "SUP-002", name = "Roma Pumps SpA", countryCode = "IT", activeFrom = "2026-01-01", isActive = true });

        var (all, response) = await GetFileAsync(world.Person, world, $"{Suppliers}/export?format=xlsx&sortBy=code");
        response.Content.Headers.ContentType?.MediaType.ShouldBe(Xlsx);
        var table = Table(await LoadAsync("s.xlsx", Xlsx, all), "ID");
        table.Headings.ShouldBe(["ID", "Name", "Country", "TRN", "Mobile", "Payment schedule", "Branch", "Status"]);
        table.Rows.Select(row => (row[0], row[1], row[2], row[7])).ShouldBe([("SUP-001", "Gulf Valves LLC", "AE", "Active"), ("SUP-002", "Roma Pumps SpA", "IT", "Active")]);

        var (italy, _) = await GetFileAsync(world.Person, world, $"{Suppliers}/export?format=xlsx&countryCode=IT");
        Table(await LoadAsync("s.xlsx", Xlsx, italy), "ID").Rows.Select(row => row[0]).ShouldBe(["SUP-002"], "only the country the list was filtered by");

        var (printed, printResponse) = await GetFileAsync(world.Person, world, $"{Suppliers}/print");
        printResponse.Content.Headers.ContentType?.MediaType.ShouldBe(Pdf);
        printed.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task The_RFQ_list_comes_out_with_the_customer_and_the_status_in_words()
    {
        var world = await SetUpAsync();
        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas Operations" });
        var rfq = await CreateAsync(world, Rfqs, new { customerId = customer.Id(), customerRfqNumber = "6000158172", title = "Transformers", lines = new object[] { new { description = "Valve", quantity = 1 } } });

        var (bytes, _) = await GetFileAsync(world.Person, world, $"{Rfqs}/export?format=xlsx");
        var (headings, rows) = Table(await LoadAsync("r.xlsx", Xlsx, bytes), "RFQ number");

        headings.ShouldBe(["RFQ number", "Customer", "Customer's RFQ no.", "RFQ date", "Title", "Lines", "Status", "Created by", "Created on", "Branch"]);
        var row = rows.ShouldHaveSingleItem();
        row[0].ShouldBe(rfq.Text("number"));
        row[1].ShouldEndWith("Gulf Gas Operations");
        (row[2], row[4], row[6]).ShouldBe(("6000158172", "Transformers", "Draft"));

        // A customer filter narrows it, as the list's does.
        var (none, _) = await GetFileAsync(world.Person, world, $"{Rfqs}/export?format=xlsx&customerId=1");
        Table(await LoadAsync("r.xlsx", Xlsx, none), "RFQ number").Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task One_RFQ_is_a_document_with_its_head_and_its_lines_and_names_a_supplier_by_its_ID_only()
    {
        var world = await SetUpAsync();
        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas Operations" });
        var item = await CreateAsync(world, Items, new { code = "ITM-0001", name = "Breather", unitId = world.Unit, manufacturers = new[] { new { manufacturerId = world.Maker } } });
        var supplierCode = AdminNames.Code("SUP");
        await CreateAsync(world, "/api/v1/operations/suppliers", new { code = supplierCode, name = "Secret Trading LLC", activeFrom = "2026-01-01", email = "sales@secret-trading.example", manufacturerIds = new[] { world.Maker } });

        var rfq = await CreateAsync(world, Rfqs, new { customerId = customer.Id(), title = "Transformers", currency = "USD", incoterm = "DDU", lines = new object[] { new { description = "BREATHER, OLTC", quantity = 2.5, itemId = item.Id(), unitId = world.Unit, specification = "with oil seal" } } });

        var (bytes, _) = await GetFileAsync(world.Person, world, $"{Rfqs}/{rfq.Id().ToString(CultureInfo.InvariantCulture)}/export?format=xlsx");
        var sheet = (await LoadAsync("one.xlsx", Xlsx, bytes)).Sheets.ShouldHaveSingleItem();
        var text = sheet.Rows.SelectMany(row => row.Select(cell => cell.Text)).Where(value => !string.IsNullOrEmpty(value)).ToList();

        text.ShouldContain(rfq.Text("number")!);
        text.ShouldContain("Transformers");
        text.ShouldContain("Draft");
        text.ShouldContain("DDU");
        var (headings, rows) = Table(await LoadAsync("one.xlsx", Xlsx, bytes), "#");
        headings.ShouldBe(["#", "Customer ref.", "Customer material no.", "Item ID", "Description", "Specification", "Manufacturer", "Part number", "Quantity", "Unit", "Needed by", "Suppliers (IDs)"]);
        var line = rows.ShouldHaveSingleItem();
        (line[3], line[4], line[5], line[9], line[11]).ShouldBe(("ITM-0001", "BREATHER, OLTC", "with oil seal", "EA", supplierCode), "the supplier of the line is shown by its ID");
        string.Join('\n', text).ShouldNotContain("Secret", Case.Insensitive);
        string.Join('\n', text).ShouldNotContain("secret-trading", Case.Insensitive);
        sheet.Cell(sheet.Rows.ToList().FindIndex(row => row.Count > 0 && row[0].Text == "#") + 1, 8).Number.ShouldBe(2.5m);

        using var print = await world.Person.GetAsync($"{Rfqs}/{rfq.Id().ToString(CultureInfo.InvariantCulture)}/print", world.Company, world.Branch);
        print.StatusCode.ShouldBe(HttpStatusCode.OK);
        print.Content.Headers.ContentType?.MediaType.ShouldBe(Pdf);
        var pdf = await LoadAsync("one.pdf", Pdf, await print.Content.ReadAsByteArrayAsync(Ct));
        string.Join('\n', pdf.Pages.SelectMany(page => page.Lines)).ShouldContain(rfq.Text("number")!);
    }

    // ---- who may, and how much ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Each_kind_of_file_needs_its_own_right()
    {
        var world = await SetUpAsync();
        var page = PermissionCodes.Procurement.Basic.Items.Item.Page;
        var viewer = await AdminPerson.CreateAsync(platform, $"{page}.view");
        var exporter = await AdminPerson.CreateAsync(platform, $"{page}.view", $"{page}.export");
        var printer = await AdminPerson.CreateAsync(platform, $"{page}.view", $"{page}.print");
        foreach (var person in new[] { viewer, exporter, printer })
        {
            person.UseCompany(world.Company);
            person.AddBranch(world.Company, world.Branch);
        }

        async Task<HttpStatusCode> StatusOfAsync(AdminPerson person, string path)
        {
            using var response = await person.GetAsync($"{Items}/{path}", world.Company, world.Branch);
            return response.StatusCode;
        }

        (await StatusOfAsync(viewer, "export?format=xlsx")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusOfAsync(viewer, "print")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusOfAsync(exporter, "export?format=pdf")).ShouldBe(HttpStatusCode.OK);
        (await StatusOfAsync(exporter, "print")).ShouldBe(HttpStatusCode.Forbidden, "being allowed to export is not being allowed to print");
        (await StatusOfAsync(printer, "print")).ShouldBe(HttpStatusCode.OK);
        (await StatusOfAsync(printer, "export?format=xlsx")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_print_is_a_PDF_shown_in_the_browser_and_an_export_is_a_download_in_the_format_asked_for()
    {
        var world = await SetUpAsync();
        await CreateAsync(world, Items, new { code = "ITM-0001", name = "Valve, relief", unitId = world.Unit });

        using var print = await world.Person.GetAsync($"{Items}/print", world.Company, world.Branch);
        print.StatusCode.ShouldBe(HttpStatusCode.OK);
        print.Content.Headers.ContentType?.MediaType.ShouldBe(Pdf);
        print.Content.Headers.ContentDisposition.ShouldBeNull("inline: the browser shows it, and prints from there");
        print.Headers.GetValues("Content-Security-Policy").ShouldBe(["frame-ancestors 'none'"], "a policy of default-src 'none' would shut out the browser's PDF viewer");
        print.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        print.Headers.GetValues("Cache-Control").ShouldContain("no-store");
        var pdf = await LoadAsync("items.pdf", Pdf, await print.Content.ReadAsByteArrayAsync(Ct));
        var text = string.Join('\n', pdf.Pages.SelectMany(pageOfText => pageOfText.Lines));
        text.ShouldContain("Items");
        text.ShouldContain("Valve, relief");
        System.Text.RegularExpressions.Regex.IsMatch(text, @"1\s*row").ShouldBeTrue("the note says how many rows there are (a PDF reader may run the words together)");

        var (bytes, response) = await GetFileAsync(world.Person, world, $"{Items}/export?format=pdf");
        response.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        (await LoadAsync("items.pdf", Pdf, bytes)).Pages.ShouldNotBeEmpty();

        using var unknown = await world.Person.GetAsync($"{Items}/export?format=doc", world.Company, world.Branch);
        await unknown.ProblemAsync(HttpStatusCode.BadRequest, "export.unknown_format");
        using var missing = await world.Person.GetAsync($"{Items}/export", world.Company, world.Branch);
        await missing.ProblemAsync(HttpStatusCode.BadRequest, "export.unknown_format");
    }

    [Fact]
    public async Task A_list_with_more_rows_than_the_limit_is_refused_and_not_cut_short_until_it_is_narrowed()
    {
        var world = await SetUpAsync();
        for (var number = 0; number < 101; number++)
        {
            await CreateAsync(world, Groups, new { level = "main", number = $"9{number:D3}", description = number < 3 ? $"Wanted {number}" : $"Other {number:D3}" });
        }

        using var refused = await world.Person.GetAsync($"{Groups}/export?format=xlsx", world.Company, world.Branch);
        (await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "export.too_many_rows")).Text("detail")!.ShouldContain("103");

        using var print = await world.Person.GetAsync($"{Groups}/print", world.Company, world.Branch);
        await print.ProblemAsync(HttpStatusCode.UnprocessableEntity, "export.too_many_rows");

        // Narrowed by the search, it comes out, all of it.
        var (bytes, _) = await GetFileAsync(world.Person, world, $"{Groups}/export?format=xlsx&search=Wanted&sortBy=number");
        Table(await LoadAsync("g.xlsx", Xlsx, bytes), "Number").Rows.Select(row => row[1]).ShouldBe(["Wanted 0", "Wanted 1", "Wanted 2"]);
    }
}
