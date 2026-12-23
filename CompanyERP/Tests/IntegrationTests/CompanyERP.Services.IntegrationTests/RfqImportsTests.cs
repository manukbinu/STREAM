using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>/api/v1/operations/rfq-imports</c> through real HTTP, on the real database, with customer files built in code: a SAP-style RFQ form (a PDF) and an Ariba-style bid sheet (an Excel
/// workbook) are read into one draft RFQ whose lines are matched to the company's own units and items, with everything the person should look at said.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class RfqImportsTests(PlatformFixture platform)
{
    private const string Imports = "/api/v1/operations/rfq-imports";
    private const string Rfqs = "/api/v1/operations/rfqs";
    private const string Uploads = "/api/v1/operations/rfq-files";
    private const string Customers = "/api/v1/operations/customers";
    private const string Units = "/api/v1/procurement/units-of-measure";
    private const string Items = "/api/v1/procurement/items";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page),
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. MakerKit.Rights(),
        .. Records(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Page),
    ];

    private sealed record World(AdminPerson Person, long Company, long Branch, long Customer);

    private async Task<World> SetUpAsync()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var branch = (await person.MakeBranchAsync(company)).Id();
        var world = new World(person, company, branch, 0);
        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas" });
        return world with { Customer = customer.Id() };
    }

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

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static List<JsonElement> Rows(JsonElement record, string list) => [.. record.GetProperty(list).EnumerateArray()];

    private async Task<long> UploadAsync(World world, string name, byte[] content)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Uploads);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", world.Person.Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(ErpHeaders.BranchId, world.Branch.ToString(CultureInfo.InvariantCulture));
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", name } };
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.ReadJsonAsync()).Id();
    }

    private static async Task<JsonElement> ImportAsync(World world, params long[] files)
    {
        using var response = await world.Person.PostAsync(Imports, new { customerId = world.Customer, fileIds = files }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> RefusedAsync(World world, object body, HttpStatusCode status, string? code = null)
    {
        using var response = await world.Person.PostAsync(Imports, body, world.Company, world.Branch);
        return await response.ProblemAsync(status, code);
    }

    private static string[] Codes(JsonElement import) => [.. Rows(import, "warnings").Select(warning => warning.Text("code")!)];

    private static JsonElement Warning(JsonElement import, string code) => Rows(import, "warnings").Single(warning => warning.Text("code") == code);

    // ---- the customer's files, made up ------------------------------------------------------------------------------------------

    private static string[] Head() =>
    [
        "REQUEST FOR QUOTATION",
        "Gulf Gas Operations LLC",
        "Abu Dhabi,United Ara,",
        "Fax:",
        "Email:",
        "DATE: 03.02.2027",
        "RFQ Number 5000123456",
    ];

    private static string[] Block(string reference, string material, string quantity, string unit, string date, string shortText, string maker, string part) =>
    [
        $"{reference} {material} {quantity} {unit} 0.00000 0.00 0 {date}",
        $"Short Text :{shortText}",
        "Old Material Number :",
        "Basic Data Text:",
        $"{shortText} SPECIAL",
        "Classification Text:",
        "Class :VALVE,RELIEF",
        "Characteristics :",
        "SIZE :36",
        "MPN Text:",
        $"Manufacturer Part Number :{part}",
        $"Manufacturer number :0020000001 -{maker}",
        "Tag Number :TAG-77",
        "Agreement / LineNo. Plant Description / Storage Location Description",
        "Gulf Gas - Main Store",
    ];

    private static byte[] FormPdf(params string[][] blocks) => SampleFiles.Pdf(
    [
        [.. Head(), "RFQ DETAILS", "Buyer Details TPI Applicable ?", "Jane Doe NO", "jane.doe@example.test"],
        [.. Head(), $"Total number of line items : {blocks.Length}", "Total Price VAT Delivery", .. blocks.SelectMany(block => block)],
        [.. Head(), "COMMENTS OR SPECIAL INSTRUCTION(PO LONG TEXT) :"],
    ]);

    private static readonly object?[] AribaHeader =
    [
        "Number", "Name", "Answer", "Description", "Intend To Respond", "Reason for not bidding", "Currency", "Unit of Measure", "* Deviation", "* Price", "Quantity",
        "* Manufacturer Name", "* Manufacturer Part Number:", "Discount Amount", "Surcharge Amount", "Supplier Part Id", "* Country Of Origin", "* Delivery (In Calendar Days)",
        "Requested Delivery Date", "Ship To", "InternalNote",
    ];

    private static object?[] AribaItem(string number, string name, int quantity, string unit, string date, string note)
    {
        var row = new object?[AribaHeader.Length];
        row[0] = number;
        row[1] = name;
        row[3] = name;
        row[6] = "USD";
        row[7] = unit;
        row[10] = quantity;
        row[18] = date;
        row[19] = "MAIN SITE | Abu Dhabi |  |  | United Arab Emirates (AE)";
        row[20] = note;
        return row;
    }

    private static object?[] Terms(string number, string name, string answer) => [number, name, answer];

    private static byte[] BidSheet(params object?[][] items) => SampleFiles.Xlsx(
        ("Instructions", [["Required Action"]]),
        ("3 Techno Commercial Envelope", [AribaHeader, Terms("3.3", "Attach the corresponding Technical Bid details", "RFQ 5000123456.pdf"), Terms("3.13.1", "Inco Term", "DDU"), Terms("3.13.2", "Inco Term Location", "Main Store"), .. items]));

    // ---- reading ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_PDF_form_and_an_Excel_bid_sheet_of_one_RFQ_become_one_draft_RFQ_with_each_line_matched_where_the_company_knows_the_item()
    {
        var world = await SetUpAsync();
        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each", aliases = new[] { "Pieces" } });
        var acme = await MakerKit.MakeAsync(world.Person, world.Company, world.Branch, "ACME FITTINGS LTD");
        var byNumber = await CreateAsync(world, Items, new { code = "ITM-1", name = "Valve", unitId = unit.Id(), customerCodes = new[] { new { customerId = world.Customer, materialNumber = "500000000101" } } });
        var other = await MakerKit.MakeAsync(world.Person, world.Company, world.Branch, "OTHER MAKER LTD");
        // An item may have several manufacturers: the line names one of them (the second), and that is enough.
        var byMaker = await CreateAsync(world, Items, new { code = "ITM-2", name = "Breather", unitId = unit.Id(), manufacturers = new[] { new { manufacturerId = other.Id(), partNumber = "OTHER-1" }, new { manufacturerId = acme.Id(), partNumber = "af-br" } } });

        var form = FormPdf(
            Block("00010", "500000000101", "1", "EA", "15.01.2027", "VALVE,RELIEF,AIR,36", "ACME FITTINGS LTD", "AF-36"),
            Block("00020", "500000000102", "2", "EA", "16.01.2027", "GASKET,SPIRAL,4IN", "SEAL WORKS", "SW-4"),
            Block("00030", "500000000103", "1", "EA", "17.01.2027", "BREATHER,SILICAGEL", "ACME FITTINGS LTD", "AF-BR"));
        var sheet = BidSheet(
            AribaItem("3.13.5", "VALVE,RELIEF,AIR,36", 1, "Pieces", "01/15/2027 02:55:00", "Basic Data Text: \nVALVE,RELIEF,AIR,36 SPECIAL \nClassification Text: \nClass :VALVE,RELIEF \nCharacteristics : \nSIZE :36 \nMPN Text: \nManufacturer Part Number :AF-36 \nManufacturer number :0020000001 -ACME FITTINGS LTD \nTag Number :TAG-77 \n"),
            AribaItem("3.13.6", "GASKET,SPIRAL,4IN", 2, "Pieces", "01/16/2027 02:55:00", string.Empty),
            AribaItem("3.13.7", "BREATHER,SILICAGEL", 1, "Pieces", "01/17/2027 02:55:00", string.Empty));

        var import = await ImportAsync(world, await UploadAsync(world, "RFQ 5000123456.pdf", form), await UploadAsync(world, "RFQ 5000123456-VALVES - RFQ.xlsx", sheet));

        import.Text("status").ShouldBe("ready");
        import.Text("reader").ShouldBe("SAP RFQ form + SAP Ariba bid sheet");
        import.Flag("needsCheck").ShouldBeTrue("the title came from a file name");
        import.Flag("isChecked").ShouldBeFalse();
        (await ReadAsync(world, At(Imports, import.Id()))).GetProperty("rfqId").GetInt64().ShouldBe(import.GetProperty("rfqId").GetInt64());

        var rfq = await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        rfq.Text("status").ShouldBe("draft");
        rfq.Flag("isChangeable").ShouldBeTrue();
        rfq.Text("customerRfqNumber").ShouldBe("5000123456");
        rfq.Text("rfqDate").ShouldBe("2027-02-03");
        rfq.Text("buyerName").ShouldBe("Jane Doe");
        rfq.Text("buyerEmail").ShouldBe("jane.doe@example.test");
        rfq.Text("currency").ShouldBe("USD");
        rfq.Text("incoterm").ShouldBe("DDU");
        rfq.Text("incotermPlace").ShouldBe("Main Store");
        rfq.Text("shipTo").ShouldBe("MAIN SITE, Abu Dhabi, United Arab Emirates (AE)");
        rfq.Text("title").ShouldBe("VALVES");
        Rows(rfq, "files").Select(file => file.Text("fileName")).ShouldBe(["RFQ 5000123456.pdf", "RFQ 5000123456-VALVES - RFQ.xlsx"]);
        rfq.GetProperty("import").Id().ShouldBe(import.Id());

        var lines = Rows(rfq, "lines");
        lines.Select(line => line.Text("description")).ShouldBe(["VALVE,RELIEF,AIR,36", "GASKET,SPIRAL,4IN", "BREATHER,SILICAGEL"]);
        lines.Select(line => line.Text("customerLineReference")).ShouldBe(["00010", "00020", "00030"]);
        lines.Select(line => line.Text("customerMaterialNumber")).ShouldBe(["500000000101", "500000000102", "500000000103"]);
        lines.Select(line => line.Text("unitCode")).ShouldBe(["EA", "EA", "EA"]);
        lines.Select(line => line.GetProperty("quantity").GetDecimal()).ShouldBe([1m, 2m, 1m]);
        lines.Select(line => line.Text("requiredDate")).ShouldBe(["2027-01-15", "2027-01-16", "2027-01-17"]);

        // Matched by the customer's number, not matched, and matched by who makes it and its part number.
        lines.Select(line => line.Text("itemCode")).ShouldBe(["ITM-1", null, "ITM-2"]);
        lines[0].Text("manufacturerName").ShouldBe("ACME FITTINGS LTD");
        lines[0].Text("partNumber").ShouldBe("AF-36");
        lines[0].Text("specification").ShouldBe("VALVE,RELIEF,AIR,36 SPECIAL\nClass: VALVE,RELIEF\nSIZE: 36");
        Rows(lines[0], "details").Select(detail => detail.Text("label")).ShouldBe(["Manufacturer number", "Tag Number", "Plant", "Ariba item"], ignoreOrder: true);

        // What the person is told, and what the company's item learned from the second line.
        Warning(import, "rfq_import.items_matched").Text("message").ShouldStartWith("2 of 3 lines");
        Warning(import, "rfq_import.items_matched").Text("severity").ShouldBe("info");
        var missing = Warning(import, "rfq_import.items_missing");
        missing.Text("severity").ShouldBe("warning");
        missing.Text("message").ShouldStartWith("Line 2 has no item yet");
        Warning(import, "rfq_read.title_from_name").Text("severity").ShouldBe("check");
        Rows(await ReadAsync(world, At(Items, byMaker.Id())), "customerCodes").Select(code => code.Text("materialNumber")).ShouldBe(["500000000103"]);
        Rows(await ReadAsync(world, At(Items, byNumber.Id())), "customerCodes").Select(code => code.Text("materialNumber")).ShouldBe(["500000000101"]);
    }

    [Fact]
    public async Task A_part_number_is_the_one_its_manufacturer_gives_the_item_so_a_line_is_not_matched_by_the_number_of_another_manufacturer_of_the_item()
    {
        var world = await SetUpAsync();
        await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        var acme = await MakerKit.MakeAsync(world.Person, world.Company, world.Branch, "ACME FITTINGS LTD");
        var other = await MakerKit.MakeAsync(world.Person, world.Company, world.Branch, "OTHER MAKER LTD");
        await CreateAsync(world, Items, new { code = "ITM-1", name = "Breather", manufacturers = new[] { new { manufacturerId = acme.Id(), partNumber = "AF-1" }, new { manufacturerId = other.Id(), partNumber = "OM-9" } } });
        await CreateAsync(world, Items, new { code = "ITM-2", name = "Valve", manufacturers = new[] { new { manufacturerId = acme.Id(), partNumber = "BF-2" } } });

        var form = FormPdf(
            Block("00010", "500000000101", "1", "EA", "15.01.2027", "BREATHER", "ACME FITTINGS LTD", "AF-1"),
            Block("00020", "500000000102", "1", "EA", "15.01.2027", "BREATHER", "ACME FITTINGS LTD", "OM-9"),
            Block("00030", "500000000103", "1", "EA", "15.01.2027", "VALVE", "OTHER MAKER LTD", "BF-2"),
            Block("00040", "500000000104", "1", "EA", "15.01.2027", "VALVE", "ACME FITTINGS LTD", "bf-2"));

        var import = await ImportAsync(world, await UploadAsync(world, "RFQ 5000123456.pdf", form));

        var rfq = await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        Rows(rfq, "lines").Select(line => line.Text("itemCode")).ShouldBe(["ITM-1", null, null, "ITM-2"], "the number is read with the manufacturer it belongs to, and case does not matter");
    }

    [Fact]
    public async Task An_item_first_made_for_one_customer_is_found_when_another_customer_asks_for_it()
    {
        var world = await SetUpAsync();
        await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        var acme = await MakerKit.MakeAsync(world.Person, world.Company, world.Branch, "ACME FITTINGS LTD");
        object Number(string number) => new { customerId = world.Customer, materialNumber = number };
        await CreateAsync(world, Items, new { code = "ITM-1", name = "INDICATOR,LEVEL", customerCodes = new[] { Number("500000000101") } });
        var renamed = await CreateAsync(world, Items, new { code = "ITM-2", name = "Oil thermometer", manufacturers = new[] { new { manufacturerId = acme.Id() } }, customerCodes = new[] { Number("500000000102") } });
        await CreateAsync(world, Items, new { code = "ITM-3", name = "Pump, dosing", customerCodes = new[] { Number("500000000103") } });
        await CreateAsync(world, Items, new { code = "ITM-4", name = "Something else", customerCodes = new[] { Number("500000000104") } });
        var second = world with { Customer = (await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Desert Oil" })).Id() };

        byte[] Form() => FormPdf(
            Block("00010", "500000000101", "1", "EA", "15.01.2027", "INDICATOR,LEVEL", "NOBODY KNOWN", "X-1"),
            Block("00020", "500000000102", "1", "EA", "15.01.2027", "THERMOMETER,DIAL", "ACME FITTINGS LTD", "OTI"),
            Block("00030", "900000000003", "1", "EA", "15.01.2027", "PUMP, DOSING", "NOBODY KNOWN", "X-3"),
            Block("00040", "500000000104", "1", "EA", "15.01.2027", "GASKET,SPIRAL", "NOBODY KNOWN", "X-4"));

        var import = await ImportAsync(second, await UploadAsync(second, "RFQ 5000123456.pdf", Form()));

        var rfq = await ReadAsync(second, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        Rows(rfq, "lines").Select(line => line.Text("itemCode")).ShouldBe(["ITM-1", "ITM-2", "ITM-3", null], "a number alone, with neither the name nor the manufacturer, may be another customer's number for another thing");
        var byName = Warning(import, "rfq_import.items_matched_by_name");
        byName.Text("severity").ShouldBe("check");
        byName.Text("message")!.ShouldStartWith("Line 3 was matched");
        import.Flag("needsCheck").ShouldBeTrue();

        // The items have learned the second customer's numbers, so its next RFQ finds them without anything to check.
        Rows(await ReadAsync(second, At(Items, renamed.Id())), "customerCodes").Count.ShouldBe(2);
        var again = await ImportAsync(second, await UploadAsync(second, "RFQ 5000123456.pdf", Form()));
        Codes(again).ShouldNotContain("rfq_import.items_matched_by_name");
        Warning(again, "rfq_import.items_matched").Text("message")!.ShouldStartWith("3 of 4 lines");
    }

    [Fact]
    public async Task A_name_does_not_match_an_item_that_the_line_speaks_against_nor_tell_apart_lines_with_different_numbers()
    {
        var world = await SetUpAsync();
        await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        var acme = await MakerKit.MakeAsync(world.Person, world.Company, world.Branch, "ACME FITTINGS LTD");
        await MakerKit.MakeAsync(world.Person, world.Company, world.Branch, "OTHER MAKER LTD");
        await CreateAsync(world, Items, new { code = "ITM-1", name = "VALVE", manufacturers = new[] { new { manufacturerId = acme.Id(), partNumber = "AF-1" } } });
        await CreateAsync(world, Items, new { code = "ITM-2", name = "PUMP", manufacturers = new[] { new { manufacturerId = acme.Id(), partNumber = "AF-2" } } });
        await CreateAsync(world, Items, new { code = "ITM-3", name = "MOTOR", customerCodes = new[] { new { customerId = world.Customer, materialNumber = "500000000999" } } });
        await CreateAsync(world, Items, new { code = "ITM-4", name = "GASKET" });
        await CreateAsync(world, Items, new { code = "ITM-5", name = "CABLE" });
        await CreateAsync(world, Items, new { code = "ITM-6", name = "Cable" });

        var import = await ImportAsync(world, await UploadAsync(world, "RFQ 5000123456.pdf", FormPdf(
            Block("00010", "500000000101", "1", "EA", "15.01.2027", "VALVE", "ACME FITTINGS LTD", "AF-9"),
            Block("00020", "500000000102", "1", "EA", "15.01.2027", "PUMP", "OTHER MAKER LTD", "AF-2"),
            Block("00030", "500000000103", "1", "EA", "15.01.2027", "MOTOR", "NOBODY KNOWN", "M-1"),
            Block("00040", "500000000104", "1", "EA", "15.01.2027", "GASKET", "NOBODY KNOWN", "G-1"),
            Block("00050", "500000000105", "1", "EA", "15.01.2027", "GASKET", "NOBODY KNOWN", "G-2"),
            Block("00060", "500000000106", "1", "EA", "15.01.2027", "CABLE", "NOBODY KNOWN", "C-1"))));

        var rfq = await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        Rows(rfq, "lines").ShouldAllBe(line => Nothing(line, "itemCode"));
        Warning(import, "rfq_import.item_ambiguous").GetProperty("line").GetInt32().ShouldBe(6);
    }

    [Fact]
    public async Task An_Excel_bid_sheet_alone_is_read_with_its_units_found_by_another_name_and_the_number_it_does_not_say_taken_from_its_name_and_marked_to_be_checked()
    {
        var world = await SetUpAsync();
        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each", aliases = new[] { "Pieces" } });
        var sheet = BidSheet(AribaItem("3.13.5", "PUMP,DOSING", 3, "Pieces", "03/01/2027 02:55:00", string.Empty));

        var import = await ImportAsync(world, await UploadAsync(world, "RFQ 5000123456-PUMPS.xlsx", sheet));

        import.Text("reader").ShouldBe("SAP Ariba bid sheet");
        var rfq = await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        rfq.Text("customerRfqNumber").ShouldBe("5000123456", "the attachment the sheet names says it");
        rfq.Text("title").ShouldBe("PUMPS");
        var line = Rows(rfq, "lines").Single();
        (line.Text("unitCode"), line.GetProperty("unitId").GetInt64()).ShouldBe(("EA", unit.Id()), "'Pieces' is another name of EA");
        line.GetProperty("quantity").GetDecimal().ShouldBe(3m);
        line.Text("requiredDate").ShouldBe("2027-03-01");
        Nothing(line, "customerMaterialNumber").ShouldBeTrue("the sheet does not give the customer's numbers");
        Warning(import, "rfq_read.number_from_name").Text("severity").ShouldBe("check");
        import.Flag("needsCheck").ShouldBeTrue();
    }

    [Fact]
    public async Task A_PDF_form_alone_is_read_and_needs_no_check_when_nothing_was_guessed()
    {
        var world = await SetUpAsync();
        await CreateAsync(world, Units, new { code = "EA", name = "Each" });

        var import = await ImportAsync(world, await UploadAsync(world, "something.pdf", FormPdf(Block("00010", "500000000101", "4", "EA", "15.01.2027", "VALVE,RELIEF", "ACME", "AF-1"))));

        import.Text("reader").ShouldBe("SAP RFQ form");
        import.Flag("needsCheck").ShouldBeFalse();
        Codes(import).ShouldBe(["rfq_import.items_missing"]);
        var rfq = await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        rfq.Text("customerRfqNumber").ShouldBe("5000123456");
        Rows(rfq, "lines").Single().GetProperty("quantity").GetDecimal().ShouldBe(4m);
    }

    [Fact]
    public async Task A_file_no_reader_knows_still_makes_an_RFQ_with_the_file_and_no_lines_so_that_nothing_uploaded_is_lost()
    {
        var world = await SetUpAsync();
        var pdf = SampleFiles.Pdf(["An invoice", "Item Qty Price", "Pump 1 100"]);

        var import = await ImportAsync(world, await UploadAsync(world, "RFQ 7000123456 pumps.pdf", pdf));

        import.Text("status").ShouldBe("unreadable");
        Nothing(import, "reader").ShouldBeTrue();
        Codes(import).ShouldBe(["rfq_import.layout_unknown", "rfq_read.number_from_name"], ignoreOrder: true);
        import.Flag("needsCheck").ShouldBeTrue("the number and the title came from the name of the file");

        var rfq = await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        Rows(rfq, "lines").ShouldBeEmpty();
        Rows(rfq, "files").Single().Text("fileName").ShouldBe("RFQ 7000123456 pumps.pdf");
        rfq.Text("customerRfqNumber").ShouldBe("7000123456");
        rfq.Text("title").ShouldBe("pumps");
        rfq.Flag("isChangeable").ShouldBeTrue();
    }

    [Fact]
    public async Task A_unit_that_cannot_be_found_or_is_switched_off_is_said_by_line_and_left_out()
    {
        var world = await SetUpAsync();
        var off = await CreateAsync(world, Units, new { code = "OLD", name = "Old unit", aliases = new[] { "Barrels" } });
        using (var response = await world.Person.PostAsync($"{At(Units, off.Id())}/deactivate", null, world.Company, world.Branch))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var sheet = BidSheet(
            AribaItem("3.13.5", "PIPE,2IN", 1, "Furlongs", "03/01/2027 02:55:00", string.Empty),
            AribaItem("3.13.6", "OIL,TRANSFORMER", 1, "Barrels", "03/01/2027 02:55:00", string.Empty),
            AribaItem("3.13.7", "CABLE,4MM", 1, string.Empty, "03/01/2027 02:55:00", string.Empty));

        var import = await ImportAsync(world, await UploadAsync(world, "RFQ 5000123456.xlsx", sheet));

        var rfq = await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        Rows(rfq, "lines").ShouldAllBe(line => Nothing(line, "unitId"));
        var unitWarnings = Rows(import, "warnings").Where(warning => warning.Text("code")!.StartsWith("rfq_import.unit_", StringComparison.Ordinal)).ToList();
        unitWarnings.Select(warning => (warning.Text("code"), warning.GetProperty("line").GetInt32())).ShouldBe([("rfq_import.unit_unknown", 1), ("rfq_import.unit_inactive", 2), ("rfq_import.unit_missing", 3)]);
        unitWarnings[0].Text("message")!.ShouldContain("'Furlongs'");
    }

    [Fact]
    public async Task A_line_whose_quantity_could_not_be_read_is_kept_with_one_and_marked_to_be_checked()
    {
        var world = await SetUpAsync();

        var import = await ImportAsync(world, await UploadAsync(world, "form.pdf", FormPdf(Block("00010", "500000000101", "0", "EA", "15.01.2027", "VALVE,RELIEF", "ACME", "AF-1"))));

        Rows(await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64())), "lines").Single().GetProperty("quantity").GetDecimal().ShouldBe(1m);
        var warning = Warning(import, "rfq_import.quantity_unreadable");
        (warning.Text("severity"), warning.GetProperty("line").GetInt32()).ShouldBe(("check", 1));
        import.Flag("needsCheck").ShouldBeTrue();
    }

    [Fact]
    public async Task A_second_PDF_is_kept_with_the_RFQ_but_not_read()
    {
        var world = await SetUpAsync();
        var one = await UploadAsync(world, "first.pdf", FormPdf(Block("00010", "500000000101", "1", "EA", "15.01.2027", "VALVE", "ACME", "AF-1")));
        var two = await UploadAsync(world, "second.pdf", FormPdf(Block("00010", "500000000999", "9", "EA", "15.01.2027", "OTHER", "ACME", "AF-9")));

        var import = await ImportAsync(world, one, two);

        var rfq = await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        Rows(rfq, "lines").Single().Text("description").ShouldBe("VALVE");
        Rows(rfq, "files").Count.ShouldBe(2);
        Warning(import, "rfq_import.file_not_read").Text("message")!.ShouldContain("second.pdf");
    }

    [Fact]
    public async Task A_damaged_file_is_refused_with_a_reason_and_nothing_is_made_nor_a_number_used()
    {
        var world = await SetUpAsync();
        var damaged = await UploadAsync(world, "rfq.pdf", "%PDF-1.4\nthis is not a pdf at all\n%%EOF\n"u8.ToArray());

        var problem = await RefusedAsync(world, new { customerId = world.Customer, fileIds = new[] { damaged } }, HttpStatusCode.BadRequest);

        problem.Text("code").ShouldBeOneOf("rfq_import.unreadable_file");
        (await ReadAsync(world, Rfqs)).GetProperty("items").GetArrayLength().ShouldBe(0);

        // The next RFQ the company makes is number one.
        using var made = await world.Person.PostAsync(Rfqs, new { customerId = world.Customer }, world.Company, world.Branch);
        (await made.ReadJsonAsync()).Text("number")!.ShouldEndWith("00001");
    }

    // ---- who may, and with what ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_is_sent_is_judged_before_anything_is_read()
    {
        var world = await SetUpAsync();
        var file = await UploadAsync(world, "form.pdf", FormPdf(Block("00010", "500000000101", "1", "EA", "15.01.2027", "VALVE", "ACME", "AF-1")));

        (await RefusedAsync(world, new { fileIds = new[] { file } }, HttpStatusCode.BadRequest)).FieldErrors("customerId").ShouldNotBeEmpty();
        (await RefusedAsync(world, new { customerId = world.Customer, fileIds = Array.Empty<long>() }, HttpStatusCode.BadRequest)).FieldErrors("fileIds").ShouldNotBeEmpty();
        (await RefusedAsync(world, new { customerId = world.Customer, fileIds = new long[] { 1, 2, 3, 4, 5 } }, HttpStatusCode.BadRequest)).FieldErrors("fileIds").ShouldNotBeEmpty();
        await RefusedAsync(world, new { customerId = 999_999_999_999, fileIds = new[] { file } }, HttpStatusCode.BadRequest, "rfq.customer_unavailable");
        await RefusedAsync(world, new { customerId = world.Customer, fileIds = new long[] { 999_999_999_999 } }, HttpStatusCode.BadRequest, "rfq.file_unavailable");

        // A file belongs to whoever uploaded it, and to one RFQ.
        var colleague = await AdminPerson.CreateAsync(platform, Keeper());
        colleague.UseCompany(world.Company);
        colleague.AddBranch(world.Company, world.Branch);
        using (var stolen = await colleague.PostAsync(Imports, new { customerId = world.Customer, fileIds = new[] { file } }, world.Company, world.Branch))
        {
            await stolen.ProblemAsync(HttpStatusCode.BadRequest, "rfq.file_unavailable");
        }

        _ = await ImportAsync(world, file);
        await RefusedAsync(world, new { customerId = world.Customer, fileIds = new[] { file } }, HttpStatusCode.BadRequest, "rfq.file_unavailable");

        // A reading is made in a branch, and needs the permission to make RFQs.
        using var noBranch = await world.Person.PostAsync(Imports, new { customerId = world.Customer, fileIds = new[] { file } }, world.Company);
        await noBranch.ProblemAsync(HttpStatusCode.BadRequest, "context.branch_required");
        var reader = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        reader.UseCompany(world.Company);
        reader.AddBranch(world.Company, world.Branch);
        using var forbidden = await reader.PostAsync(Imports, new { customerId = world.Customer, fileIds = new[] { file } }, world.Company, world.Branch);
        await forbidden.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    [Fact]
    public async Task A_reading_is_looked_up_by_its_id_in_its_own_branch_and_is_marked_checked_by_somebody_who_may_change_RFQs()
    {
        var world = await SetUpAsync();
        var import = await ImportAsync(world, await UploadAsync(world, "RFQ 5000123456.xlsx", BidSheet(AribaItem("3.13.5", "PUMP", 1, "EA", "03/01/2027 02:55:00", string.Empty))));
        import.Flag("needsCheck").ShouldBeTrue();

        var second = (await world.Person.MakeBranchAsync(world.Company)).Id();
        using (var elsewhere = await world.Person.GetAsync(At(Imports, import.Id()), world.Company, second))
        {
            await elsewhere.ProblemAsync(HttpStatusCode.NotFound, "rfq_import.not_found");
        }

        var reader = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        reader.UseCompany(world.Company);
        reader.AddBranch(world.Company, world.Branch);
        using (var refused = await reader.PostAsync($"{At(Imports, import.Id())}/checked", null, world.Company, world.Branch))
        {
            await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using var checkedResponse = await world.Person.PostAsync($"{At(Imports, import.Id())}/checked", null, world.Company, world.Branch);
        var done = await checkedResponse.ReadJsonAsync();
        (done.Flag("isChecked"), done.Flag("needsCheck")).ShouldBe((true, false));

        var rfq = await ReadAsync(world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));
        rfq.GetProperty("import").Flag("isChecked").ShouldBeTrue();
        (await ReadAsync(world, At(Imports, import.Id()))).Flag("isChecked").ShouldBeTrue();
    }

    private static bool Nothing(JsonElement record, string name) => !record.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null;
}
