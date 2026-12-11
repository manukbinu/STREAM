using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>The picture and documents of a customer: uploading, saving them with the customer, and reading them back, through real HTTP.</summary>
[Collection(SharedPlatform.Name)]
public sealed class CustomerFilesTests(PlatformFixture platform)
{
    private const string Customers = "/api/v1/operations/customers";
    private const string Uploads = "/api/v1/operations/customer-files";
    private const string Types = "/api/v1/operations/document-types";
    private const string Settings = "/api/v1/operations/branch-settings";

    /// <summary>16 x 8 pixels.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAABbElEQVR42gXBAasIQRAA4Cml1BPrRRHRKI7juHaz2WytdlqtjuMYiohoicirpxFRREQREUVEFBFRREQREaWU8nN8H0AFk2uY1cDCFoyB1RbWO9juYX+AoxHOJLiS4U4HT3p4M8AXBphQqam1mtOoxa2yRpFVG53a6dXBoI5FdS6pa1nd69SzXr0b1DdWMLHC0RrnNbi0RWdwjcXNDnd7PBzwRMQLCW9kfNDhix4/DPiDESZVekat5zd6eau90Wut3ur0Xq/Hgj4V9aWkb2X9qNOvev1p0L9Yw0hFM2ta0JBuKRhaZ2mbo32exgOdjnQ50e1Mjzt63dPngX4zwZSKZ9e8qOEVLUfDGyzvcHzAswQ+G/lq4ruZn3b8tuevA/9hhmlVmVuXJU1Z2ZZkyiZbdrlyyJfjoZyP5Xoq93N53pX3ffk+lL9cYHolWMuyRla1ko1ssbLHyREvJ4NcjHIzycMsLzv52MvPQf6x/AcfvHMBqWZOUgAAAABJRU5ErkJggg==");

    private static readonly byte[] Pdf = "%PDF-1.4\n1 0 obj << >> endobj\ntrailer << >>\n%%EOF\n"u8.ToArray();

