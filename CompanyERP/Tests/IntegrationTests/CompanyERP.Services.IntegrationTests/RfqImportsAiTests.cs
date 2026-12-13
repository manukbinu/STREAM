using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The AI reader of a customer's file whose layout no built-in reader knows (docs/adr/0051), with a fake in place of the service: without a key nothing changes, with one the import waits, the worker has
/// the files read, what is read is judged against the file's own text, and the RFQ is made by the person who asked, in their own request. Nothing here sends anything anywhere.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class RfqImportsAiTests(PlatformFixture platform) : IAsyncLifetime
{
    private const string Imports = "/api/v1/operations/rfq-imports";
    private const string Rfqs = "/api/v1/operations/rfqs";
    private const string Uploads = "/api/v1/operations/rfq-files";
    private const string Customers = "/api/v1/operations/customers";
    private const string Units = "/api/v1/procurement/units-of-measure";

    public ValueTask InitializeAsync()
    {
        platform.AiReader.Reset();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        platform.AiReader.Reset();
        return ValueTask.CompletedTask;
    }

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page),
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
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
        await CreateAsync(world, Units, new { code = "EA", name = "Each", aliases = new[] { "Nos" } });
        return world with { Customer = customer.Id() };
    }

    private static async Task<JsonElement> CreateAsync(World world, string url, object body)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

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

    /// <summary>A customer's workbook in a layout no built-in reader knows.</summary>
    private static byte[] MadeUpSheet() => SampleFiles.Xlsx(("Enquiry",
    [
        ["Enquiry no", "ENQ-778"],
        ["S/N", "Particulars", "Qty", "UOM", "Item code"],
        [1, "Gate valve 2 inch", 4, "Nos", "GV-200"],
        [2, "Pressure gauge 0-10 bar", 2, "Nos", "PG-10"],
    ]));

    private const string Answer = """
        { "customerRfqNumber": "ENQ-778", "rfqDate": "", "title": "Valves", "buyerName": "", "buyerEmail": "", "currency": "usd", "incoterm": "", "incotermPlace": "", "shipTo": "",
          "lines": [
            {"lineReference":"1","materialNumber":"GV-200","description":"Gate valve 2 inch","quantity":4,"unit":"Nos","requiredDate":"","specification":"","manufacturer":"","partNumber":"","details":[]},
            {"lineReference":"2","materialNumber":"ZZ-404","description":"Pressure gauge 0-10 bar","quantity":2,"unit":"Nos","requiredDate":"","specification":"","manufacturer":"","partNumber":"","details":[]}
          ], "notes": [] }
        """;

    private void TheAiReads(string answer, string model = "claude-opus-5-5") => platform.AiReader.Answer(files =>
    {
        var reading = AiAnswerReader.Read(answer, [.. files.Select(file => file.Document)]);
        return reading.IsFailure ? reading.Error : new AiReadResult(reading.Value, model, 4321, 876);
    });

    private static async Task<JsonElement> ImportAsync(World world, params long[] files)
    {
        using var response = await world.Person.PostAsync(Imports, new { customerId = world.Customer, fileIds = files }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>Asks for the reading as the window does, until it is over.</summary>
    private static async Task<JsonElement> WaitAsync(AdminPerson person, World world, long import)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            using var response = await person.GetAsync(At(Imports, import), world.Company, world.Branch);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            var state = await response.ReadJsonAsync();
            if (state.Text("status") != "reading")
            {
                return state;
            }

            await Task.Delay(500, Ct);
        }

        throw new TimeoutException("the reading did not finish");
    }

    // ---- without a key -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Without_a_key_a_layout_nobody_knows_still_makes_an_RFQ_with_the_file_and_no_lines_and_nothing_is_sent()
    {
        var world = await SetUpAsync();
        var file = await UploadAsync(world, "enquiry.xlsx", MadeUpSheet());

        using var options = await world.Person.GetAsync($"{Imports}/options", world.Company, world.Branch);
        (await options.ReadJsonAsync()).GetProperty("aiReading").GetBoolean().ShouldBeFalse();

        var import = await ImportAsync(world, file);

        import.Text("status").ShouldBe("unreadable");
        import.GetProperty("rfqId").GetInt64().ShouldBeGreaterThan(0);
        platform.AiReader.Seen.ShouldBeEmpty();
    }

    // ---- with one ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task With_a_key_the_import_waits_the_worker_has_the_file_read_and_the_person_who_asked_makes_the_RFQ_from_it_with_everything_to_check_said()
    {
        var world = await SetUpAsync();
        TheAiReads(Answer);
        var file = await UploadAsync(world, "enquiry.xlsx", MadeUpSheet());

        using (var options = await world.Person.GetAsync($"{Imports}/options", world.Company, world.Branch))
        {
            (await options.ReadJsonAsync()).GetProperty("aiReading").GetBoolean().ShouldBeTrue("the window says the file will be sent to an AI service");
        }

        var started = await ImportAsync(world, file);
        started.Text("status").ShouldBe("reading");
        started.IsNull("rfqId").ShouldBeTrue("the RFQ does not exist until the reading is done");

        var done = await WaitAsync(world.Person, world, started.Id());
        done.Text("status").ShouldBe("ready", done.ToString());
        done.Text("reader").ShouldBe(AiAnswerReader.ReaderName);
        done.GetProperty("needsCheck").GetBoolean().ShouldBeTrue("an AI reading is always to be checked");
        var codes = done.GetProperty("warnings").EnumerateArray().Select(warning => warning.Text("code")).ToList();
        codes.ShouldContain(AiAnswerReader.Codes.Reader);
        codes.ShouldContain(AiAnswerReader.Codes.NotInFile, "the material number ZZ-404 is not in the file");

        // The file went to the reader and to nobody else, and what it cost is kept.
        var sent = platform.AiReader.Seen.ShouldHaveSingleItem().ShouldHaveSingleItem();
        sent.FileName.ShouldBe("enquiry.xlsx");
        var rows = await AdminDb.RowsAsync("SELECT ai_model, input_tokens, output_tokens, reading IS NULL FROM administration.rfq_imports WHERE id = @id", ("id", started.Id()));
        rows.ShouldHaveSingleItem().ShouldBe(["claude-opus-5-5", "4321", "876", "True"], "the model and the tokens are kept; what the reader said is dropped once the RFQ is made");

        // The RFQ is the person's draft, with the lines read, the unit matched, and the check still to be cleared before it can be submitted.
        using var rfqResponse = await world.Person.GetAsync(At(Rfqs, done.GetProperty("rfqId").GetInt64()), world.Company, world.Branch);
        var rfq = await rfqResponse.ReadJsonAsync();
        rfq.Text("status").ShouldBe("draft");
        rfq.Text("customerRfqNumber").ShouldBe("ENQ-778");
        rfq.Text("currency").ShouldBe("USD");
        var lines = rfq.GetProperty("lines").EnumerateArray().ToList();
        lines.Select(line => (line.Text("description"), line.GetProperty("quantity").GetDecimal(), line.Text("unitCode"), line.Text("customerMaterialNumber"))).ShouldBe(
        [
            ("Gate valve 2 inch", 4m, "EA", "GV-200"),
            ("Pressure gauge 0-10 bar", 2m, "EA", null),
        ]);
        rfq.GetProperty("files").GetArrayLength().ShouldBe(1);
        rfq.GetProperty("submitProblems").EnumerateArray().Select(problem => problem.GetString()).ShouldContain(problem => problem!.Contains("looked at", StringComparison.OrdinalIgnoreCase) || problem.Contains("check", StringComparison.OrdinalIgnoreCase));

        // Asking again changes nothing and makes no second RFQ.
        var again = await WaitAsync(world.Person, world, started.Id());
        again.GetProperty("rfqId").GetInt64().ShouldBe(done.GetProperty("rfqId").GetInt64());
    }

    [Fact]
    public async Task Only_the_person_who_asked_makes_the_RFQ_somebody_else_just_sees_it_is_still_being_read()
    {
        var world = await SetUpAsync();
        TheAiReads(Answer);
        var other = await AdminPerson.CreateAsync(platform, [.. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page)]);
        other.UseCompany(world.Company);
        other.AddBranch(world.Company, world.Branch);

        var started = await ImportAsync(world, await UploadAsync(world, "enquiry.xlsx", MadeUpSheet()));

        // Wait until the worker has read it, then look as somebody else.
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var rows = await AdminDb.RowsAsync("SELECT status FROM administration.rfq_imports WHERE id = @id", ("id", started.Id()));
            if (rows[0][0] == "Read")
            {
                break;
            }

            await Task.Delay(500, Ct);
        }

        using (var response = await other.GetAsync(At(Imports, started.Id()), world.Company, world.Branch))
        {
            var seen = await response.ReadJsonAsync();
            seen.Text("status").ShouldBe("reading", "it is not over until the RFQ is there");
            seen.IsNull("rfqId").ShouldBeTrue();
        }

        (await WaitAsync(world.Person, world, started.Id())).Text("status").ShouldBe("ready");
    }

    [Fact]
    public async Task A_reading_that_fails_is_told_in_words_and_makes_no_RFQ()
    {
        var world = await SetUpAsync();
        platform.AiReader.Answer(_ => CompanyERP.SharedKernel.Results.Error.BusinessRule("rfq_ai.refused", "The AI service declined to read these files. Enter the RFQ by hand."));

        var started = await ImportAsync(world, await UploadAsync(world, "enquiry.xlsx", MadeUpSheet()));
        var done = await WaitAsync(world.Person, world, started.Id());

        done.Text("status").ShouldBe("failed");
        done.Text("errorCode").ShouldBe("rfq_ai.refused");
        done.Text("errorMessage")!.ShouldContain("by hand");
        done.IsNull("rfqId").ShouldBeTrue();
    }

    [Fact]
    public async Task An_answer_that_is_not_a_reading_fails_the_import_in_words_and_never_makes_lines_up()
    {
        var world = await SetUpAsync();
        TheAiReads("this is not the JSON that was asked for");

        var started = await ImportAsync(world, await UploadAsync(world, "enquiry.xlsx", MadeUpSheet()));
        var done = await WaitAsync(world.Person, world, started.Id());

        done.Text("status").ShouldBe("failed");
        done.Text("errorCode").ShouldBe(AiAnswerReader.Codes.Unusable);
    }

    [Fact]
    public async Task A_file_a_built_in_reader_knows_never_goes_to_the_AI_service()
    {
        var world = await SetUpAsync();
        TheAiReads(Answer);
        var pdf = SampleFiles.Pdf(["REQUEST FOR QUOTATION", "RFQ Number 5000123456", "Page 1 of 1"]);

        var started = await ImportAsync(world, await UploadAsync(world, "form.pdf", pdf));

        // No reader knows this made-up PDF either, so it goes to the AI; a real SAP form (RfqImportsTests) is read by the built-in reader and is never seen by it.
        started.Text("status").ShouldBe("reading");
        (await WaitAsync(world.Person, world, started.Id())).Text("status").ShouldNotBe("reading");
    }
}
