using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The bid of an RFQ (docs/adr/0059) through real HTTP, on the real database: the answers of the Technical details and Bidder ICV tabs and their fixed documents, and the principal's part, which has a right
/// of its own. They are open to change in every status of a live RFQ, each against a version of its own, and a principal's document is never told of by the name it was uploaded with nor reachable
/// through the customer's files.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class RfqBidTests(PlatformFixture platform)
{
    private const string Rfqs = "/api/v1/operations/rfqs";
    private const string BidFiles = "/api/v1/operations/rfq-bid-files";
    private const string CustomerFiles = "/api/v1/operations/rfq-files";
    private const string Customers = "/api/v1/operations/customers";
    private const string Types = "/api/v1/operations/document-types";

    private static readonly byte[] Pdf = "%PDF-1.4\n1 0 obj << >> endobj\ntrailer << >>\n%%EOF\n"u8.ToArray();

    /// <summary>16 x 8 pixels.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAABbElEQVR42gXBAasIQRAA4Cml1BPrRRHRKI7juHaz2WytdlqtjuMYiohoicirpxFRREQREUVEFBFRREQREaWU8nN8H0AFk2uY1cDCFoyB1RbWO9juYX+AoxHOJLiS4U4HT3p4M8AXBphQqam1mtOoxa2yRpFVG53a6dXBoI5FdS6pa1nd69SzXr0b1DdWMLHC0RrnNbi0RWdwjcXNDnd7PBzwRMQLCW9kfNDhix4/DPiDESZVekat5zd6eau90Wut3ur0Xq/Hgj4V9aWkb2X9qNOvev1p0L9Yw0hFM2ta0JBuKRhaZ2mbo32exgOdjnQ50e1Mjzt63dPngX4zwZSKZ9e8qOEVLUfDGyzvcHzAswQ+G/lq4ruZn3b8tuevA/9hhmlVmVuXJU1Z2ZZkyiZbdrlyyJfjoZyP5Xoq93N53pX3ffk+lL9cYHolWMuyRla1ko1ssbLHyREvJ4NcjHIzycMsLzv52MvPQf6x/AcfvHMBqWZOUgAAAABJRU5ErkJggg==");

    private static byte[] Zip(params (string Name, byte[] Content)[] files)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static byte[] Xlsx() => Zip(("[Content_Types].xml", "<x/>"u8.ToArray()), ("xl/workbook.xml", "<x/>"u8.ToArray()));

    /// <summary>What macOS keeps of a file's attributes in an archive it makes: an AppleDouble header and one part (the Finder's 32 bytes), all within the file.</summary>
    private static byte[] AppleDouble()
    {
        var bytes = new byte[26 + 12 + 32];
        byte[] magicAndVersion = [0x00, 0x05, 0x16, 0x07, 0x00, 0x02, 0x00, 0x00];
        magicAndVersion.CopyTo(bytes, 0);
        bytes[25] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(26), 9);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(30), 38);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(34), 32);
        return bytes;
    }

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] RfqRights() =>
    [
        .. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page),
        PermissionCodes.Operations.Activity.Rfqs.Rfq.Send,
        PermissionCodes.Operations.Activity.Rfqs.Rfq.Export,
        PermissionCodes.Operations.Activity.Rfqs.Rfq.Print,
    ];

    private static readonly string[] PrincipalRights =
    [
        PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.View,
        PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.Edit,
    ];

    private static string[] Keeper() =>
    [
        .. RfqRights(),
        .. PrincipalRights,
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Records(PermissionCodes.Operations.Basic.DocumentTypes.DocumentType.Page),
    ];

    private sealed record World(AdminPerson Person, long Company, long First, long Second, long Customer);

    private async Task<World> SetUpAsync()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var first = (await person.MakeBranchAsync(company)).Id();
        var second = (await person.MakeBranchAsync(company)).Id();
        var world = new World(person, company, first, second, 0);
        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas" });
        return world with { Customer = customer.Id() };
    }

    /// <summary>A person who may do what the rights say and nothing else, working in the company's branches.</summary>
    private async Task<AdminPerson> PersonAsync(World world, params string[] permissions)
    {
        var person = await AdminPerson.CreateAsync(platform, permissions);
        person.UseCompany(world.Company);
        person.AddBranch(world.Company, world.First);
        person.AddBranch(world.Company, world.Second);
        return person;
    }

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static async Task<JsonElement> CreateAsync(World world, string url, object body)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static Task<JsonElement> CreateRfqAsync(World world) => CreateAsync(world, Rfqs, new { customerId = world.Customer });

    private static async Task<JsonElement> GetRfqAsync(World world, long id, bool includeDeleted = false)
    {
        using var response = await world.Person.GetAsync(includeDeleted ? $"{At(Rfqs, id)}?includeDeleted=true" : At(Rfqs, id), world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static Task SetStatusAsync(long id, string status) =>
        AdminDb.ExecuteAsync("UPDATE administration.rfqs SET status = @status WHERE id = @id", ("status", status), ("id", id));

    private static JsonElement BidOf(JsonElement rfq) => rfq.GetProperty("bid");

    private static List<JsonElement> Rows(JsonElement record, string list) => [.. record.GetProperty(list).EnumerateArray()];

    private static bool Nothing(JsonElement record, string name) => !record.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null;

    /// <summary>What a save of the bid sends: the version and whatever answers and documents the test names. An answer left out is no answer.</summary>
    private static Dictionary<string, object?> BidBody(uint version, params (string Key, object? Value)[] more)
    {
        var body = new Dictionary<string, object?> { ["version"] = version };
        foreach (var (key, value) in more)
        {
            body[key] = value;
        }

        return body;
    }

    private static async Task<JsonElement> SaveBidAsync(World world, long rfqId, object body, AdminPerson? person = null)
    {
        using var response = await (person ?? world.Person).PutAsync($"{At(Rfqs, rfqId)}/bid", body, world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> RefusedBidAsync(World world, long rfqId, object body, HttpStatusCode status, string? code, AdminPerson? person = null)
    {
        using var response = await (person ?? world.Person).PutAsync($"{At(Rfqs, rfqId)}/bid", body, world.Company, world.First);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> SavePrincipalAsync(World world, long rfqId, object body)
    {
        using var response = await world.Person.PutAsync($"{At(Rfqs, rfqId)}/principal", body, world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> RefusedPrincipalAsync(World world, long rfqId, object body, HttpStatusCode status, string? code, AdminPerson? person = null)
    {
        using var response = await (person ?? world.Person).PutAsync($"{At(Rfqs, rfqId)}/principal", body, world.Company, world.First);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> GetPrincipalAsync(World world, long rfqId)
    {
        using var response = await world.Person.GetAsync($"{At(Rfqs, rfqId)}/principal", world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private async Task<HttpResponseMessage> UploadRawAsync(AdminPerson person, World world, string url, string? kind, string name, byte[] content)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", person.Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(ErpHeaders.BranchId, world.First.ToString(CultureInfo.InvariantCulture));
        var form = new MultipartFormDataContent { { new ByteArrayContent(content), "file", name } };
        if (kind is not null)
        {
            form.Add(new StringContent(kind), "kind");
        }

        request.Content = form;
        return await client.SendAsync(request, Ct);
    }

    private async Task<JsonElement> UploadAsync(World world, string kind, string name, byte[] content, AdminPerson? person = null)
    {
        using var response = await UploadRawAsync(person ?? world.Person, world, BidFiles, kind, name, content);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private async Task<JsonElement> RefusedUploadAsync(World world, string? kind, string name, byte[] content, HttpStatusCode status, string code, AdminPerson? person = null)
    {
        using var response = await UploadRawAsync(person ?? world.Person, world, BidFiles, kind, name, content);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<long> TypeAsync(World world, string? name = null) =>
        (await CreateAsync(world, Types, new { name = name ?? AdminNames.Name("Type") })).Id();

    // ---- the answers --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_RFQ_has_an_empty_bid_and_the_answers_are_kept_whole_in_every_status_while_the_RFQ_itself_stays_locked()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        var empty = BidOf(rfq);
        empty.Version().ShouldBe(0u);
        empty.Flag("isChangeable").ShouldBeTrue();
        foreach (var answer in new[]
                 {
                     "biddingAs", "specialInstructions", "hasTechnicalDeviation", "bidValidityDays", "bidderIcvType", "bidderIcvScore", "icvCertificateExpiry", "isLocalManufacturer", "prequalification",
                     "localSourcing",
                 })
        {
            Nothing(empty, answer).ShouldBeTrue(answer);
        }

        Rows(empty, "documents").ShouldBeEmpty();

        var saved = await SaveBidAsync(world, rfq.Id(), BidBody(
            0,
            ("biddingAs", "direct"),
            ("specialInstructions", "  Deliver in two lots  "),
            ("hasTechnicalDeviation", false),
            ("bidValidityDays", 30),
            ("bidderIcvType", "goods_manufacturer"),
            ("bidderIcvScore", 70.3m),
            ("icvCertificateExpiry", "2027-06-30"),
            ("isLocalManufacturer", true),
            ("prequalification", "partial"),
            ("localSourcing", "no")));
        saved.Version().ShouldBeGreaterThan(0u);
        saved.Text("biddingAs").ShouldBe("direct");
        saved.Text("specialInstructions").ShouldBe("Deliver in two lots");
        saved.GetProperty("hasTechnicalDeviation").GetBoolean().ShouldBeFalse();
        saved.GetProperty("bidValidityDays").GetInt32().ShouldBe(30);
        saved.Text("bidderIcvType").ShouldBe("goods_manufacturer");
        saved.GetProperty("bidderIcvScore").GetDecimal().ShouldBe(70.3m);
        saved.Text("icvCertificateExpiry").ShouldBe("2027-06-30");
        saved.GetProperty("isLocalManufacturer").GetBoolean().ShouldBeTrue();
        saved.Text("prequalification").ShouldBe("partial");
        saved.Text("localSourcing").ShouldBe("no");

        // What the RFQ's own detail says is the same.
        (await GetRfqAsync(world, rfq.Id())).GetProperty("bid").ShouldBeTheSameRecordAs(saved);

        // The answers are the whole part: one that is left out is no answer, and clears the one there was.
        var cleared = await SaveBidAsync(world, rfq.Id(), BidBody(saved.Version(), ("bidValidityDays", 45)));
        cleared.GetProperty("bidValidityDays").GetInt32().ShouldBe(45);
        foreach (var answer in new[] { "biddingAs", "specialInstructions", "hasTechnicalDeviation", "bidderIcvType", "bidderIcvScore", "icvCertificateExpiry", "isLocalManufacturer", "prequalification", "localSourcing" })
        {
            Nothing(cleared, answer).ShouldBeTrue(answer);
        }

        // In every status of a live RFQ: the bid goes on being kept while the RFQ itself cannot be changed any more.
        var version = cleared.Version();
        var days = 50;
        foreach (var status in new[] { "Submitted", "Approved", "Sent", "Returned" })
        {
            await SetStatusAsync(rfq.Id(), status);
            var locked = await GetRfqAsync(world, rfq.Id());
            var changed = await SaveBidAsync(world, rfq.Id(), BidBody(version, ("bidValidityDays", ++days)));
            changed.GetProperty("bidValidityDays").GetInt32().ShouldBe(days, status);
            version = changed.Version();

            if (status != "Returned")
            {
                using var refused = await world.Person.PutAsync(At(Rfqs, rfq.Id()), new { customerId = world.Customer, title = "No", version = locked.Version() }, world.Company, world.First);
                await refused.ProblemAsync(HttpStatusCode.Conflict, "rfq.not_changeable");
            }
        }
    }

    [Fact]
    public async Task An_answer_that_is_not_acceptable_is_refused_and_names_its_field()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        var cases = new (string Field, object? Value)[]
        {
            ("biddingAs", "both"),
            ("bidValidityDays", 0),
            ("bidValidityDays", 1000),
            ("specialInstructions", new string('x', 2001)),
            ("bidderIcvType", "reseller"),
            ("bidderIcvScore", 100.01m),
            ("bidderIcvScore", -1m),
            ("bidderIcvScore", 70.123m),
            ("prequalification", "maybe"),
            ("localSourcing", "most"),
        };
        foreach (var (field, value) in cases)
        {
            var problem = await RefusedBidAsync(world, rfq.Id(), BidBody(0, (field, value)), HttpStatusCode.BadRequest, "validation_failed");
            problem.FieldErrors(field).ShouldNotBeEmpty($"{field} = {value}");
        }

        var noVersion = await RefusedBidAsync(world, rfq.Id(), new { bidValidityDays = 5 }, HttpStatusCode.BadRequest, "validation_failed");
        noVersion.FieldErrors("version").ShouldNotBeEmpty();

        // The limits themselves are acceptable, and a blank word is no answer.
        var edges = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("bidValidityDays", 999), ("bidderIcvScore", 0m), ("specialInstructions", new string('x', 2000)), ("biddingAs", "")));
        edges.GetProperty("bidValidityDays").GetInt32().ShouldBe(999);
        edges.GetProperty("bidderIcvScore").GetDecimal().ShouldBe(0m);
        Nothing(edges, "biddingAs").ShouldBeTrue();
    }

    // ---- versions -----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_bid_has_a_version_of_its_own_so_that_it_and_the_RFQ_never_make_each_other_out_of_date()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        var first = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("bidValidityDays", 10)));

        // A second save from the version the first one started at is out of date; from the version it left, it is not.
        await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("bidValidityDays", 11)), HttpStatusCode.Conflict, "conflict.stale_record");
        var second = await SaveBidAsync(world, rfq.Id(), BidBody(first.Version(), ("bidValidityDays", 12)));
        second.Version().ShouldNotBe(first.Version());
        await RefusedBidAsync(world, rfq.Id(), BidBody(first.Version(), ("bidValidityDays", 13)), HttpStatusCode.Conflict, "conflict.stale_record");

        // Saving the bid does not move the RFQ's own version: a window that holds the RFQ, or its suppliers' plan, stays current.
        var afterBid = await GetRfqAsync(world, rfq.Id());
        afterBid.Version().ShouldBe(rfq.Version());

        // And saving the RFQ does not move the bid's.
        using var titled = await world.Person.PutAsync(At(Rfqs, rfq.Id()), new { customerId = world.Customer, title = "Retitled", version = rfq.Version() }, world.Company, world.First);
        titled.StatusCode.ShouldBe(HttpStatusCode.OK, await titled.Content.ReadAsStringAsync(Ct));
        var afterTitle = await GetRfqAsync(world, rfq.Id());
        BidOf(afterTitle).Version().ShouldBe(second.Version());
        var third = await SaveBidAsync(world, rfq.Id(), BidBody(second.Version(), ("bidValidityDays", 14)));
        third.GetProperty("bidValidityDays").GetInt32().ShouldBe(14);
    }

    [Fact]
    public async Task Two_first_saves_of_a_bid_at_once_let_one_in_and_tell_the_other_it_is_out_of_date()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        var statuses = await Task.WhenAll(Enumerable.Range(1, 2).Select(async number =>
        {
            using var response = await world.Person.PutAsync($"{At(Rfqs, rfq.Id())}/bid", BidBody(0, ("bidValidityDays", number)), world.Company, world.First);
            return response.StatusCode;
        }));

        statuses.Order().ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict]);
    }

    [Fact]
    public async Task Two_first_saves_of_the_principals_part_at_once_let_one_in_and_tell_the_other_it_is_out_of_date()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        var statuses = await Task.WhenAll(Enumerable.Range(1, 2).Select(async number =>
        {
            using var response = await world.Person.PutAsync($"{At(Rfqs, rfq.Id())}/principal", new { version = 0, icvScore = number }, world.Company, world.First);
            return response.StatusCode;
        }));

        statuses.Order().ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict]);
    }

    [Fact]
    public async Task A_mistake_in_what_is_sent_is_refused_as_one_and_never_fails_the_save()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        // A list that has nothing where a document should be, and the one character a text column cannot keep.
        await RefusedPrincipalAsync(world, rfq.Id(), new { version = 0, documents = new object?[] { null } }, HttpStatusCode.BadRequest, "validation_failed");
        (await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("specialInstructions", "line one\0line two")), HttpStatusCode.BadRequest, "validation_failed"))
            .FieldErrors("specialInstructions").ShouldNotBeEmpty();

        // Nothing of either was kept, and the text without the character is fine.
        BidOf(await GetRfqAsync(world, rfq.Id())).Version().ShouldBe(0u);
        (await SaveBidAsync(world, rfq.Id(), BidBody(0, ("specialInstructions", "line one\nline two")))).Text("specialInstructions").ShouldBe("line one\nline two");
    }

    // ---- the fixed documents --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_fixed_documents_are_named_by_what_they_are_one_for_each_entry_and_are_read_back_only_as_downloads()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        var poa = await UploadAsync(world, "power_of_attorney", "poa.png", Png);
        var tech = await UploadAsync(world, "technical_bid", "Tech Bid.pdf", Pdf);
        tech.Text("kind").ShouldBe("technical_bid");
        tech.Text("fileName").ShouldBe("Tech Bid.pdf");
        tech.Text("contentType").ShouldBe("application/pdf");
        tech.GetProperty("size").GetInt64().ShouldBe(Pdf.Length);

        // Named in any order, they come back in the order of the customer's sheet.
        var saved = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("documentIds", new[] { poa.Id(), tech.Id() })));
        Rows(saved, "documents").Select(document => document.Text("kind")).ShouldBe(["technical_bid", "power_of_attorney"]);
        Rows(saved, "documents").Select(document => document.Text("fileName")).ShouldBe(["Tech Bid.pdf", "poa.png"]);

        using var downloaded = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/bid-documents/{tech.Id()}/file", world.Company, world.First);
        downloaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await downloaded.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Pdf);
        downloaded.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        downloaded.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        downloaded.Content.Headers.ContentDisposition.ToString().ShouldContain("Tech Bid.pdf");
        downloaded.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        downloaded.Headers.CacheControl!.NoStore.ShouldBeTrue();

        // A document is read through its own RFQ only.
        var other = await CreateRfqAsync(world);
        using var elsewhere = await world.Person.GetAsync($"{At(Rfqs, other.Id())}/bid-documents/{tech.Id()}/file", world.Company, world.First);
        await elsewhere.ProblemAsync(HttpStatusCode.NotFound, "rfq_bid_file.not_found");

        // Another one of the same entry replaces it; the one it replaces is gone.
        var newer = await UploadAsync(world, "technical_bid", "Tech Bid v2.pdf", Pdf);
        var replaced = await SaveBidAsync(world, rfq.Id(), BidBody(saved.Version(), ("documentIds", new[] { newer.Id(), poa.Id() })));
        Rows(replaced, "documents").Select(document => document.Id()).ShouldBe([newer.Id(), poa.Id()]);
        using var gone = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/bid-documents/{tech.Id()}/file", world.Company, world.First);
        await gone.ProblemAsync(HttpStatusCode.NotFound, "rfq_bid_file.not_found");

        // Two for one entry, or one named twice, is refused.
        var another = await UploadAsync(world, "technical_bid", "Another.pdf", Pdf);
        (await RefusedBidAsync(world, rfq.Id(), BidBody(replaced.Version(), ("documentIds", new[] { newer.Id(), another.Id() })), HttpStatusCode.BadRequest, "rfq_bid.kind_repeated"))
            .FieldErrors("documentIds").ShouldNotBeEmpty();
        await RefusedBidAsync(world, rfq.Id(), BidBody(replaced.Version(), ("documentIds", new[] { poa.Id(), poa.Id() })), HttpStatusCode.BadRequest, "rfq_bid.kind_repeated");

        // No list leaves them as they are; an empty one takes them all away.
        var untouched = await SaveBidAsync(world, rfq.Id(), BidBody(replaced.Version(), ("bidValidityDays", 20)));
        Rows(untouched, "documents").Select(document => document.Id()).ShouldBe([newer.Id(), poa.Id()]);
        var cleared = await SaveBidAsync(world, rfq.Id(), BidBody(untouched.Version(), ("documentIds", Array.Empty<long>())));
        Rows(cleared, "documents").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_document_is_called_by_what_its_bytes_are_whatever_it_was_uploaded_as()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var quotation = await TypeAsync(world, "Principal Quotation");

        // A PDF that was called something else is a .pdf, in the list and in the download; a name that suits what the file is stays as it is.
        var poa = await UploadAsync(world, "power_of_attorney", "Power of attorney.hta", Pdf);
        poa.Text("fileName").ShouldBe("Power of attorney.pdf");
        (await UploadAsync(world, "catalogue", "datasheet", Png)).Text("fileName").ShouldBe("datasheet.png");
        (await UploadAsync(world, "technical_bid", "Tech Bid.PDF", Pdf)).Text("fileName").ShouldBe("Tech Bid.PDF");

        // A principal's document is "document" and the extension of what it is, and is sent under the RFQ's number and its type with that extension.
        var principal = await UploadAsync(world, "principal", "quote.bat", Pdf);
        principal.Text("fileName").ShouldBe("document.pdf");
        await SaveBidAsync(world, rfq.Id(), BidBody(0, ("documentIds", new[] { poa.Id() })));
        await SavePrincipalAsync(world, rfq.Id(), new { version = 0, documents = new[] { new { id = principal.Id(), documentTypeId = quotation } } });

        using var asPrincipal = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/principal/documents/{principal.Id()}/file", world.Company, world.First);
        asPrincipal.Content.Headers.ContentDisposition!.ToString().ShouldContain($"{rfq.Text("number")} Principal Quotation.pdf");
        using var asFixed = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/bid-documents/{poa.Id()}/file", world.Company, world.First);
        asFixed.Content.Headers.ContentDisposition!.ToString().ShouldContain("Power of attorney.pdf");
    }

    [Fact]
    public async Task A_document_may_be_named_only_by_the_RFQ_that_has_it_or_by_the_person_who_just_uploaded_it()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var other = await CreateRfqAsync(world);
        var colleague = await PersonAsync(world, RfqRights());

        // Somebody else's fresh upload is not the keeper's to name; their own is.
        var theirs = await UploadAsync(world, "catalogue", "theirs.pdf", Pdf, colleague);
        (await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("documentIds", new[] { theirs.Id() })), HttpStatusCode.BadRequest, "rfq_bid.file_unavailable"))
            .FieldErrors("documentIds").ShouldNotBeEmpty();
        var made = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("documentIds", new[] { (await UploadAsync(world, "catalogue", "mine.pdf", Pdf)).Id() })));
        var mine = made.GetProperty("documents").EnumerateArray().Single().Id();

        // The same goes for a principal's document: a colleague's fresh upload of it is not the keeper's to name.
        var colleagueWithPrincipal = await PersonAsync(world, [.. RfqRights(), .. PrincipalRights]);
        var theirPrincipal = await UploadAsync(world, "principal", "theirs.pdf", Pdf, colleagueWithPrincipal);
        await RefusedPrincipalAsync(
            world,
            rfq.Id(),
            new { version = 0, documents = new[] { new { id = theirPrincipal.Id(), documentTypeId = await TypeAsync(world) } } },
            HttpStatusCode.BadRequest,
            "rfq_bid.file_unavailable");

        // What another RFQ has is not to be named either, nor a document that does not exist.
        await RefusedBidAsync(world, other.Id(), BidBody(0, ("documentIds", new[] { mine })), HttpStatusCode.BadRequest, "rfq_bid.file_unavailable");
        await RefusedBidAsync(world, other.Id(), BidBody(0, ("documentIds", new[] { 987654321L })), HttpStatusCode.BadRequest, "rfq_bid.file_unavailable");

        // What is said about the kind is judged when the file is uploaded: it has to be one of the entries.
        (await RefusedUploadAsync(world, "passport", "x.pdf", Pdf, HttpStatusCode.BadRequest, "rfq_bid_file.unknown_kind")).FieldErrors("kind").ShouldNotBeEmpty();
        await RefusedUploadAsync(world, null, "x.pdf", Pdf, HttpStatusCode.BadRequest, "rfq_bid_file.unknown_kind");

        // Somebody who may not add or change RFQs may not give them documents.
        var viewer = await PersonAsync(world, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        await RefusedUploadAsync(world, "catalogue", "x.pdf", Pdf, HttpStatusCode.Forbidden, "auth.permission_denied", viewer);
        await RefusedBidAsync(world, rfq.Id(), BidBody(made.Version(), ("bidValidityDays", 3)), HttpStatusCode.Forbidden, "auth.permission_denied", viewer);
    }

    [Fact]
    public async Task An_upload_that_no_save_names_is_thrown_away_after_a_day_and_one_that_was_named_stays()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        var named = await UploadAsync(world, "technical_bid", "named.pdf", Pdf);
        var saved = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("documentIds", new[] { named.Id() })));
        var forgotten = await UploadAsync(world, "catalogue", "forgotten.pdf", Pdf);

        // A day and an hour later, the next upload clears what nobody named; what a save named is not touched, however old.
        await AdminDb.ExecuteAsync(
            "UPDATE administration.rfq_bid_documents SET created_at = now() - interval '25 hours' WHERE id = ANY(@ids)",
            ("ids", new[] { named.Id(), forgotten.Id() }));
        await UploadAsync(world, "catalogue", "next.pdf", Pdf);

        var rows = await AdminDb.RowsAsync(
            "SELECT id, is_deleted FROM administration.rfq_bid_documents WHERE id = ANY(@ids) ORDER BY id",
            ("ids", new[] { named.Id(), forgotten.Id() }));
        rows.Select(row => (row[0], row[1].ToLowerInvariant())).ShouldBe(
            [(named.Id().ToString(CultureInfo.InvariantCulture), "false"), (forgotten.Id().ToString(CultureInfo.InvariantCulture), "true")]);

        await RefusedBidAsync(world, rfq.Id(), BidBody(saved.Version(), ("documentIds", new[] { named.Id(), forgotten.Id() })), HttpStatusCode.BadRequest, "rfq_bid.file_unavailable");
        using var stillThere = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/bid-documents/{named.Id()}/file", world.Company, world.First);
        stillThere.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- the principal --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_principals_part_keeps_its_answers_and_documents_in_order_and_tells_of_a_document_only_by_its_type()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var quotation = await TypeAsync(world, "Principal Quotation");
        var breakdown = await TypeAsync(world, "Price Breakdown");

        var empty = await GetPrincipalAsync(world, rfq.Id());
        empty.Version().ShouldBe(0u);
        Rows(empty, "documents").ShouldBeEmpty();

        var first = await UploadAsync(world, "principal", "Acme Corp Quotation.pdf", Pdf);
        var second = await UploadAsync(world, "principal", "Acme Corp prices.xlsx", Xlsx());

        // What the upload answers with carries no name of the supplier: the document is kept as "document" and its extension.
        first.Text("fileName").ShouldBe("document.pdf");
        second.Text("fileName").ShouldBe("document.xlsx");

        var saved = await SavePrincipalAsync(world, rfq.Id(), new
        {
            version = 0,
            icvType = "service_provider",
            structure = "joint_venture",
            icvScore = 55.5m,
            documents = new[] { new { id = first.Id(), documentTypeId = quotation }, new { id = second.Id(), documentTypeId = breakdown } },
        });
        saved.Text("icvType").ShouldBe("service_provider");
        saved.Text("structure").ShouldBe("joint_venture");
        saved.GetProperty("icvScore").GetDecimal().ShouldBe(55.5m);
        var documents = Rows(saved, "documents");
        documents.Select(document => document.Id()).ShouldBe([first.Id(), second.Id()]);
        documents.Select(document => document.Text("documentType")).ShouldBe(["Principal Quotation", "Price Breakdown"]);
        documents.Select(document => document.Text("contentType")).ShouldBe(["application/pdf", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"]);
        documents.All(document => !document.TryGetProperty("fileName", out _)).ShouldBeTrue("a principal's document has no file name");
        saved.GetRawText().ShouldNotContain("Acme");

        (await GetPrincipalAsync(world, rfq.Id())).ShouldBeTheSameRecordAs(saved);

        // The RFQ's own detail has nothing of it.
        var detail = await GetRfqAsync(world, rfq.Id());
        Rows(BidOf(detail), "documents").ShouldBeEmpty();
        detail.GetRawText().ShouldNotContain("document.pdf");
        detail.GetRawText().ShouldNotContain("Acme");

        // It is sent under the RFQ's number and the document's type, never under the name it came with.
        using var downloaded = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/principal/documents/{first.Id()}/file", world.Company, world.First);
        downloaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await downloaded.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Pdf);
        downloaded.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        var disposition = downloaded.Content.Headers.ContentDisposition.ToString();
        disposition.ShouldContain(rfq.Text("number")!);
        disposition.ShouldContain("Principal Quotation");
        disposition.ShouldNotContain("Acme");
        downloaded.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);

        // They are a whole list, in order: reordered, then one taken away; no list leaves them as they are.
        var reordered = await SavePrincipalAsync(world, rfq.Id(), new
        {
            version = saved.Version(),
            icvType = "service_provider",
            structure = "joint_venture",
            icvScore = 55.5m,
            documents = new[] { new { id = second.Id(), documentTypeId = breakdown }, new { id = first.Id(), documentTypeId = quotation } },
        });
        Rows(reordered, "documents").Select(document => document.Id()).ShouldBe([second.Id(), first.Id()]);
        var kept = await SavePrincipalAsync(world, rfq.Id(), new { version = reordered.Version(), icvType = "goods_manufacturer" });
        Rows(kept, "documents").Select(document => document.Id()).ShouldBe([second.Id(), first.Id()]);
        Nothing(kept, "icvScore").ShouldBeTrue();
        var fewer = await SavePrincipalAsync(world, rfq.Id(), new { version = kept.Version(), documents = new[] { new { id = first.Id(), documentTypeId = quotation } } });
        Rows(fewer, "documents").Select(document => document.Id()).ShouldBe([first.Id()]);
        using var removed = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/principal/documents/{second.Id()}/file", world.Company, world.First);
        await removed.ProblemAsync(HttpStatusCode.NotFound, "rfq_bid_file.not_found");

        // The version is the part's own.
        await RefusedPrincipalAsync(world, rfq.Id(), new { version = kept.Version(), icvType = "service_provider" }, HttpStatusCode.Conflict, "conflict.stale_record");
    }

    [Fact]
    public async Task A_principals_document_is_never_reachable_through_the_customers_files_the_fixed_documents_or_an_import()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var quotation = await TypeAsync(world);
        var principal = await UploadAsync(world, "principal", "quote.pdf", Pdf);
        var saved = await SavePrincipalAsync(world, rfq.Id(), new { version = 0, documents = new[] { new { id = principal.Id(), documentTypeId = quotation } } });

        // The customer's files have their own table: the document is not found there, whoever asks.
        using var asCustomerFile = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/files/{principal.Id()}", world.Company, world.First);
        await asCustomerFile.ProblemAsync(HttpStatusCode.NotFound, "rfq_file.not_found");
        using var asFixed = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/bid-documents/{principal.Id()}/file", world.Company, world.First);
        await asFixed.ProblemAsync(HttpStatusCode.NotFound, "rfq_bid_file.not_found");

        // It cannot be named as a customer's file, as a fixed document, or by an import.
        using var asFileId = await world.Person.PutAsync(At(Rfqs, rfq.Id()), new { customerId = world.Customer, version = rfq.Version(), fileIds = new[] { principal.Id() } }, world.Company, world.First);
        await asFileId.ProblemAsync(HttpStatusCode.BadRequest, "rfq.file_unavailable");
        await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("documentIds", new[] { principal.Id() })), HttpStatusCode.BadRequest, "rfq_bid.file_unavailable");
        using var imported = await world.Person.PostAsync("/api/v1/operations/rfq-imports", new { customerId = world.Customer, fileIds = new[] { principal.Id() } }, world.Company, world.First);
        await imported.ProblemAsync(HttpStatusCode.BadRequest, "rfq.file_unavailable");

        // And a fixed document cannot be put among the principal's documents.
        var tech = await UploadAsync(world, "technical_bid", "tech.pdf", Pdf);
        await RefusedPrincipalAsync(
            world,
            rfq.Id(),
            new { version = saved.Version(), documents = new[] { new { id = tech.Id(), documentTypeId = quotation } } },
            HttpStatusCode.BadRequest,
            "rfq_bid.file_unavailable");

        // The customer's own files and the bid's do not meddle: saving the Files tab leaves the bid's documents where they are.
        var customerFile = await UploadCustomerFileAsync(world, "RFQ 1.pdf", Pdf);
        using var saveFiles = await world.Person.PutAsync(At(Rfqs, rfq.Id()), new { customerId = world.Customer, version = rfq.Version(), fileIds = new[] { customerFile } }, world.Company, world.First);
        saveFiles.StatusCode.ShouldBe(HttpStatusCode.OK, await saveFiles.Content.ReadAsStringAsync(Ct));
        (await GetPrincipalAsync(world, rfq.Id())).GetProperty("documents").GetArrayLength().ShouldBe(1);
        using var emptied = await world.Person.PutAsync(At(Rfqs, rfq.Id()), new { customerId = world.Customer, version = (await GetRfqAsync(world, rfq.Id())).Version(), fileIds = Array.Empty<long>() }, world.Company, world.First);
        emptied.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetPrincipalAsync(world, rfq.Id())).GetProperty("documents").GetArrayLength().ShouldBe(1);
        using var stillThere = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/principal/documents/{principal.Id()}/file", world.Company, world.First);
        stillThere.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<long> UploadCustomerFileAsync(World world, string name, byte[] content)
    {
        using var response = await UploadRawAsync(world.Person, world, CustomerFiles, null, name, content);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.ReadJsonAsync()).Id();
    }

    [Fact]
    public async Task A_principal_document_needs_a_document_type_the_person_is_offered_and_a_type_it_uses_cannot_be_deleted()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var quotation = await TypeAsync(world);
        var switchedOff = await TypeAsync(world);
        using (var off = await world.Person.PostAsync($"{At(Types, switchedOff)}/deactivate", null, world.Company, world.First))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));
        }

        var document = await UploadAsync(world, "principal", "q.pdf", Pdf);

        // A type that is not offered, or none, or one that does not exist, is refused.
        (await RefusedPrincipalAsync(world, rfq.Id(), new { version = 0, documents = new[] { new { id = document.Id(), documentTypeId = switchedOff } } }, HttpStatusCode.BadRequest, "rfq_bid.document_type_unavailable"))
            .FieldErrors("documents").ShouldNotBeEmpty();
        await RefusedPrincipalAsync(world, rfq.Id(), new { version = 0, documents = new[] { new { id = document.Id(), documentTypeId = 987654321L } } }, HttpStatusCode.BadRequest, "rfq_bid.document_type_unavailable");
        var missing = await RefusedPrincipalAsync(world, rfq.Id(), new { version = 0, documents = new[] { new { id = document.Id() } } }, HttpStatusCode.BadRequest, "validation_failed");
        missing.FieldsOf().ShouldContain(field => field.StartsWith("documents[0]", StringComparison.OrdinalIgnoreCase));

        var saved = await SavePrincipalAsync(world, rfq.Id(), new { version = 0, documents = new[] { new { id = document.Id(), documentTypeId = quotation } } });

        // A type that is used cannot be deleted, as one that customers' or suppliers' documents use cannot.
        using var inUse = await world.Person.DeleteAsync(At(Types, quotation), world.Company, world.First);
        await inUse.ProblemAsync(HttpStatusCode.Conflict, "document_type.in_use");

        // One the document already has may stay when it has since been switched off.
        using (var off = await world.Person.PostAsync($"{At(Types, quotation)}/deactivate", null, world.Company, world.First))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));
        }

        var again = await SavePrincipalAsync(world, rfq.Id(), new { version = saved.Version(), icvScore = 10m, documents = new[] { new { id = document.Id(), documentTypeId = quotation } } });
        Rows(again, "documents").ShouldHaveSingleItem().Id().ShouldBe(document.Id());

        // Answers that are not acceptable name their fields.
        foreach (var (field, value) in new (string, object)[] { ("icvType", "reseller"), ("structure", "merger"), ("icvScore", 100.5m), ("icvScore", 1.234m) })
        {
            var body = new Dictionary<string, object?> { ["version"] = again.Version(), [field] = value };
            (await RefusedPrincipalAsync(world, rfq.Id(), body, HttpStatusCode.BadRequest, "validation_failed")).FieldErrors(field).ShouldNotBeEmpty(field);
        }
    }

    [Fact]
    public async Task Without_the_right_to_the_principal_documents_nothing_of_them_is_read_or_changed_and_the_rest_of_the_bid_is()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var quotation = await TypeAsync(world);
        var principal = await UploadAsync(world, "principal", "q.pdf", Pdf);
        await SavePrincipalAsync(world, rfq.Id(), new { version = 0, icvType = "service_provider", documents = new[] { new { id = principal.Id(), documentTypeId = quotation } } });

        // An RFQ editor without the right: the RFQ and its bid are theirs, the principal's part is not.
        var editor = await PersonAsync(world, RfqRights());
        using (var read = await editor.GetAsync($"{At(Rfqs, rfq.Id())}/principal", world.Company, world.First))
        {
            await read.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using (var file = await editor.GetAsync($"{At(Rfqs, rfq.Id())}/principal/documents/{principal.Id()}/file", world.Company, world.First))
        {
            await file.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        await RefusedPrincipalAsync(world, rfq.Id(), new { version = 1, icvType = "goods_manufacturer" }, HttpStatusCode.Forbidden, "auth.permission_denied", editor);
        await RefusedUploadAsync(world, "principal", "q2.pdf", Pdf, HttpStatusCode.Forbidden, "auth.permission_denied", editor);
        using (var detail = await editor.GetAsync(At(Rfqs, rfq.Id()), world.Company, world.First))
        {
            detail.StatusCode.ShouldBe(HttpStatusCode.OK);
            var text = await detail.Content.ReadAsStringAsync(Ct);
            text.ShouldNotContain("principal");
            text.ShouldNotContain("document.pdf");
        }

        (await SaveBidAsync(world, rfq.Id(), BidBody(0, ("bidValidityDays", 9)), editor)).GetProperty("bidValidityDays").GetInt32().ShouldBe(9);

        // The right is not an RFQ right: somebody who holds only it may not see the RFQ's principal part either.
        var onlyPrincipal = await PersonAsync(world, PrincipalRights);
        using var asOnlyPrincipal = await onlyPrincipal.GetAsync($"{At(Rfqs, rfq.Id())}/principal", world.Company, world.First);
        await asOnlyPrincipal.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");

        // Whoever holds both reads and changes it, including an RFQ that cannot be changed any more.
        var both = await PersonAsync(world, [.. PrincipalRights, PermissionCodes.Operations.Activity.Rfqs.Rfq.View]);
        await SetStatusAsync(rfq.Id(), "Sent");
        using var read2 = await both.GetAsync($"{At(Rfqs, rfq.Id())}/principal", world.Company, world.First);
        read2.StatusCode.ShouldBe(HttpStatusCode.OK, await read2.Content.ReadAsStringAsync(Ct));
        var current = await GetPrincipalAsync(world, rfq.Id());
        using var write = await both.PutAsync($"{At(Rfqs, rfq.Id())}/principal", new { version = current.Version(), icvType = "goods_manufacturer" }, world.Company, world.First);
        write.StatusCode.ShouldBe(HttpStatusCode.OK, await write.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Whoever_may_change_the_principals_part_must_be_able_to_see_it_too()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var quotation = await TypeAsync(world);
        var principal = await UploadAsync(world, "principal", "q.pdf", Pdf);
        var saved = await SavePrincipalAsync(world, rfq.Id(), new { version = 0, icvScore = 40m, documents = new[] { new { id = principal.Id(), documentTypeId = quotation } } });

        // The right to change it without the right to see it is no right at all: what a save answers with is the whole part.
        var changeOnly = await PersonAsync(world, [.. RfqRights(), PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.Edit]);
        await RefusedPrincipalAsync(world, rfq.Id(), new { version = saved.Version(), icvScore = 41m }, HttpStatusCode.Forbidden, "auth.permission_denied", changeOnly);
        await RefusedUploadAsync(world, "principal", "q2.pdf", Pdf, HttpStatusCode.Forbidden, "auth.permission_denied", changeOnly);

        (await GetPrincipalAsync(world, rfq.Id())).GetProperty("icvScore").GetDecimal().ShouldBe(40m);
    }

    // ---- the additional documents ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Additional_documents_of_both_tabs_are_any_number_each_of_a_document_type_and_are_told_of_by_the_name_they_came_with()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var number = rfq.Text("number");
        var datasheet = await TypeAsync(world, "Datasheet");
        var certificate = await TypeAsync(world, "Test Certificate");

        var valve = await UploadAsync(world, "technical_additional", "Valve datasheet.pdf", Pdf);
        var audit = await UploadAsync(world, "icv_additional", "ICV audit.png", Png);
        var pump = await UploadAsync(world, "technical_additional", "Pump datasheet.pdf", Pdf);
        valve.Text("kind").ShouldBe("technical_additional");
        valve.Text("fileName").ShouldBe("Valve datasheet.pdf");

        JsonElement saved = default;
        var logged = await ActivityWatch.DuringAsync(platform, async () =>
            saved = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[]
            {
                new { id = valve.Id(), documentTypeId = datasheet },
                new { id = audit.Id(), documentTypeId = certificate },
                new { id = pump.Id(), documentTypeId = datasheet },
            }))));

        // In the order they were put in, each with its document type, and the fixed documents are not these.
        var extras = Rows(saved, "additionalDocuments");
        extras.Select(document => document.Id()).ShouldBe([valve.Id(), audit.Id(), pump.Id()]);
        extras.Select(document => document.Text("kind")).ShouldBe(["technical_additional", "icv_additional", "technical_additional"]);
        extras.Select(document => document.Text("documentType")).ShouldBe(["Datasheet", "Test Certificate", "Datasheet"]);
        extras.Select(document => document.Text("fileName")).ShouldBe(["Valve datasheet.pdf", "ICV audit.png", "Pump datasheet.pdf"]);
        extras.Select(document => document.Text("contentType")).ShouldBe(["application/pdf", "image/png", "application/pdf"]);
        Rows(saved, "documents").ShouldBeEmpty();

        // The log tells of them by their tab, type, kind of file and size: never by a file name.
        var entry = logged.ShouldHaveSingleItem();
        entry.Description.ShouldBe($"Updated the bid documents of RFQ '{number}'");
        var recorded = entry.New!.Value.GetRawText();
        recorded.ShouldContain("Technical details - Datasheet: PDF");
        recorded.ShouldContain("Bidder ICV - Test Certificate: picture");
        recorded.ShouldNotContain("Valve");
        recorded.ShouldNotContain("audit");

        // The RFQ's own detail carries them, and one is read back as a download under the name it came with, through the address of the fixed documents.
        var detail = await GetRfqAsync(world, rfq.Id());
        Rows(BidOf(detail), "additionalDocuments").Select(document => document.Id()).ShouldBe([valve.Id(), audit.Id(), pump.Id()]);
        using var downloaded = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/bid-documents/{valve.Id()}/file", world.Company, world.First);
        downloaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await downloaded.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Pdf);
        downloaded.Content.Headers.ContentDisposition!.ToString().ShouldContain("Valve datasheet.pdf");
        downloaded.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);

        // They are a whole list, in order: reordered, then one taken away; no list leaves them as they are; an empty one takes them all away.
        var reordered = await SaveBidAsync(world, rfq.Id(), BidBody(saved.Version(), ("additionalDocuments", new[]
        {
            new { id = pump.Id(), documentTypeId = datasheet },
            new { id = valve.Id(), documentTypeId = datasheet },
            new { id = audit.Id(), documentTypeId = certificate },
        })));
        reordered.Version().ShouldNotBe(saved.Version());
        Rows(reordered, "additionalDocuments").Select(document => document.Id()).ShouldBe([pump.Id(), valve.Id(), audit.Id()]);

        var untouched = await SaveBidAsync(world, rfq.Id(), BidBody(reordered.Version(), ("bidValidityDays", 12)));
        Rows(untouched, "additionalDocuments").Select(document => document.Id()).ShouldBe([pump.Id(), valve.Id(), audit.Id()]);

        // A document's type can be changed, and a document can be taken away; what was taken away is gone.
        var changed = await SaveBidAsync(world, rfq.Id(), BidBody(untouched.Version(), ("additionalDocuments", new[]
        {
            new { id = pump.Id(), documentTypeId = certificate },
            new { id = audit.Id(), documentTypeId = certificate },
        })));
        Rows(changed, "additionalDocuments").Select(document => document.Text("documentType")).ShouldBe(["Test Certificate", "Test Certificate"]);
        using var gone = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/bid-documents/{valve.Id()}/file", world.Company, world.First);
        await gone.ProblemAsync(HttpStatusCode.NotFound, "rfq_bid_file.not_found");

        var cleared = await SaveBidAsync(world, rfq.Id(), BidBody(changed.Version(), ("additionalDocuments", Array.Empty<object>())));
        Rows(cleared, "additionalDocuments").ShouldBeEmpty();
    }

    [Fact]
    public async Task An_additional_document_is_never_a_fixed_one_or_a_principals_and_cannot_be_named_by_somebody_else()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var type = await TypeAsync(world);
        var extra = await UploadAsync(world, "technical_additional", "extra.pdf", Pdf);
        var fixedOne = await UploadAsync(world, "technical_bid", "fixed.pdf", Pdf);
        var principal = await UploadAsync(world, "principal", "principal.pdf", Pdf);

        // An additional document is not a fixed entry's, a fixed one is not an additional document, and a principal's is neither.
        await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("documentIds", new[] { extra.Id() })), HttpStatusCode.BadRequest, "rfq_bid.file_unavailable");
        await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = fixedOne.Id(), documentTypeId = type } })), HttpStatusCode.BadRequest, "rfq_bid.file_unavailable");
        await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = principal.Id(), documentTypeId = type } })), HttpStatusCode.BadRequest, "rfq_bid.file_unavailable");
        await RefusedPrincipalAsync(world, rfq.Id(), new { version = 0, documents = new[] { new { id = extra.Id(), documentTypeId = type } } }, HttpStatusCode.BadRequest, "rfq_bid.file_unavailable");

        // The same document twice is refused, and the one of somebody else's fresh upload is not the keeper's to name.
        await RefusedBidAsync(
            world,
            rfq.Id(),
            BidBody(0, ("additionalDocuments", new[] { new { id = extra.Id(), documentTypeId = type }, new { id = extra.Id(), documentTypeId = type } })),
            HttpStatusCode.BadRequest,
            "rfq_bid.file_unavailable");
        var colleague = await PersonAsync(world, RfqRights());
        var theirs = await UploadAsync(world, "icv_additional", "theirs.pdf", Pdf, colleague);
        await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = theirs.Id(), documentTypeId = type } })), HttpStatusCode.BadRequest, "rfq_bid.file_unavailable");

        // Kept, an additional document is read through the fixed documents' address and through no other: not as a principal's, and not as one of the customer's files.
        var saved = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = extra.Id(), documentTypeId = type } })));
        using var asPrincipal = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/principal/documents/{extra.Id()}/file", world.Company, world.First);
        await asPrincipal.ProblemAsync(HttpStatusCode.NotFound, "rfq_bid_file.not_found");
        using var asCustomerFile = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/files/{extra.Id()}", world.Company, world.First);
        await asCustomerFile.ProblemAsync(HttpStatusCode.NotFound, "rfq_file.not_found");
        using var asFixed = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/bid-documents/{extra.Id()}/file", world.Company, world.First);
        asFixed.StatusCode.ShouldBe(HttpStatusCode.OK);

        // And it is never among the fixed documents' own list, or the principal's.
        Rows(saved, "documents").ShouldBeEmpty();
        (await GetPrincipalAsync(world, rfq.Id())).GetProperty("documents").GetArrayLength().ShouldBe(0);

        // Saving the fixed documents or the principal's does not take the additional ones away.
        var fixedSaved = await SaveBidAsync(world, rfq.Id(), BidBody(saved.Version(), ("documentIds", new[] { fixedOne.Id() })));
        Rows(fixedSaved, "documents").ShouldHaveSingleItem().Id().ShouldBe(fixedOne.Id());
        Rows(fixedSaved, "additionalDocuments").ShouldHaveSingleItem().Id().ShouldBe(extra.Id());
        await SavePrincipalAsync(world, rfq.Id(), new { version = 0, documents = new[] { new { id = principal.Id(), documentTypeId = type } } });
        var afterPrincipal = await GetRfqAsync(world, rfq.Id());
        Rows(BidOf(afterPrincipal), "additionalDocuments").ShouldHaveSingleItem().Id().ShouldBe(extra.Id());
    }

    [Fact]
    public async Task An_additional_document_needs_a_document_type_the_person_is_offered_and_a_type_it_uses_cannot_be_deleted()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var datasheet = await TypeAsync(world);
        var switchedOff = await TypeAsync(world);
        using (var off = await world.Person.PostAsync($"{At(Types, switchedOff)}/deactivate", null, world.Company, world.First))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));
        }

        var document = await UploadAsync(world, "technical_additional", "d.pdf", Pdf);

        // A type that is not offered, or none, or one that does not exist, is refused, naming the field.
        (await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = document.Id(), documentTypeId = switchedOff } })), HttpStatusCode.BadRequest, "rfq_bid.document_type_unavailable"))
            .FieldErrors("additionalDocuments").ShouldNotBeEmpty();
        await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = document.Id(), documentTypeId = 987654321L } })), HttpStatusCode.BadRequest, "rfq_bid.document_type_unavailable");
        var missing = await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = document.Id() } })), HttpStatusCode.BadRequest, "validation_failed");
        missing.FieldsOf().ShouldContain(field => field.StartsWith("additionalDocuments[0]", StringComparison.OrdinalIgnoreCase));
        await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new object?[] { null })), HttpStatusCode.BadRequest, "validation_failed");
        await RefusedBidAsync(
            world,
            rfq.Id(),
            BidBody(0, ("additionalDocuments", Enumerable.Range(1, 101).Select(id => new { id = (long)id, documentTypeId = datasheet }).ToArray())),
            HttpStatusCode.BadRequest,
            "validation_failed");
        BidOf(await GetRfqAsync(world, rfq.Id())).Version().ShouldBe(0u);

        var saved = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = document.Id(), documentTypeId = datasheet } })));

        // A type that is used cannot be deleted, as one that customers', suppliers' or the principal's documents use cannot.
        using var inUse = await world.Person.DeleteAsync(At(Types, datasheet), world.Company, world.First);
        await inUse.ProblemAsync(HttpStatusCode.Conflict, "document_type.in_use");

        // One the document already has may stay when it has since been switched off.
        using (var off = await world.Person.PostAsync($"{At(Types, datasheet)}/deactivate", null, world.Company, world.First))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));
        }

        var again = await SaveBidAsync(world, rfq.Id(), BidBody(saved.Version(), ("bidValidityDays", 7), ("additionalDocuments", new[] { new { id = document.Id(), documentTypeId = datasheet } })));
        Rows(again, "additionalDocuments").ShouldHaveSingleItem().Id().ShouldBe(document.Id());
    }

    [Fact]
    public async Task Additional_documents_follow_the_right_to_change_the_bid_in_every_status_of_a_live_RFQ()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var type = await TypeAsync(world);

        // Whoever may only see RFQs reads them and may neither upload nor change them; an editor may.
        var viewer = await PersonAsync(world, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        await RefusedUploadAsync(world, "technical_additional", "x.pdf", Pdf, HttpStatusCode.Forbidden, "auth.permission_denied", viewer);
        var document = await UploadAsync(world, "icv_additional", "x.pdf", Pdf);
        await RefusedBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = document.Id(), documentTypeId = type } })), HttpStatusCode.Forbidden, "auth.permission_denied", viewer);

        // An RFQ that cannot be changed any more still takes them, while the RFQ itself stays locked.
        await SetStatusAsync(rfq.Id(), "Approved");
        var saved = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("additionalDocuments", new[] { new { id = document.Id(), documentTypeId = type } })));
        Rows(saved, "additionalDocuments").ShouldHaveSingleItem().Text("kind").ShouldBe("icv_additional");
        using var locked = await world.Person.PutAsync(At(Rfqs, rfq.Id()), new { customerId = world.Customer, title = "Changed", version = rfq.Version() }, world.Company, world.First);
        locked.StatusCode.ShouldNotBe(HttpStatusCode.OK);

        // The viewer reads them with the RFQ.
        using var read = await viewer.GetAsync(At(Rfqs, rfq.Id()), world.Company, world.First);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        Rows(BidOf(await read.ReadJsonAsync()), "additionalDocuments").ShouldHaveSingleItem().Id().ShouldBe(document.Id());
    }

    // ---- .zip -----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_zip_is_kept_for_a_bid_only_when_every_file_in_it_is_one_of_the_kinds_taken_and_nowhere_else()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);

        var good = Zip(("tech/bid.pdf", Pdf), ("tech/picture.png", Png), ("tech/prices.xlsx", Xlsx()));
        var kept = await UploadAsync(world, "technical_bid", "bid.zip", good);
        kept.Text("contentType").ShouldBe("application/zip");
        var saved = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("documentIds", new[] { kept.Id() })));
        Rows(saved, "documents").ShouldHaveSingleItem().Text("fileName").ShouldBe("bid.zip");
        using var downloaded = await world.Person.GetAsync($"{At(Rfqs, rfq.Id())}/bid-documents/{kept.Id()}/file", world.Company, world.First);
        (await downloaded.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(good);
        downloaded.Content.Headers.ContentType!.MediaType.ShouldBe("application/zip");
        downloaded.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");

        // What macOS adds to an archive it makes is let through when it is what it says it is.
        var fromMac = Zip(("bid.pdf", Pdf), ("__MACOSX/._bid.pdf", AppleDouble()), (".DS_Store", [0, 0, 0, 1, (byte)'B', (byte)'u', (byte)'d', (byte)'1']));
        (await UploadAsync(world, "catalogue", "from-mac.zip", fromMac)).Text("contentType").ShouldBe("application/zip");

        // Anything else in it, a macro file, an archive within it, or a way out of its folder, and the whole file is refused.
        var refused = new (string Name, byte[] Content)[]
        {
            ("notes.zip", Zip(("bid.pdf", Pdf), ("notes.txt", "just text"u8.ToArray()))),
            ("macro.zip", Zip(("bid.pdf", Pdf), ("book.xlsx", Zip(("[Content_Types].xml", "<x/>"u8.ToArray()), ("xl/workbook.xml", "<x/>"u8.ToArray()), ("xl/vbaProject.bin", [1]))))),
            ("nested.zip", Zip(("bid.pdf", Pdf), ("inner.zip", good))),
            ("escape.zip", Zip(("../bid.pdf", Pdf))),
            ("fake-mac.zip", Zip(("bid.pdf", Pdf), ("__MACOSX/._bid.pdf", "not an AppleDouble file"u8.ToArray()))),
            ("heavy-mac.zip", Zip(("bid.pdf", Pdf), ("__MACOSX/._bid.pdf", [.. AppleDouble(), .. new byte[2 * 1024 * 1024]]))),
            ("folder-with-bytes.zip", Zip(("bid.pdf", Pdf), ("payload.exe\\", [1, 2, 3]))),
            ("only-folders.zip", Zip(("folder/", []))),
        };
        foreach (var (name, content) in refused)
        {
            await RefusedUploadAsync(world, "technical_bid", name, content, HttpStatusCode.BadRequest, "rfq_bid_file.unsupported_type");
        }

        // The customer's own files are a PDF or an Excel sheet and nothing else: a zip is still refused there.
        using var asCustomerFile = await UploadRawAsync(world.Person, world, CustomerFiles, null, "bid.zip", good);
        await asCustomerFile.ProblemAsync(HttpStatusCode.BadRequest, "rfq_file.unsupported_type");
    }

    // ---- the log and the rest -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_changes_in_the_bid_is_in_the_log_of_the_RFQ_by_what_it_is_and_never_by_the_name_of_a_file()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var number = rfq.Text("number");
        var quotation = await TypeAsync(world, "Principal Quotation");
        var power = await UploadAsync(world, "power_of_attorney", "Signed by Acme.pdf", Pdf);
        var principal = await UploadAsync(world, "principal", "Acme Corp Quotation.pdf", Pdf);

        JsonElement bid = default;
        var answers = await ActivityWatch.DuringAsync(platform, async () =>
            bid = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("biddingAs", "agent"), ("bidValidityDays", 30), ("bidderIcvType", "service_provider"), ("documentIds", new[] { power.Id() }))));
        var entry = answers.ShouldHaveSingleItem();
        (entry.Type, entry.Module, entry.Section, entry.Entity, entry.RecordId).ShouldBe(("Update", "Operations", "Activity", "Rfq", ActivityWatch.Id(rfq.Id())));
        entry.Description.ShouldBe($"Updated the technical details, bidder ICV and bid documents of RFQ '{number}'");
        entry.Label("record").ShouldBe(number);
        entry.CompanyId.ShouldBe(world.Company);
        entry.BranchId.ShouldBe(world.First);
        var recorded = entry.New!.Value.GetRawText();
        recorded.ShouldContain("agent");
        recorded.ShouldContain("3.10 Power of attorney: PDF");
        recorded.ShouldNotContain("Acme");

        // Saving the bid wrote nothing else about the RFQ, and left it as it was.
        (await GetRfqAsync(world, rfq.Id())).Version().ShouldBe(rfq.Version());

        var principalEntry = (await ActivityWatch.DuringAsync(platform, async () =>
            await SavePrincipalAsync(world, rfq.Id(), new { version = 0, icvScore = 40m, documents = new[] { new { id = principal.Id(), documentTypeId = quotation } } }))).ShouldHaveSingleItem();
        principalEntry.Description.ShouldBe($"Updated the principal ICV and principal documents of RFQ '{number}'");
        var principalText = principalEntry.New!.Value.GetRawText();
        principalText.ShouldContain("Principal Quotation: PDF");
        principalText.ShouldNotContain("Acme");
        principalText.ShouldNotContain("document.pdf");

        // A save that changes nothing writes nothing.
        var nothing = await ActivityWatch.DuringAsync(platform, async () =>
            await SaveBidAsync(world, rfq.Id(), BidBody(bid.Version(), ("biddingAs", "agent"), ("bidValidityDays", 30), ("bidderIcvType", "service_provider"), ("documentIds", new[] { power.Id() }))));
        nothing.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_bid_of_a_deleted_RFQ_cannot_be_changed_and_one_in_another_branch_is_not_found()
    {
        var world = await SetUpAsync();
        var rfq = await CreateRfqAsync(world);
        var saved = await SaveBidAsync(world, rfq.Id(), BidBody(0, ("bidValidityDays", 8)));

        // Another branch does not find it.
        using (var elsewhere = await world.Person.PutAsync($"{At(Rfqs, rfq.Id())}/bid", BidBody(saved.Version(), ("bidValidityDays", 9)), world.Company, world.Second))
        {
            await elsewhere.ProblemAsync(HttpStatusCode.NotFound, "rfq.not_found");
        }

        using (var deleted = await world.Person.DeleteAsync(At(Rfqs, rfq.Id()), world.Company, world.First))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await RefusedBidAsync(world, rfq.Id(), BidBody(saved.Version(), ("bidValidityDays", 9)), HttpStatusCode.NotFound, "rfq.not_found");

        // It can still be looked at, and says it cannot be changed.
        var seen = BidOf(await GetRfqAsync(world, rfq.Id(), includeDeleted: true));
        seen.Flag("isChangeable").ShouldBeFalse();
        seen.GetProperty("bidValidityDays").GetInt32().ShouldBe(8);
    }
}