    private static byte[] Office(params string[] parts)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var part in parts.Prepend("[Content_Types].xml"))
            {
                zip.CreateEntry(part);
            }
        }

        return memory.ToArray();
    }

    private static string[] Keeper() =>
    [
        PermissionCodes.Operations.Basic.Customers.Customer.View,
        PermissionCodes.Operations.Basic.Customers.Customer.Create,
        PermissionCodes.Operations.Basic.Customers.Customer.Edit,
        PermissionCodes.Operations.Basic.DocumentTypes.DocumentType.View,
        PermissionCodes.Operations.Basic.DocumentTypes.DocumentType.Create,
        PermissionCodes.Operations.Settings.BranchSettings.Branches.View,
        PermissionCodes.Operations.Settings.BranchSettings.Branches.Edit,
    ];

    private sealed record World(AdminPerson Person, long Company, long First, long Second);

    private async Task<World> SetUpAsync()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var first = (await person.MakeBranchAsync(company)).Id();
        var second = (await person.MakeBranchAsync(company)).Id();
        return new World(person, company, first, second);
    }

    private async Task<HttpResponseMessage> UploadAsync(AdminPerson person, World world, string purpose, string name, byte[] content)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Uploads);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", person.Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(ErpHeaders.BranchId, world.First.ToString(CultureInfo.InvariantCulture));
        var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(content), "file", name },
            { new StringContent(purpose), "purpose" },
        };
        request.Content = form;
        return await client.SendAsync(request, Ct);
    }

    private async Task<long> FileAsync(World world, string purpose, string name, byte[] content)
    {
        using var response = await UploadAsync(world.Person, world, purpose, name, content);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.ReadJsonAsync()).Id();
    }

    private static async Task<long> TypeAsync(World world)
    {
        using var response = await world.Person.PostAsync(Types, new { name = AdminNames.Name("Type") }, world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.ReadJsonAsync()).Id();
    }

    private static async Task<JsonElement> CustomerAsync(World world, object body)
    {
        using var response = await world.Person.PostAsync(Customers, body, world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static string At(long id) => $"{Customers}/{id.ToString(CultureInfo.InvariantCulture)}";

    [Fact]
    public async Task A_picture_and_a_document_are_saved_with_the_customer_and_read_back_through_it()
    {
        var world = await SetUpAsync();
        var type = await TypeAsync(world);
        var picture = await FileAsync(world, "picture", "logo.png", Png);
        var licence = await FileAsync(world, "document", "C:\\Users\\me\\licence.pdf", Pdf);

        var customer = await CustomerAsync(world, new
        {
            code = AdminNames.Code("CUS"),
            name = "With files",
            pictureFileId = picture,
            documents = new[] { new { documentTypeId = type, fileId = licence, expiryDate = "2027-03-31", remarks = "Renew in March" } },
        });

        customer.GetProperty("picture").Text("fileName").ShouldBe("logo.png");
        var document = customer.GetProperty("documents")[0];
        document.GetProperty("file").Text("fileName").ShouldBe("licence.pdf", "the folders a browser sends are dropped");
        document.Text("expiryDate").ShouldBe("2027-03-31");
        document.Text("remarks").ShouldBe("Renew in March");

        using var shown = await world.Person.GetAsync($"{At(customer.Id())}/picture", world.Company, world.First);
        shown.StatusCode.ShouldBe(HttpStatusCode.OK);
        shown.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        shown.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        (await shown.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Png);

        using var downloaded = await world.Person.GetAsync($"{At(customer.Id())}/documents/{document.Id().ToString(CultureInfo.InvariantCulture)}/file", world.Company, world.First);
        downloaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        downloaded.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        downloaded.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        (await downloaded.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Pdf);

        // Taking them off again leaves the customer without them.
        using var cleared = await world.Person.PutAsync(At(customer.Id()), new { code = customer.Text("code"), name = "With files", version = customer.Version() }, world.Company, world.First);
        cleared.StatusCode.ShouldBe(HttpStatusCode.OK, await cleared.Content.ReadAsStringAsync(Ct));
        using var gone = await world.Person.GetAsync($"{At(customer.Id())}/picture", world.Company, world.First);
        await gone.ProblemAsync(HttpStatusCode.NotFound, "customer_file.not_found");
    }

    [Fact]
    public async Task Only_real_files_of_the_accepted_kinds_are_kept()
    {
        var world = await SetUpAsync();

        await FileAsync(world, "document", "letter.docx", Office("word/document.xml"));
        await FileAsync(world, "document", "prices.xlsx", Office("xl/workbook.xml"));
        await FileAsync(world, "document", "photo.png", Png);

        using var notAPicture = await UploadAsync(world.Person, world, "picture", "logo.png", Pdf);
        await notAPicture.ProblemAsync(HttpStatusCode.BadRequest, "customer_file.unsupported_type");
        using var program = await UploadAsync(world.Person, world, "document", "invoice.pdf", "MZ this is a program"u8.ToArray());
        await program.ProblemAsync(HttpStatusCode.BadRequest, "customer_file.unsupported_type");
        using var macros = await UploadAsync(world.Person, world, "document", "letter.docx", Office("word/document.xml", "word/vbaProject.bin"));
        await macros.ProblemAsync(HttpStatusCode.BadRequest, "customer_file.unsupported_type");

        var tooBig = new byte[(5 * 1024 * 1024) + 1];
        Png.CopyTo(tooBig, 0);
        using var large = await UploadAsync(world.Person, world, "picture", "big.png", tooBig);
        await large.ProblemAsync(HttpStatusCode.BadRequest, "customer_file.too_large");
    }

    [Fact]
    public async Task A_file_is_only_its_uploaders_to_use_and_only_once()
    {
        var world = await SetUpAsync();
        var picture = await FileAsync(world, "picture", "logo.png", Png);
        var colleague = await AdminPerson.CreateAsync(platform, Keeper());
        colleague.UseCompany(world.Company);
        colleague.AddBranch(world.Company, world.First);

        using var taken = await colleague.PostAsync(Customers, new { code = AdminNames.Code("CUS"), name = "Not mine", pictureFileId = picture }, world.Company, world.First);
        await taken.ProblemAsync(HttpStatusCode.BadRequest, "customer.file_unavailable");

        await CustomerAsync(world, new { code = AdminNames.Code("CUS"), name = "Mine", pictureFileId = picture });

        using var again = await world.Person.PostAsync(Customers, new { code = AdminNames.Code("CUS"), name = "Twice", pictureFileId = picture }, world.Company, world.First);
        await again.ProblemAsync(HttpStatusCode.BadRequest, "customer.file_unavailable");
    }

    [Fact]
    public async Task A_file_of_a_customer_the_branch_cannot_see_cannot_be_read()
    {
        var world = await SetUpAsync();
        var picture = await FileAsync(world, "picture", "logo.png", Png);
        var customer = await CustomerAsync(world, new { code = AdminNames.Code("CUS"), name = "First's", pictureFileId = picture });

        using var shared = await world.Person.GetAsync($"{At(customer.Id())}/picture", world.Company, world.Second);
        shared.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var current = await world.Person.GetAsync(Settings, world.Company, world.First);
        var version = (await current.ReadJsonAsync()).Version();
        using var saved = await world.Person.PutAsync(Settings, new { customers = true, version }, world.Company, world.First);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));

        using var hidden = await world.Person.GetAsync($"{At(customer.Id())}/picture", world.Company, world.Second);
        await hidden.ProblemAsync(HttpStatusCode.NotFound, "customer.not_found");
    }

    [Fact]
    public async Task Uploading_takes_the_right_to_add_or_change_customers()
    {
        var world = await SetUpAsync();
        var reader = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Basic.Customers.Customer.View);
        reader.UseCompany(world.Company);
        reader.AddBranch(world.Company, world.First);

        using var refused = await UploadAsync(reader, world, "picture", "logo.png", Png);

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
