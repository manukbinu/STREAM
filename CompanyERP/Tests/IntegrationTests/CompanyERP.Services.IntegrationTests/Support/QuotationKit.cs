using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests.Support;

internal sealed record QuotationSupplier(long Id, string Code, string Name, string Mail);

/// <summary>What a customer's RFQ says that no supplier is asked: who buys, where it is delivered to, and the customer's own numbers of its lines and materials.</summary>
internal sealed record CustomerSide(string BuyerName, string BuyerMail, string Place);

/// <summary>
/// A company as the tests of suppliers' quotations need one: two branches, a customer, three items and two suppliers. The first item is supplied by both suppliers, the second by the first only and the
/// third by the second only, so what each is asked is not the same and neither is asked everything.
/// </summary>
/// <param name="Buyer">A real person of Identity who may send enquiries and do everything with suppliers' quotations.</param>
internal sealed record QuotationWorld(
    PlatformFixture Platform,
    AdminPerson Creator,
    AdminPerson Approver,
    AdminPerson Buyer,
    long Company,
    long Branch,
    long OtherBranch,
    long Customer,
    long Unit,
    long OtherUnit,
    long Role,
    string RoleName,
    QuotationSupplier One,
    QuotationSupplier Two,
    long ItemOfBoth,
    long ItemOfOne,
    long ItemOfTwo);

internal static class QuotationKit
{
    public const string Quotations = "/api/v1/operations/supplier-quotations";
    public const string Uploads = "/api/v1/operations/supplier-quotation-files";
    public const string Rfqs = "/api/v1/operations/rfqs";
    public const string RfqSettings = "/api/v1/operations/rfq-settings";
    public const string Notifications = "/api/v1/me/notifications";
    public const string Suppliers = "/api/v1/operations/suppliers";
    private const string Customers = "/api/v1/operations/customers";
    private const string Units = "/api/v1/procurement/units-of-measure";
    private const string Items = "/api/v1/procurement/items";

    public const string CustomerName = "Gulf Gas Operations";
    public const string CustomerRfqNumber = "6000158172";

    /// <summary>What nobody reads of a supplier in an RFQ or a quotation: how to reach it, and who works there. Its ID and name are shown (docs/adr/0068).</summary>
    public static readonly string[] SecretWords = ["sales@secret-trading.example", "secret-trading", "buyer@hidden-supplies.example", "hidden-supplies", "Buyer Person", "+971 4 555 0100"];

