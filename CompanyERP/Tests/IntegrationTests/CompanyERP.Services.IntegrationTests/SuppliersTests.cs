using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace CompanyERP.Services.IntegrationTests;

/// <summary><c>/api/v1/operations/suppliers</c> through real HTTP, on the real database.</summary>
[Collection(SharedPlatform.Name)]
public sealed class SuppliersTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/operations/suppliers";
    private const string Uploads = "/api/v1/operations/supplier-files";
    private const string CustomerUploads = "/api/v1/operations/customer-files";
    private const string Schedules = "/api/v1/operations/payment-schedules";
    private const string Terms = "/api/v1/operations/terms-and-conditions";
    private const string Types = "/api/v1/operations/document-types";
    private const string Settings = "/api/v1/operations/branch-settings";
    private const string Since = "2026-03-01";

    // Example numbers whose check digits are right.
    private const string UaeIban = "AE070331234567890123456";
    private const string UkIban = "GB82WEST12345698765432";

    /// <summary>16 x 8 pixels.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAABbElEQVR42gXBAasIQRAA4Cml1BPrRRHRKI7juHaz2WytdlqtjuMYiohoicirpxFRREQREUVEFBFRREQREaWU8nN8H0AFk2uY1cDCFoyB1RbWO9juYX+AoxHOJLiS4U4HT3p4M8AXBphQqam1mtOoxa2yRpFVG53a6dXBoI5FdS6pa1nd69SzXr0b1DdWMLHC0RrnNbi0RWdwjcXNDnd7PBzwRMQLCW9kfNDhix4/DPiDESZVekat5zd6eau90Wut3ur0Xq/Hgj4V9aWkb2X9qNOvev1p0L9Yw0hFM2ta0JBuKRhaZ2mbo32exgOdjnQ50e1Mjzt63dPngX4zwZSKZ9e8qOEVLUfDGyzvcHzAswQ+G/lq4ruZn3b8tuevA/9hhmlVmVuXJU1Z2ZZkyiZbdrlyyJfjoZyP5Xoq93N53pX3ffk+lL9cYHolWMuyRla1ko1ssbLHyREvJ4NcjHIzycMsLzv52MvPQf6x/AcfvHMBqWZOUgAAAABJRU5ErkJggg==");

    private static readonly byte[] Pdf = "%PDF-1.4\n1 0 obj << >> endobj\ntrailer << >>\n%%EOF\n"u8.ToArray();

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Records(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Page),
        .. Records(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Page),
        .. Records(PermissionCodes.Operations.Basic.DocumentTypes.DocumentType.Page),
        PermissionCodes.Operations.Settings.BranchSettings.Branches.View,
        PermissionCodes.Operations.Settings.BranchSettings.Branches.Edit,
    ];

    private sealed record World(AdminPerson Person, long Company, long First, long Second);

    private async Task<World> SetUpAsync()
    {
        await AdministrationDatabase.SeedEmiratesAsync(platform.Administration.Services, NullLogger.Instance, Ct);
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var first = (await person.MakeBranchAsync(company)).Id();
        var second = (await person.MakeBranchAsync(company)).Id();
        return new World(person, company, first, second);
    }

    private static string At(long id) => $"{Url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static string Code() => AdminNames.Code("SUP");

    private static async Task<JsonElement> CreateAsync(World world, string url, object body, long? branch = null)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static Task<JsonElement> SupplierAsync(World world, object? body = null, long? branch = null) =>
        CreateAsync(world, Url, body ?? new { code = Code(), name = AdminNames.Name("Supplier"), activeFrom = Since }, branch);

    private static async Task<JsonElement> ReadAsync(World world, string url, long? branch = null)
    {
        using var response = await world.Person.GetAsync(url, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<List<long>> ListAsync(World world, string query = "", long? branch = null) =>
        [.. (await ReadAsync(world, Url + query, branch)).GetProperty("items").EnumerateArray().Select(row => row.Id())];

    private static async Task<JsonElement> SaveAsync(World world, long id, object body)
    {
        using var response = await world.Person.PutAsync(At(id), body, world.Company, world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task RefusedAsync(World world, object body, string code, HttpStatusCode status = HttpStatusCode.BadRequest)
    {
        using var response = await world.Person.PostAsync(Url, body, world.Company, world.First);
        await response.ProblemAsync(status, code);
    }

    private static async Task BranchWiseAsync(World world)
    {
        var version = (await ReadAsync(world, Settings)).Version();
        using var saved = await world.Person.PutAsync(Settings, new { suppliers = true, version }, world.Company, world.First);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<string?> NextCodeAsync(World world, long? branch = null)
    {
        var next = await ReadAsync(world, $"{Url}/next-code", branch);
        return next.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private async Task<long> UploadAsync(World world, string url, string purpose, string name, byte[] content)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", world.Person.Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(ErpHeaders.BranchId, world.First.ToString(CultureInfo.InvariantCulture));
        request.Content = new MultipartFormDataContent
        {
            { new ByteArrayContent(content), "file", name },
            { new StringContent(purpose), "purpose" },
        };
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.ReadJsonAsync()).Id();
    }

    private static List<JsonElement> Rows(JsonElement supplier, string list) => [.. supplier.GetProperty(list).EnumerateArray()];

    private static List<bool> Defaults(JsonElement supplier) => [.. Rows(supplier, "bankAccounts").Select(account => account.GetProperty("isDefault").GetBoolean())];

    [Fact]
    public async Task A_supplier_is_added_with_everything_its_form_holds()
    {
        var world = await SetUpAsync();
        var schedule = await CreateAsync(world, Schedules, new { name = AdminNames.Name("Schedule"), shortName = Guid.NewGuid().ToString("N")[..10], days = 60 });
        var terms = await CreateAsync(world, Terms, new { title = AdminNames.Name("Terms"), body = "Deliver within a week.", appliesTo = "supplier" });
        var code = Code();

        var supplier = await SupplierAsync(world, new
        {
            code,
            name = "Falcon Fittings",
            activeFrom = Since,
            taxNumber = "100000000000009",
            tradeLicenceNumber = "CN-7654321",
            countryCode = "ae",
            emirateCode = "dxb",
            paymentScheduleId = schedule.Id(),
            location = "Jebel Ali",
            poBox = "5678",
            mobile = "050 555 0200",
            phone = "04 555 0200",
            email = "sales@falcon-fittings.example",
            website = "www.falcon-fittings.example",
            fax = "04 555 0201",
            address = "Jebel Ali, Dubai",
            termIds = new[] { terms.Id() },
            contacts = new[] { new { name = "Priya", number = "050 3", designation = "Sales", email = "priya@falcon-fittings.example" } },
            bankAccounts = new object[]
            {
                new { accountName = "Falcon Fittings LLC", bankName = "Emirates NBD", iban = "ae07 0331 2345 6789 0123 456", swiftCode = "ebil aead", currencyCode = "aed", countryCode = "AE", emirateCode = "dxb", bankBranch = "Jebel Ali", bankAddress = "Street 1" },
                new { accountName = "Falcon Fittings USD", bankName = "Mashreq", accountNumber = "0123456789" },
            },
        });

        supplier.Text("countryCode").ShouldBe("AE");
        supplier.Text("emirateCode").ShouldBe("DXB");
        supplier.Text("activeFrom").ShouldBe(Since);
        supplier.Text("location").ShouldBe("Jebel Ali");
        supplier.Text("paymentSchedule").ShouldBe(schedule.Text("name"));
        supplier.GetProperty("branchId").GetInt64().ShouldBe(world.First);
        Rows(supplier, "terms").Single().Text("body").ShouldBe("Deliver within a week.");
        Rows(supplier, "contacts").Single().Text("name").ShouldBe("Priya");

        var account = Rows(supplier, "bankAccounts")[0];
        account.Text("iban").ShouldBe(UaeIban, "spaces and small letters are not part of an IBAN");
        account.Text("swiftCode").ShouldBe("EBILAEAD");
        account.Text("currencyCode").ShouldBe("AED");
        account.Text("emirateCode").ShouldBe("DXB");
        Defaults(supplier).ShouldBe([true, false], "with none marked, the first is the default");

        (await ListAsync(world, "?search=priya")).ShouldBe([supplier.Id()], "a supplier is found by a contact's name");
        (await ListAsync(world, "?search=cn-7654321")).ShouldBe([supplier.Id()]);
        (await ListAsync(world, $"?search={code.ToLowerInvariant()}")).ShouldBe([supplier.Id()]);
        (await ListAsync(world, "?countryCode=AE")).ShouldBe([supplier.Id()]);
        (await ListAsync(world, "?countryCode=GB")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_supplier_id_is_used_once_and_the_next_one_follows_the_highest_ever_used()
    {
        var world = await SetUpAsync();
        (await NextCodeAsync(world)).ShouldBeNull("there is no pattern to follow yet");

        await SupplierAsync(world, new { code = "TST-S012", name = "Twelfth", activeFrom = Since });
        var ninth = await SupplierAsync(world, new { code = "TST-S009", name = "Ninth", activeFrom = Since }, world.Second);
        (await NextCodeAsync(world)).ShouldBe("TST-S013");

        await RefusedAsync(world, new { code = "tst-s009", name = "Again", activeFrom = Since }, "supplier.code_taken", HttpStatusCode.Conflict);

        var thirteenth = await SupplierAsync(world, new { code = "TST-S013", name = "Thirteenth", activeFrom = Since });
        using var deleted = await world.Person.DeleteAsync(At(thirteenth.Id()), world.Company, world.First);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await BranchWiseAsync(world);
        (await NextCodeAsync(world, world.Second)).ShouldBe("TST-S014", "a deleted number is not proposed again, and every branch's count");
        (await ListAsync(world, branch: world.Second)).ShouldBe([ninth.Id()]);
    }

    [Fact]
    public async Task A_supplier_needs_a_name_an_id_and_a_date_and_says_why_it_is_not_active()
    {
        var world = await SetUpAsync();
        await RefusedAsync(world, new { code = Code(), name = "No date" }, "validation_failed");
        await RefusedAsync(world, new { code = Code(), name = "No reason", activeFrom = Since, isActive = false }, "validation_failed");

        var supplier = await SupplierAsync(world);
        using var off = await world.Person.PostAsync($"{At(supplier.Id())}/deactivate", new { reason = "No longer trading" }, world.Company, world.First);
        off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));
        (await off.ReadJsonAsync()).Text("inactiveReason").ShouldBe("No longer trading");
        (await ListAsync(world, "?status=inactive")).ShouldBe([supplier.Id()]);

        using var on = await world.Person.PostAsync($"{At(supplier.Id())}/activate", null, world.Company, world.First);
        var active = await on.ReadJsonAsync();
        active.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        (active.TryGetProperty("inactiveReason", out var reason) && reason.ValueKind == JsonValueKind.String).ShouldBeFalse();
    }

    [Fact]
    public async Task Bank_details_are_checked_before_they_are_kept()
    {
        var world = await SetUpAsync();
        object With(params object[] bankAccounts) => new { code = Code(), name = "Checked", activeFrom = Since, bankAccounts };

        await RefusedAsync(world, With(new { accountName = "A", bankName = "B", iban = "AE070331234567890123457" }), "supplier.iban_invalid");
        await RefusedAsync(world, With(new { accountName = "A", bankName = "B", iban = "AE0703312345678901234" }), "supplier.iban_invalid");
        await RefusedAsync(world, With(new { accountName = "A", bankName = "B", accountNumber = "1", swiftCode = "EBIL" }), "supplier.swift_invalid");
        await RefusedAsync(world, With(new { accountName = "A", bankName = "B" }), "validation_failed");
        await RefusedAsync(world, With(new { bankName = "B", accountNumber = "1" }), "validation_failed");
        await RefusedAsync(
            world,
            With(new { accountName = "A", bankName = "B", accountNumber = "1", isDefault = true }, new { accountName = "C", bankName = "D", accountNumber = "2", isDefault = true }),
            "supplier.bank_one_default");
        await RefusedAsync(world, With(new { accountName = "A", bankName = "B", accountNumber = "1", countryCode = "AE", emirateCode = "XXX" }), "supplier.emirate_unknown");

        var elsewhere = await SupplierAsync(world, new
        {
            code = Code(),
            name = "Abroad",
            activeFrom = Since,
            countryCode = "GB",
            emirateCode = "DXB",
            bankAccounts = new[] { new { accountName = "A", bankName = "B", iban = UkIban, countryCode = "GB", emirateCode = "DXB" } },
        });
        elsewhere.GetProperty("emirateCode").ValueKind.ShouldBe(JsonValueKind.Null, "only the Emirates have emirates");
        Rows(elsewhere, "bankAccounts").Single().GetProperty("emirateCode").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Exactly_one_bank_account_is_the_default_and_every_change_is_in_the_log_in_full()
    {
        var world = await SetUpAsync();
        var code = Code();
        var supplier = await SupplierAsync(world, new
        {
            code,
            name = "Two banks",
            activeFrom = Since,
            bankAccounts = new object[] { new { accountName = "First", bankName = "B", iban = UaeIban }, new { accountName = "Second", bankName = "B", iban = UkIban } },
        });
        var accounts = Rows(supplier, "bankAccounts");

        object Body(uint version, params object[] bankAccounts) => new { code, name = "Two banks", activeFrom = Since, bankAccounts, version };

        var swapped = await SaveAsync(world, supplier.Id(), Body(
            supplier.Version(),
            new { id = accounts[0].Id(), accountName = "First", bankName = "B", iban = UaeIban, isDefault = false },
            new { id = accounts[1].Id(), accountName = "Second", bankName = "B", iban = UkIban, isDefault = true }));
        Defaults(swapped).ShouldBe([false, true]);
        swapped.Version().ShouldNotBe(supplier.Version(), "a change to the rows alone moves the supplier's version");

        using var stale = await world.Person.PutAsync(At(supplier.Id()), Body(supplier.Version()), world.Company, world.First);
        await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");

        var one = await SaveAsync(world, supplier.Id(), Body(swapped.Version(), new { id = accounts[0].Id(), accountName = "First", bankName = "B", iban = UaeIban }));
        Defaults(one).ShouldBe([true], "when the default goes, the one that is left takes its place");

        await platform.FlushOutboxesAsync();
        var log = await AdminLog.OfRecordAsync("Supplier", supplier.Id());
        log.ShouldContain(entry => entry.Description.Contains("Added the bank accounts") && entry.New!.Value.ToString().Contains(UkIban));
        log.ShouldContain(entry => entry.Description.Contains("bank accounts") && entry.Old != null && entry.Old.Value.ToString().Contains(UkIban) && !entry.New!.Value.ToString().Contains(UkIban));
    }

    [Fact]
    public async Task Only_what_a_supplier_is_offered_can_be_picked_and_what_it_holds_cannot_be_deleted()
    {
        var world = await SetUpAsync();
        var forCustomers = await CreateAsync(world, Terms, new { title = AdminNames.Name("Customer terms"), body = "Pay.", appliesTo = "customer" });
        var forBoth = await CreateAsync(world, Terms, new { title = AdminNames.Name("Both"), body = "Be fair.", appliesTo = "both" });
        var schedule = await CreateAsync(world, Schedules, new { name = AdminNames.Name("Schedule"), shortName = Guid.NewGuid().ToString("N")[..10], days = 30 });
        var type = await CreateAsync(world, Types, new { name = AdminNames.Name("Type") });

        await RefusedAsync(world, new { code = Code(), name = "A", activeFrom = Since, termIds = new[] { forCustomers.Id() } }, "supplier.terms_unavailable");

        var file = await UploadAsync(world, Uploads, "document", "licence.pdf", Pdf);
        var supplier = await SupplierAsync(world, new
        {
            code = Code(),
            name = "Holder",
            activeFrom = Since,
            paymentScheduleId = schedule.Id(),
            termIds = new[] { forBoth.Id() },
            documents = new[] { new { documentTypeId = type.Id(), fileId = file } },
        });

        async Task InUseAsync(string url, long id, string code)
        {
            using var refused = await world.Person.DeleteAsync($"{url}/{id.ToString(CultureInfo.InvariantCulture)}", world.Company, world.First);
            await refused.ProblemAsync(HttpStatusCode.Conflict, code);
        }

        await InUseAsync(Terms, forBoth.Id(), "terms.in_use");
        await InUseAsync(Schedules, schedule.Id(), "payment_schedule.in_use");
        await InUseAsync(Types, type.Id(), "document_type.in_use");

        using var gone = await world.Person.DeleteAsync(At(supplier.Id()), world.Company, world.First);
        gone.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var free = await world.Person.DeleteAsync($"{Terms}/{forBoth.Id().ToString(CultureInfo.InvariantCulture)}", world.Company, world.First);
        free.StatusCode.ShouldBe(HttpStatusCode.NoContent, "a deleted supplier holds nothing back");
    }

    [Fact]
    public async Task Whether_a_branch_sees_another_branchs_suppliers_is_the_companys_choice()
    {
        var world = await SetUpAsync();
        var supplier = await SupplierAsync(world);

        (await ListAsync(world, branch: world.Second)).ShouldBe([supplier.Id()], "suppliers are shared until the company says otherwise");

        await BranchWiseAsync(world);

        (await ListAsync(world, branch: world.Second)).ShouldBeEmpty();
        (await ListAsync(world)).ShouldBe([supplier.Id()]);
        using var read = await world.Person.GetAsync(At(supplier.Id()), world.Company, world.Second);
        await read.ProblemAsync(HttpStatusCode.NotFound, "supplier.not_found");
        using var switched = await world.Person.PostAsync($"{At(supplier.Id())}/deactivate", new { reason = "Not ours" }, world.Company, world.Second);
        await switched.ProblemAsync(HttpStatusCode.NotFound, "supplier.not_found");
    }

    [Fact]
    public async Task A_supplier_with_the_same_trn_or_trade_licence_is_pointed_out_and_still_saved()
    {
        var world = await SetUpAsync();
        var first = await SupplierAsync(world, new { code = Code(), name = "First", activeFrom = Since, taxNumber = "TRN-SAME", tradeLicenceNumber = "LIC-1" });
        await SupplierAsync(world, new { code = Code(), name = "Second", activeFrom = Since, taxNumber = "TRN-SAME", tradeLicenceNumber = "LIC-2" });

        async Task<List<JsonElement>> FindAsync(string query, long? branch = null) => [.. (await ReadAsync(world, $"{Url}/duplicates?{query}", branch)).EnumerateArray()];

        (await FindAsync("taxNumber=trn-same")).Count.ShouldBe(2);
        var byLicence = (await FindAsync("tradeLicenceNumber=lic-1")).Single();
        byLicence.Id().ShouldBe(first.Id());
        byLicence.GetProperty("sameTradeLicenceNumber").GetBoolean().ShouldBeTrue();
        byLicence.GetProperty("sameTaxNumber").GetBoolean().ShouldBeFalse();
        (await FindAsync($"tradeLicenceNumber=LIC-1&exceptId={first.Id().ToString(CultureInfo.InvariantCulture)}")).ShouldBeEmpty("a supplier is not a duplicate of itself");
        (await FindAsync(string.Empty)).ShouldBeEmpty();

        await BranchWiseAsync(world);
        (await FindAsync("taxNumber=TRN-SAME", world.Second)).ShouldBeEmpty("a branch is not told about suppliers it cannot see");
    }

    [Fact]
    public async Task A_deleted_supplier_can_be_brought_back_and_another_company_never_sees_it()
    {
        var world = await SetUpAsync();
        var supplier = await SupplierAsync(world);

        using var deleted = await world.Person.DeleteAsync(At(supplier.Id()), world.Company, world.First);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ListAsync(world)).ShouldBeEmpty();
        (await ListAsync(world, "?status=deleted")).ShouldBe([supplier.Id()]);

        using var restored = await world.Person.PostAsync($"{At(supplier.Id())}/restore", null, world.Company, world.First);
        restored.StatusCode.ShouldBe(HttpStatusCode.OK, await restored.Content.ReadAsStringAsync(Ct));
        (await ListAsync(world)).ShouldBe([supplier.Id()]);

        var other = await SetUpAsync();
        using var foreign = await other.Person.GetAsync(At(supplier.Id()), other.Company, other.First);
        await foreign.ProblemAsync(HttpStatusCode.NotFound, "supplier.not_found");
    }

    [Fact]
    public async Task A_picture_and_a_document_are_saved_with_the_supplier_and_a_customers_file_is_not_one_of_its()
    {
        var world = await SetUpAsync();
        var type = await CreateAsync(world, Types, new { name = AdminNames.Name("Type") });
        var picture = await UploadAsync(world, Uploads, "picture", "logo.png", Png);
        var document = await UploadAsync(world, Uploads, "document", "licence.pdf", Pdf);

        var supplier = await SupplierAsync(world, new
        {
            code = Code(),
            name = "With files",
            activeFrom = Since,
            pictureFileId = picture,
            documents = new[] { new { documentTypeId = type.Id(), fileId = document, expiryDate = "2027-01-31", remarks = "Renew" } },
        });

        supplier.GetProperty("picture").Text("fileName").ShouldBe("logo.png");
        var row = Rows(supplier, "documents").Single();
        row.Text("expiryDate").ShouldBe("2027-01-31");

        using var shown = await world.Person.GetAsync($"{At(supplier.Id())}/picture", world.Company, world.First);
        shown.StatusCode.ShouldBe(HttpStatusCode.OK);
        shown.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        using var downloaded = await world.Person.GetAsync($"{At(supplier.Id())}/documents/{row.Id().ToString(CultureInfo.InvariantCulture)}/file", world.Company, world.First);
        downloaded.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        (await downloaded.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(Pdf);

        var customersPicture = await UploadAsync(world, CustomerUploads, "picture", "logo.png", Png);
        await RefusedAsync(world, new { code = Code(), name = "Borrowed", activeFrom = Since, pictureFileId = customersPicture }, "supplier.file_unavailable");
    }

    [Fact]
    public async Task Looking_at_suppliers_does_not_let_a_person_change_them()
    {
        var world = await SetUpAsync();
        var reader = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Basic.Suppliers.Supplier.View);
        reader.UseCompany(world.Company);
        reader.AddBranch(world.Company, world.First);

        using var list = await reader.GetAsync(Url, world.Company, world.First);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var create = await reader.PostAsync(Url, new { code = Code(), name = "No", activeFrom = Since }, world.Company, world.First);
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var next = await reader.GetAsync($"{Url}/next-code", world.Company, world.First);
        next.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