    public static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    /// <summary>Everything that can be done with suppliers' quotations, and nothing else.</summary>
    public static string[] Quoting()
    {
        var page = PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Page;
        return [.. Records(page), $"{page}.export", $"{page}.print"];
    }

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page),
        PermissionCodes.Operations.Settings.RfqSettings.Rfqs.View,
        PermissionCodes.Operations.Settings.RfqSettings.Rfqs.Edit,
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Records(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Page),
    ];

    public static async Task<QuotationWorld> SetUpAsync(PlatformFixture platform)
    {
        var creator = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await creator.MakeCompanyAsync()).Id();
        creator.UseCompany(company);
        var branch = (await creator.MakeBranchAsync(company)).Id();
        var otherBranch = (await creator.MakeBranchAsync(company)).Id();
        var (role, roleName) = await RoleAsync(platform);

        var approver = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        approver.UseCompany(company);
        approver.AddBranch(company, branch);
        approver.HoldRole(role);

        var buyer = await AdminPerson.ForUserAsync(
            platform,
            await TestAccounts.CreateUserAsync(platform.Identity.Services),
            [PermissionCodes.Operations.Activity.Rfqs.Rfq.View, PermissionCodes.Operations.Activity.Rfqs.Rfq.Send, .. Quoting()]);
        buyer.UseCompany(company);
        buyer.AddBranch(company, branch);

        var nobody = new QuotationSupplier(0, string.Empty, string.Empty, string.Empty);
        var world = new QuotationWorld(platform, creator, approver, buyer, company, branch, otherBranch, 0, 0, 0, role, roleName, nobody, nobody, 0, 0, 0);

        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = CustomerName });
        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        var otherUnit = await CreateAsync(world, Units, new { code = "SET", name = "Set" });
        var shared = await MakerKit.MakeAsync(creator, company, branch, "Shared Maker");
        var first = await MakerKit.MakeAsync(creator, company, branch, "First Maker");
        var second = await MakerKit.MakeAsync(creator, company, branch, "Second Maker");
        var one = await CreateAsync(world, Suppliers, new
        {
            code = AdminNames.Code("SUP"),
            name = "Secret Trading LLC",
            activeFrom = "2026-01-01",
            email = "sales@secret-trading.example",
            phone = "+971 4 555 0100",
            manufacturerIds = new[] { shared.Id(), first.Id() },
        });
        var two = await CreateAsync(world, Suppliers, new
        {
            code = AdminNames.Code("SUP"),
            name = "Hidden Supplies FZE",
            activeFrom = "2026-01-01",
            manufacturerIds = new[] { shared.Id(), second.Id() },
            contacts = new[] { new { name = "Buyer Person", email = "buyer@hidden-supplies.example" } },
        });
        var ofBoth = await ItemAsync(world, "Breather", unit.Id(), shared.Id());
        var ofOne = await ItemAsync(world, "Relief valve", unit.Id(), first.Id());
        var ofTwo = await ItemAsync(world, "Gasket", unit.Id(), second.Id());

        world = world with
        {
            Customer = customer.Id(),
            Unit = unit.Id(),
            OtherUnit = otherUnit.Id(),
            One = new QuotationSupplier(one.Id(), one.Text("code")!, one.Text("name")!, "sales@secret-trading.example"),
            Two = new QuotationSupplier(two.Id(), two.Text("code")!, two.Text("name")!, "buyer@hidden-supplies.example"),
            ItemOfBoth = ofBoth,
            ItemOfOne = ofOne,
            ItemOfTwo = ofTwo,
        };

        await ChooseRolesAsync(world, approver: role);
        return world;
    }

    /// <summary>A role that really exists in Identity, by its id and name.</summary>
    public static async Task<(long Id, string Name)> RoleAsync(PlatformFixture platform)
    {
        var code = await TestAccounts.CreateRoleAsync(platform.Identity.Services);
        await using var scope = platform.Identity.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await db.Roles.SingleAsync(candidate => candidate.Code == code, Ct);
        return (role.Id, role.Name);
    }

    /// <summary>Says who approves RFQs and, when they are given, which roles are told of a supplier's quotation.</summary>
    public static async Task<JsonElement> ChooseRolesAsync(QuotationWorld world, long? approver, long[]? told = null)
    {
        var current = await ReadAsync(world.Creator, world, RfqSettings);
        using var response = await world.Creator.PutAsync(RfqSettings, new { approverRoleId = approver, quotationRoleIds = told, version = current.Version() }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>A person of the tests who works in the company's first branch with these rights and no others.</summary>
    public static async Task<AdminPerson> PersonAsync(QuotationWorld world, params string[] permissions)
    {
        var person = await AdminPerson.CreateAsync(world.Platform, permissions);
        person.UseCompany(world.Company, allBranches: false);
        person.AddBranch(world.Company, world.Branch);
        return person;
    }

    private static async Task<long> ItemAsync(QuotationWorld world, string name, long unit, long manufacturer) =>
        (await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name, unitId = unit, manufacturers = new[] { new { manufacturerId = manufacturer } } })).Id();

    // ---- RFQs ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>An RFQ of three lines: ten of the item both supply, four of the first supplier's and two of the second's.</summary>
    public static async Task<JsonElement> DraftRfqAsync(QuotationWorld world, string? title = null, string? specification = null, long? branch = null, CustomerSide? side = null)
    {
        using var response = await world.Creator.PostAsync(
            Rfqs,
            new
            {
                customerId = world.Customer,
                customerRfqNumber = CustomerRfqNumber,
                title = title ?? "Transformers",
                currency = "USD",
                incoterm = "DDU",
                incotermPlace = side?.Place,
                buyerName = side?.BuyerName,
                buyerEmail = side?.BuyerMail,
                lines = new object[]
                {
                    new { description = "BREATHER, OLTC", quantity = 10, itemId = world.ItemOfBoth, unitId = world.Unit, specification, requiredDate = "2027-03-01", customerLineReference = Own("00010"), customerMaterialNumber = Own("7000451") },
                    new { description = "VALVE, RELIEF, 36", quantity = 4, itemId = world.ItemOfOne, unitId = world.Unit, customerLineReference = Own("00020"), customerMaterialNumber = Own("7000452") },
                    new { description = "GASKET, FLANGE", quantity = 2, itemId = world.ItemOfTwo, unitId = world.Unit, customerLineReference = Own("00030"), customerMaterialNumber = Own("7000453") },
                },
            },
            world.Company,
            branch ?? world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();

        string? Own(string number) => side is null ? null : number;
    }

    public static async Task<JsonElement> ApprovedRfqAsync(QuotationWorld world, string? title = null, string? specification = null, long? branch = null, CustomerSide? side = null)
    {
        var rfq = await DraftRfqAsync(world, title, specification, branch, side);
        var works = branch ?? world.Branch;
        world.Approver.AddBranch(world.Company, works);
        using var submitted = await world.Creator.PostAsync($"{At(Rfqs, rfq.Id())}/submit", new { version = rfq.Version() }, world.Company, works);
        submitted.StatusCode.ShouldBe(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync(Ct));
        using var approved = await world.Approver.PostAsync($"{At(Rfqs, rfq.Id())}/approve", null, world.Company, works);
        approved.StatusCode.ShouldBe(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(Ct));
        return await approved.ReadJsonAsync();
    }

    public static string Enquiries(long rfq) => $"{At(Rfqs, rfq)}/enquiries";

    /// <summary>Where the enquiry of a supplier is sent.</summary>
    public static string SendingOf(long rfq, JsonElement plan, QuotationSupplier supplier) =>
        $"{Enquiries(rfq)}/{SupplierOf(plan, supplier).GetProperty("enquiryId").GetInt64().ToString(CultureInfo.InvariantCulture)}/send";

    /// <summary>Plans the enquiry of the RFQ for these suppliers, everything each supplies, in the usual words, and sends nothing yet.</summary>
    public static async Task<JsonElement> PlanEnquiriesAsync(QuotationWorld world, long rfq, params QuotationSupplier[] suppliers)
    {
        var plan = await ReadAsync(world.Buyer, world, Enquiries(rfq));
        var choices = suppliers.Select(supplier => SupplierOf(plan, supplier)).Select(offered => new
        {
            supplierId = offered.GetProperty("supplierId").GetInt64(),
            lineIds = offered.GetProperty("lines").EnumerateArray().Select(line => line.GetProperty("rfqLineId").GetInt64()).ToArray(),
        }).ToArray();
        using var saved = await world.Buyer.PutAsync(Enquiries(rfq), new { version = plan.Version(), subject = plan.Text("subject"), body = plan.Text("body"), replyBy = "2027-01-20", suppliers = choices }, world.Company, world.Branch);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        return await saved.ReadJsonAsync();
    }

    /// <summary>Sends the enquiry of the RFQ to these suppliers, everything each supplies, in the usual words; answers the plan as it then is.</summary>
    public static async Task<JsonElement> SendEnquiriesAsync(QuotationWorld world, long rfq, params QuotationSupplier[] suppliers)
    {
        var plan = await PlanEnquiriesAsync(world, rfq, suppliers);
        foreach (var supplier in suppliers)
        {
            using var sent = await world.Buyer.PostAsync(SendingOf(rfq, plan, supplier), new { acknowledgeWarnings = true }, world.Company, world.Branch);
            sent.StatusCode.ShouldBe(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync(Ct));
            plan = await sent.ReadJsonAsync();
        }

        return plan;
    }

    public static JsonElement SupplierOf(JsonElement plan, QuotationSupplier supplier) =>
        plan.GetProperty("suppliers").EnumerateArray().Single(offered => offered.Text("supplierCode") == supplier.Code);

    // ---- Quotations ------------------------------------------------------------------------------------------------------------------------

    /// <summary>Puts one in by hand, with these prices for the RFQ's lines in their order (null for no answer).</summary>
    public static async Task<JsonElement> AddAsync(QuotationWorld world, JsonElement rfq, QuotationSupplier supplier, params decimal?[] prices)
    {
        var draft = await ReadAsync(world.Buyer, world, $"{Quotations}/draft?rfqId={rfq.Id()}&supplierId={supplier.Id}");
        var lines = draft.GetProperty("lines").EnumerateArray()
            .Select((line, at) => new { rfqLineId = line.GetProperty("rfqLineId").GetInt64(), unitPrice = at < prices.Length ? prices[at] : null, currency = at < prices.Length && prices[at] is not null ? "USD" : null })
            .ToArray();
        using var response = await world.Buyer.PostAsync(Quotations, new { rfqId = rfq.Id(), supplierId = supplier.Id, lines }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static Task<JsonElement> QuotationAsync(QuotationWorld world, long id) => ReadAsync(world.Buyer, world, At(Quotations, id));

    public static JsonElement VersionOf(JsonElement quotation, int number) =>
        quotation.GetProperty("versions").EnumerateArray().Single(version => version.GetProperty("number").GetInt32() == number);

    public static JsonElement[] LinesOf(JsonElement version) => [.. version.GetProperty("lines").EnumerateArray()];

    /// <summary>The lines of a version as a revision asks them again, unchanged: what the window sends when nothing was touched.</summary>
    public static List<Dictionary<string, object?>> Again(JsonElement version) =>
    [
        .. LinesOf(version).Select(line => new Dictionary<string, object?>
        {
            ["number"] = line.GetProperty("number").GetInt32(),
            ["description"] = line.Text("description"),
            ["specification"] = line.Text("specification"),
            ["manufacturerName"] = line.Text("manufacturerName"),
            ["partNumber"] = line.Text("partNumber"),
            ["quantity"] = line.GetProperty("quantity").GetDecimal(),
            ["unitId"] = line.IsNull("unitId") ? null : line.GetProperty("unitId").GetInt64(),
            ["requiredDate"] = line.Text("requiredDate"),
        }),
    ];

    /// <summary>Asks the supplier again, as the window does: from the draft, with these lines, and the other terms unless they are given.</summary>
    public static async Task<HttpResponseMessage> ReviseAsync(
        QuotationWorld world,
        JsonElement quotation,
        IEnumerable<object> lines,
        bool send = false,
        string? body = null,
        string? replyBy = null,
        string? currency = "USD",
        string? deliveryTerms = "DDU",
        QuotationSupplier[]? also = null,
        AdminPerson? by = null,
        bool acknowledge = false)
    {
        var after = quotation.GetProperty("latestRevision").GetInt32();
        return await (by ?? world.Buyer).PostAsync(
            $"{At(Quotations, quotation.Id())}/revisions",
            new
            {
                after,
                send,
                subject = $"Revision {after + 1} of request for quotation {quotation.Text("rfqNumber")}",
                body = body ?? $"Please quote again, revision {after + 1}.",
                replyBy,
                currency,
                deliveryTerms,
                lines,
                alsoSupplierIds = also?.Select(supplier => supplier.Id).ToArray(),
                acknowledgeWarnings = acknowledge,
            },
            world.Company,
            world.Branch);
    }

    public static async Task<JsonElement> RevisedAsync(Task<HttpResponseMessage> revising)
    {
        using var response = await revising;
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    // ---- Asking ----------------------------------------------------------------------------------------------------------------------------

    public static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    public static async Task<JsonElement> ReadAsync(AdminPerson person, QuotationWorld world, string url)
    {
        using var response = await person.GetAsync(url, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> CreateAsync(QuotationWorld world, string url, object body)
    {
        using var response = await world.Creator.PostAsync(url, body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static async Task<HttpResponseMessage> UploadAsync(QuotationWorld world, string name, byte[] content, AdminPerson? by = null)
    {
        using var client = world.Platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Uploads);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", (by ?? world.Buyer).Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(ErpHeaders.BranchId, world.Branch.ToString(CultureInfo.InvariantCulture));
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", name }, { new StringContent("document"), "purpose" } };
        return await client.SendAsync(request, Ct);
    }

    /// <summary>Everything a person can read in a sheet or a PDF, cell by cell and line by line.</summary>
    public static async Task<List<string>> TextOfAsync(EmailAttachment file)
    {
        var loaded = await LoadAsync(file.FileName, file.ContentType, file.Content);
        return
        [
            .. loaded.Sheets.SelectMany(sheet => sheet.Rows.SelectMany(row => row.Select(cell => cell.Text))).Where(text => !string.IsNullOrEmpty(text)),
            .. loaded.Pages.SelectMany(page => page.Lines),
        ];
    }

    public static async Task<SourceDocument> LoadAsync(string name, string type, byte[] content)
    {
        var loaded = await new SourceDocumentLoader().LoadAsync(name, type, content, Ct);
        loaded.IsSuccess.ShouldBeTrue();
        return loaded.Value;
    }
}
