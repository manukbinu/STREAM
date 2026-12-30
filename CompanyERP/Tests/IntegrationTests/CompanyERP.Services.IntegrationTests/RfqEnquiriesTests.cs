using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The enquiries of an approved RFQ to its suppliers (docs/adr/0049, 0066), through real HTTP on the real databases, with Administration asking the real Identity to send from the organization's mailbox:
/// who the RFQ can be sent to (each supplier by its ID and name, nothing else), what is saved and what each supplier is sent (only its own items, in an Excel file and a PDF, with nothing about the
/// customer), that it leaves from the one mailbox whoever sends, with a reference to find the answer by, and happens once, what a refusal looks like, and that no supplier's address is anywhere an RFQ is
/// shown, and neither its address nor its name in the log.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class RfqEnquiriesTests(PlatformFixture platform) : IAsyncLifetime
{
    private const string Rfqs = "/api/v1/operations/rfqs";
    private const string Settings = "/api/v1/operations/rfq-settings";
    private const string Customers = "/api/v1/operations/customers";
    private const string Suppliers = "/api/v1/operations/suppliers";
    private const string Units = "/api/v1/procurement/units-of-measure";
    private const string Items = "/api/v1/procurement/items";

    private const string CustomerName = "Gulf Gas Operations";
    private const string CustomerRfqNumber = "6000158172";
    private const string BuyerName = "Ahmed Al Buyer";
    private const string SecretName = "Secret Trading LLC";
    private const string SecretMail = "sales@secret-trading.example";
    private const string HiddenName = "Hidden Supplies FZE";
    private const string HiddenContactMail = "buyer@hidden-supplies.example";

    public async ValueTask InitializeAsync()
    {
        await MailTestKit.ClearOrganizationAsync();
        platform.Delivery.Reset();
    }

    public async ValueTask DisposeAsync()
    {
        await MailTestKit.ClearOrganizationAsync();
        platform.Delivery.Reset();
    }

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page),
        PermissionCodes.Operations.Settings.RfqSettings.Rfqs.View,
        PermissionCodes.Operations.Settings.RfqSettings.Rfqs.Edit,
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Records(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Page),
        .. Records(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Page),
        .. Records(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page),
    ];

    private static string[] Sending() =>
    [
        PermissionCodes.Operations.Activity.Rfqs.Rfq.View,
        PermissionCodes.Operations.Activity.Rfqs.Rfq.Send,
        PermissionCodes.Operations.Basic.Suppliers.Supplier.View,
    ];

    private sealed record Supplier(long Id, string Code);

    private sealed record World(
        AdminPerson Creator,
        AdminPerson Approver,
        AdminPerson Sender,
        string OwnAddress,
        long Company,
        long Branch,
        long Customer,
        string CustomerCode,
        long Unit,
        long Role,
        Supplier One,
        Supplier Two,
        Supplier NoMail,
        long ItemOne,
        long ItemTwo,
        long ItemNobody,
        long ItemNoMail);

    private async Task<World> SetUpAsync()
    {
        await MailTestKit.SendThroughAMailServerAsync(platform);
        var (user, ownAddress, _) = await MailTestKit.PersonWithMailAsync(platform);

        var creator = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await creator.MakeCompanyAsync()).Id();
        creator.UseCompany(company);
        var branch = (await creator.MakeBranchAsync(company)).Id();

        var roleCode = await TestAccounts.CreateRoleAsync(platform.Identity.Services);
        long role;
        await using (var scope = platform.Identity.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CompanyERP.Identity.Infrastructure.Persistence.IdentityDbContext>();
            role = (await db.Roles.SingleAsync(candidate => candidate.Code == roleCode, Ct)).Id;
        }

        var approver = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        approver.UseCompany(company);
        approver.AddBranch(company, branch);
        approver.HoldRole(role);

        var sender = await AdminPerson.ForUserAsync(platform, user, Sending());
        sender.UseCompany(company);
        sender.AddBranch(company, branch);

        var world = new World(creator, approver, sender, ownAddress, company, branch, 0, string.Empty, 0, role, new Supplier(0, string.Empty), new Supplier(0, string.Empty), new Supplier(0, string.Empty), 0, 0, 0, 0);

        var customerCode = AdminNames.Code("CUS");
        var customer = await CreateAsync(world, Customers, new { code = customerCode, name = CustomerName });
        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        var comem = await MakerKit.MakeAsync(creator, company, branch, "COMEM");
        var expo = await MakerKit.MakeAsync(creator, company, branch, "Expo Technologies");
        var third = await MakerKit.MakeAsync(creator, company, branch, "Nowhere Industries");
        var one = await CreateAsync(world, Suppliers, new { code = AdminNames.Code("SUP"), name = SecretName, activeFrom = "2026-01-01", email = SecretMail, manufacturerIds = new[] { comem.Id() } });
        var two = await CreateAsync(world, Suppliers, new { code = AdminNames.Code("SUP"), name = HiddenName, activeFrom = "2026-01-01", manufacturerIds = new[] { expo.Id() }, contacts = new[] { new { name = "Buyer Person", email = HiddenContactMail } } });
        var noMail = await CreateAsync(world, Suppliers, new { code = AdminNames.Code("SUP"), name = "Silent Partners", activeFrom = "2026-01-01", manufacturerIds = new[] { third.Id() } });
        var itemOne = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Breather", unitId = unit.Id(), manufacturers = new[] { new { manufacturerId = comem.Id() } } });
        var itemTwo = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Relief valve", unitId = unit.Id(), manufacturers = new[] { new { manufacturerId = expo.Id() } } });
        var itemNobody = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Gasket", unitId = unit.Id() });
        var itemNoMail = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Bolt", unitId = unit.Id(), manufacturers = new[] { new { manufacturerId = third.Id() } } });

        world = world with
        {
            Customer = customer.Id(),
            CustomerCode = customerCode,
            Unit = unit.Id(),
            One = new Supplier(one.Id(), one.Text("code")!),
            Two = new Supplier(two.Id(), two.Text("code")!),
            NoMail = new Supplier(noMail.Id(), noMail.Text("code")!),
            ItemOne = itemOne.Id(),
            ItemTwo = itemTwo.Id(),
            ItemNobody = itemNobody.Id(),
            ItemNoMail = itemNoMail.Id(),
        };

        var current = await ReadAsync(creator, world, Settings);
        using var chosen = await creator.PutAsync(Settings, new { approverRoleId = role, version = current.Version() }, company, branch);
        chosen.StatusCode.ShouldBe(HttpStatusCode.OK, await chosen.Content.ReadAsStringAsync(Ct));
        return world;
    }

    private static async Task<JsonElement> CreateAsync(World world, string url, object body)
    {
        using var response = await world.Creator.PostAsync(url, body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> ReadAsync(AdminPerson person, World world, string url)
    {
        using var response = await person.GetAsync(url, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static string Enquiries(long rfq) => $"{At(Rfqs, rfq)}/enquiries";

    /// <summary>An RFQ of three lines (one asked of the first supplier, one of the second, one nobody supplies), submitted and approved.</summary>
    private static async Task<JsonElement> ApprovedRfqAsync(World world, string? specification = null, bool withNoMailLine = false, string incoterm = "DDU")
    {
        var lines = new List<object>
        {
            new { description = "BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR", quantity = 1, itemId = world.ItemOne, unitId = world.Unit, specification },
            new { description = "VALVE,RLF,AIR,36,SST", quantity = 2, itemId = world.ItemTwo, unitId = world.Unit },
            new { description = "GASKET,FLANGE,PTFE", quantity = 3, itemId = world.ItemNobody, unitId = world.Unit },
        };
        if (withNoMailLine)
        {
            lines.Add(new { description = "BOLT,M12", quantity = 8, itemId = world.ItemNoMail, unitId = world.Unit });
        }

        var rfq = await CreateAsync(world, Rfqs, new { customerId = world.Customer, customerRfqNumber = CustomerRfqNumber, buyerName = BuyerName, title = "Transformers", currency = "USD", incoterm, lines });
        using var submitted = await world.Creator.PostAsync($"{At(Rfqs, rfq.Id())}/submit", new { version = rfq.Version() }, world.Company, world.Branch);
        submitted.StatusCode.ShouldBe(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync(Ct));
        using var approved = await world.Approver.PostAsync($"{At(Rfqs, rfq.Id())}/approve", null, world.Company, world.Branch);
        approved.StatusCode.ShouldBe(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(Ct));
        return await approved.ReadJsonAsync();
    }

    private static JsonElement SupplierOf(JsonElement plan, string code) => plan.GetProperty("suppliers").EnumerateArray().Single(supplier => supplier.Text("supplierCode") == code);

    private static long[] LineIds(JsonElement supplier, bool onlyIncluded = false) =>
        [.. supplier.GetProperty("lines").EnumerateArray().Where(line => !onlyIncluded || line.GetProperty("included").GetBoolean()).Select(line => line.GetProperty("rfqLineId").GetInt64())];

    private static object Choice(JsonElement supplier, string? subject = null, string? body = null, long[]? lines = null) =>
        new { supplierId = supplier.GetProperty("supplierId").GetInt64(), lineIds = lines ?? LineIds(supplier), subject, body };

    private static async Task<JsonElement> SaveAsync(AdminPerson person, World world, long rfq, JsonElement plan, object[] suppliers, string? subject = null, string? body = null, string? replyBy = "2026-12-20")
    {
        using var response = await person.PutAsync(Enquiries(rfq), new { version = plan.Version(), subject, body, replyBy, suppliers }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> SendAsync(AdminPerson person, World world, long rfq, long enquiry, bool acknowledge = false)
    {
        using var response = await person.PostAsync($"{Enquiries(rfq)}/{enquiry.ToString(CultureInfo.InvariantCulture)}/send", new { acknowledgeWarnings = acknowledge }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> RefusedAsync(AdminPerson person, World world, long rfq, long enquiry, HttpStatusCode status, string code, bool acknowledge = false)
    {
        using var response = await person.PostAsync($"{Enquiries(rfq)}/{enquiry.ToString(CultureInfo.InvariantCulture)}/send", new { acknowledgeWarnings = acknowledge }, world.Company, world.Branch);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<List<string>> TextOfAsync(EmailAttachment? file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var loaded = await new SourceDocumentLoader().LoadAsync(file.FileName, file.ContentType, file.Content, Ct);
        loaded.IsSuccess.ShouldBeTrue();
        return
        [
            .. loaded.Value.Sheets.SelectMany(sheet => sheet.Rows.SelectMany(row => row.Select(cell => cell.Text))).Where(text => !string.IsNullOrEmpty(text)),
            .. loaded.Value.Pages.SelectMany(page => page.Lines),
        ];
    }

    /// <summary>What an RFQ never shows of a supplier: how to reach it, and who works there. Its ID and name are shown (docs/adr/0068).</summary>
    private static readonly string[] SecretWords = [SecretMail, HiddenContactMail, "secret-trading", "hidden-supplies", "Buyer Person"];

    [Fact]
    public async Task A_line_is_asked_of_the_manufacturer_or_supplier_its_document_names_and_the_items_own_suppliers_and_never_of_its_product_group()
    {
        var world = await SetUpAsync();
        var main = await CreateAsync(world, "/api/v1/procurement/product-groups", new { level = "main", number = "34", description = "Instruments" });
        var inGroup = await CreateAsync(world, Suppliers, new { code = AdminNames.Code("SUP"), name = "Group Only", activeFrom = "2026-01-01", email = "group@only.example", productGroupIds = new[] { main.Id() } });
        var picked = await CreateAsync(world, Suppliers, new { code = AdminNames.Code("SUP"), name = "Picked By Hand", activeFrom = "2026-01-01", email = "picked@hand.example" });
        var maker = await MakerKit.MakeAsync(world.Creator, world.Company, world.Branch, "Guided Example", code: "29010420", email: "sales@guided.example");
        var dealer = await CreateAsync(world, Suppliers, new { code = AdminNames.Code("SUP"), name = "Guided Dealer", activeFrom = "2026-01-01", email = "dealer@guided.example", manufacturerIds = new[] { maker.Id() } });

        // The item knows COMEM (the first supplier deals in it) and names one supplier itself.
        var comem = (await ReadAsync(world.Creator, world, At(Items, world.ItemOne))).GetProperty("manufacturers")[0].Id();
        var item = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Lamp", unitId = world.Unit, productGroupId = main.Id(), manufacturers = new[] { new { manufacturerId = comem } }, supplierIds = new[] { picked.Id() } });
        var bare = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Bare lamp", unitId = world.Unit, productGroupId = main.Id() });
        object Line(string description, long itemId, string? manufacturerName = null, string? number = null) => new
        {
            description, quantity = 1, itemId, unitId = world.Unit, manufacturerName, details = number is null ? [] : new[] { new { label = "Manufacturer number", value = number } },
        };

        var rfq = await CreateAsync(world, Rfqs, new
        {
            customerId = world.Customer,
            lines = new[]
            {
                Line("Named in the document", item.Id(), "guided  example"),
                Line("Named by its number", item.Id(), "Written another way", $"00{maker.Text("code")} -GUIDED"),
                Line("A supplier that makes nothing", item.Id(), "Guided Dealer"),
                Line("A name nobody has", item.Id(), "Nobody We Know"),
                Line("No name", item.Id()),
                Line("No name and nobody on the item", bare.Id()),
                Line("Only the document says who", bare.Id(), "Guided Example"),
            },
        });

        string[] Codes(params string?[] codes) => [.. codes.Select(code => code!).Order(StringComparer.OrdinalIgnoreCase)];
        var expected = new (string? Basis, string[] Codes)[]
        {
            ("several", Codes(maker.Text("code"), dealer.Text("code"), picked.Text("code"))),
            ("several", Codes(maker.Text("code"), dealer.Text("code"), picked.Text("code"))),
            ("several", Codes(dealer.Text("code"), picked.Text("code"))),
            ("several", Codes(world.One.Code, picked.Text("code"))),
            ("several", Codes(world.One.Code, picked.Text("code"))),
            (null, []),
            ("manufacturer", Codes(maker.Text("code"), dealer.Text("code"))),
        };
        var lines = rfq.GetProperty("lines").EnumerateArray().ToList();
        for (var position = 0; position < expected.Length; position++)
        {
            var asked = lines[position].GetProperty("suppliers");
            asked.Text("basis").ShouldBe(expected[position].Basis, lines[position].Text("description"));
            asked.GetProperty("suppliers").EnumerateArray().Select(supplier => supplier.Text("code")!).ShouldBe(expected[position].Codes, lines[position].Text("description"));
            asked.PropertyNames().Order(StringComparer.Ordinal).ShouldBe(["basis", "manufacturerSupplierIds", "suppliers"]);
        }

        // The window of a line that is not saved is told the same.
        var chosen = await ReadAsync(world.Creator, world, $"{At($"{Rfqs}/item-suppliers", item.Id())}?manufacturerName=Guided%20Example");
        chosen.GetProperty("suppliers").EnumerateArray().Select(supplier => supplier.Text("code")!).ShouldBe(expected[0].Codes);
        var byNumber = await ReadAsync(world.Creator, world, $"{At($"{Rfqs}/item-suppliers", item.Id())}?manufacturerNumber={maker.Text("code")}");
        byNumber.GetProperty("suppliers").EnumerateArray().Select(supplier => supplier.Text("code")!).ShouldBe(expected[0].Codes);

        // And so is the plan the enquiries are sent from, line by line, each supplier with why it is asked.
        using (var submitted = await world.Creator.PostAsync($"{At(Rfqs, rfq.Id())}/submit", new { version = rfq.Version() }, world.Company, world.Branch))
        {
            submitted.StatusCode.ShouldBe(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync(Ct));
        }

        using (var approved = await world.Approver.PostAsync($"{At(Rfqs, rfq.Id())}/approve", null, world.Company, world.Branch))
        {
            approved.StatusCode.ShouldBe(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(Ct));
        }

        var plan = await ReadAsync(world.Creator, world, Enquiries(rfq.Id()));
        plan.GetProperty("suppliers").EnumerateArray().ShouldNotContain(supplier => supplier.Text("supplierCode") == inGroup.Text("code"));
        IEnumerable<(int, string?)> Why(string code) => SupplierOf(plan, code).GetProperty("lines").EnumerateArray().Select(line => (line.GetProperty("lineNumber").GetInt32(), line.Text("basis")));
        Why(maker.Text("code")!).ShouldBe([(1, "manufacturer_self"), (2, "manufacturer_self"), (7, "manufacturer_self")]);
        Why(dealer.Text("code")!).ShouldBe([(1, "manufacturer"), (2, "manufacturer"), (3, "document"), (7, "manufacturer")]);
        Why(picked.Text("code")!).ShouldBe([(1, "item"), (2, "item"), (3, "item"), (4, "item"), (5, "item")]);
        Why(world.One.Code).ShouldBe([(4, "manufacturer"), (5, "manufacturer")]);
        plan.GetProperty("uncovered").EnumerateArray().Select(line => (line.GetProperty("lineNumber").GetInt32(), line.Text("reason"))).ShouldBe([(6, "no_supplier")]);

        // The manufacturer the document names is still the one it names when it is switched off: it is not asked, its dealers are, and the item's own manufacturer does not take its place.
        using (var off = await world.Creator.PostAsync($"{At(Suppliers, maker.Id())}/deactivate", new { reason = "Closed" }, world.Company, world.Branch))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));
        }

        (await ReadAsync(world.Creator, world, At(Rfqs, rfq.Id()))).GetProperty("lines")[0].GetProperty("suppliers").GetProperty("suppliers").EnumerateArray()
            .Select(supplier => supplier.Text("code")!).ShouldBe(Codes(dealer.Text("code"), picked.Text("code")));
    }

    private const string Certificates = "/api/v1/procurement/product-certificates";

    [Fact]
    public async Task The_certificates_a_line_asks_for_reach_the_supplier_with_their_code_name_and_description_and_never_their_remarks()
    {
        var world = await SetUpAsync();
        var ce = await CreateAsync(world, Certificates, new { code = "CE", name = "CE marking", description = "Declaration of conformity with the delivery.", remarks = "Chase the factory for this." });
        var tag = await CreateAsync(world, Certificates, new { code = "GULF", name = "Gulf Gas Operations approval" });
        var rfq = await CreateAsync(world, Rfqs, new
        {
            customerId = world.Customer,
            customerRfqNumber = CustomerRfqNumber,
            currency = "USD",
            incoterm = "DDU",
            lines = new[] { new { description = "BREATHER, OLTC", quantity = 1, itemId = world.ItemOne, unitId = world.Unit, certificateIds = new[] { ce.Id(), tag.Id() } } },
        });
        using (var submitted = await world.Creator.PostAsync($"{At(Rfqs, rfq.Id())}/submit", new { version = rfq.Version() }, world.Company, world.Branch))
        {
            submitted.StatusCode.ShouldBe(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync(Ct));
        }

        using (var approved = await world.Approver.PostAsync($"{At(Rfqs, rfq.Id())}/approve", null, world.Company, world.Branch))
        {
            approved.StatusCode.ShouldBe(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(Ct));
        }

        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        var supplier = SupplierOf(plan, world.One.Code);
        supplier.GetProperty("lines")[0].GetProperty("certificateCodes").EnumerateArray().Select(code => code.GetString()).ShouldBe(["CE", "GULF"]);
        supplier.GetProperty("warnings").EnumerateArray().Select(warning => warning.Text("where"))
            .ShouldContain("Line 1, certificate GULF", "a certificate that names the customer is warned about like any other words that go to a supplier");

        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(supplier)]);
        await SendAsync(world.Sender, world, rfq.Id(), SupplierOf(plan, world.One.Code).GetProperty("enquiryId").GetInt64(), acknowledge: true);
        var delivered = platform.Delivery.From(MailTestKit.OrganizationAddress).ShouldHaveSingleItem();
        var excel = string.Join('\n', await TextOfAsync(delivered.Message.Attachments.Single(file => file.FileName.EndsWith(".xlsx", StringComparison.Ordinal))));
        var pdf = string.Join(' ', await TextOfAsync(delivered.Message.Attachments.Single(file => file.FileName.EndsWith(".pdf", StringComparison.Ordinal))));

        excel.ShouldContain("Certificates required");
        excel.ShouldContain("CE — CE marking: Declaration of conformity with the delivery.");
        pdf.ShouldContain("Declaration", Case.Insensitive);
        foreach (var text in new[] { excel, pdf, delivered.Message.Body })
        {
            text.ShouldNotContain("Chase the factory", Case.Insensitive, "the remarks are the company's own");
        }
    }

    // ---- the plan --------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_plan_offers_each_supplier_by_its_ID_and_name_with_the_lines_it_supplies_and_lists_what_nobody_supplies()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);

        using var response = await world.Sender.GetAsync(Enquiries(rfq.Id()), world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var text = await response.Content.ReadAsStringAsync(Ct);
        var plan = JsonDocument.Parse(text).RootElement;

        plan.GetProperty("isOpen").GetBoolean().ShouldBeTrue();
        plan.GetProperty("canSend").GetBoolean().ShouldBeTrue();
        plan.Text("rfqStatus").ShouldBe("approved");
        plan.Text("subject")!.ShouldContain(rfq.Text("number")!);
        plan.Text("subject").ShouldBe($"Request for quotation {rfq.Text("number")}");
        plan.Text("body")!.ShouldContain("as soon as possible");
        plan.GetProperty("hasSavedText").GetBoolean().ShouldBeFalse();

        var suppliers = plan.GetProperty("suppliers").EnumerateArray().ToList();
        suppliers.Select(supplier => supplier.Text("supplierCode")).ShouldBe([.. new[] { world.One.Code, world.Two.Code }.Order(StringComparer.OrdinalIgnoreCase)]);
        var first = SupplierOf(plan, world.One.Code);
        first.Text("status").ShouldBe("not_planned");
        first.GetProperty("canBeSent").GetBoolean().ShouldBeTrue();
        first.GetProperty("lines").EnumerateArray().Select(line => line.GetProperty("lineNumber").GetInt32()).ShouldBe([1]);
        first.GetProperty("lines")[0].Text("basis").ShouldBe("manufacturer");
        first.GetProperty("lines")[0].GetProperty("included").GetBoolean().ShouldBeTrue("what a supplier supplies is asked of it unless the person leaves it out");
        SupplierOf(plan, world.Two.Code).GetProperty("lines").EnumerateArray().Select(line => line.GetProperty("lineNumber").GetInt32()).ShouldBe([2]);

        var uncovered = plan.GetProperty("uncovered").EnumerateArray().Single();
        (uncovered.GetProperty("lineNumber").GetInt32(), uncovered.Text("reason")).ShouldBe((3, "no_supplier"));

        // A supplier is shown by its ID and name: not its address, not its contacts'.
        first.Text("supplierName").ShouldBe(SecretName);
        SupplierOf(plan, world.Two.Code).Text("supplierName").ShouldBe(HiddenName);

        // And the RFQ itself, which also shows the suppliers of its lines, says the same.
        var read = await (await world.Sender.GetAsync(At(Rfqs, rfq.Id()), world.Company, world.Branch)).Content.ReadAsStringAsync(Ct);
        read.ShouldContain(SecretName);
        foreach (var secret in SecretWords)
        {
            text.ShouldNotContain(secret, Case.Insensitive);
            read.ShouldNotContain(secret, Case.Insensitive);
        }
    }

    [Fact]
    public async Task A_manufacturer_that_can_be_written_to_is_offered_as_a_supplier_of_its_own_items_with_a_basis_of_its_own_and_one_that_cannot_is_not()
    {
        var world = await SetUpAsync();
        var mailable = await MakerKit.MakeAsync(world.Creator, world.Company, world.Branch, "Mailable Maker Incorporated", email: "mailable@maker.example");
        var silent = await MakerKit.MakeAsync(world.Creator, world.Company, world.Branch, "Silent Maker Incorporated");
        var pump = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Pump", unitId = world.Unit, manufacturers = new[] { new { manufacturerId = mailable.Id() } } });
        var seal = await CreateAsync(world, Items, new { code = AdminNames.Code("ITM"), name = "Seal", unitId = world.Unit, manufacturers = new[] { new { manufacturerId = silent.Id() } } });
        var rfq = await CreateAsync(world, Rfqs, new
        {
            customerId = world.Customer,
            customerRfqNumber = CustomerRfqNumber,
            title = "Pumps",
            lines = new object[]
            {
                new { description = "PUMP, CENTRIFUGAL", quantity = 1, itemId = pump.Id(), unitId = world.Unit },
                new { description = "SEAL, MECHANICAL", quantity = 2, itemId = seal.Id(), unitId = world.Unit },
            },
        });
        using (var submitted = await world.Creator.PostAsync($"{At(Rfqs, rfq.Id())}/submit", new { version = rfq.Version() }, world.Company, world.Branch))
        {
            submitted.StatusCode.ShouldBe(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync(Ct));
        }

        using (var approved = await world.Approver.PostAsync($"{At(Rfqs, rfq.Id())}/approve", null, world.Company, world.Branch))
        {
            approved.StatusCode.ShouldBe(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(Ct));
        }

        using var response = await world.Sender.GetAsync(Enquiries(rfq.Id()), world.Company, world.Branch);
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        var plan = JsonDocument.Parse(text).RootElement;

        // The manufacturer with an address is offered its own item, as itself.
        var offered = plan.GetProperty("suppliers").EnumerateArray().Single();
        offered.Text("supplierCode").ShouldBe(mailable.Text("code"));
        offered.Text("supplierName").ShouldBe("Mailable Maker Incorporated");
        offered.GetProperty("canBeSent").GetBoolean().ShouldBeTrue();
        var line = offered.GetProperty("lines").EnumerateArray().Single();
        (line.GetProperty("lineNumber").GetInt32(), line.Text("basis")).ShouldBe((1, "manufacturer_self"));

        // The one without an address is not asked itself, so nobody supplies its item.
        var uncovered = plan.GetProperty("uncovered").EnumerateArray().Single();
        (uncovered.GetProperty("lineNumber").GetInt32(), uncovered.Text("reason")).ShouldBe((2, "no_supplier"));

        // The one that is not asked is not mentioned, and no address leaves the server.
        foreach (var secret in new[] { "Silent Maker", "mailable@maker.example" })
        {
            text.ShouldNotContain(secret, Case.Insensitive);
        }

        // The RFQ's own lines say who they are asked of the same way.
        using var read = await world.Sender.GetAsync(At(Rfqs, rfq.Id()), world.Company, world.Branch);
        var readText = await read.Content.ReadAsStringAsync(Ct);
        read.StatusCode.ShouldBe(HttpStatusCode.OK, readText);
        var asked = JsonDocument.Parse(readText).RootElement.GetProperty("lines").EnumerateArray().First().GetProperty("suppliers");
        asked.Text("basis").ShouldBe("manufacturer_self");
        asked.GetProperty("suppliers").EnumerateArray().Select(supplier => supplier.Text("code")).ShouldBe([mailable.Text("code")]);
        asked.GetProperty("manufacturerSupplierIds").EnumerateArray().Select(id => id.GetInt64()).ShouldBe([mailable.Id()]);
        asked.GetProperty("suppliers").EnumerateArray().Select(supplier => supplier.Text("name")).ShouldBe(["Mailable Maker Incorporated"]);
        readText.ShouldNotContain("mailable@maker.example", Case.Insensitive);
    }

    [Fact]
    public async Task Before_the_RFQ_is_approved_nothing_can_be_planned_or_sent()
    {
        var world = await SetUpAsync();
        var draft = await CreateAsync(world, Rfqs, new { customerId = world.Customer, lines = new object[] { new { description = "Valve", quantity = 1, itemId = world.ItemOne, unitId = world.Unit } } });

        var plan = await ReadAsync(world.Sender, world, Enquiries(draft.Id()));
        plan.GetProperty("isOpen").GetBoolean().ShouldBeFalse();
        plan.GetProperty("suppliers").GetArrayLength().ShouldBe(0);

        using var saved = await world.Sender.PutAsync(Enquiries(draft.Id()), new { version = plan.Version(), subject = "x", body = "y", suppliers = Array.Empty<object>() }, world.Company, world.Branch);
        await saved.ProblemAsync(HttpStatusCode.Conflict, "rfq.not_open_for_enquiries");
    }

    [Fact]
    public async Task What_a_person_may_do_is_what_they_were_given()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var viewer = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        viewer.UseCompany(world.Company);
        viewer.AddBranch(world.Company, world.Branch);
        var plan = await ReadAsync(viewer, world, Enquiries(rfq.Id()));
        plan.GetProperty("canSend").GetBoolean().ShouldBeFalse();

        using (var saved = await viewer.PutAsync(Enquiries(rfq.Id()), new { version = plan.Version(), subject = plan.Text("subject"), body = plan.Text("body"), suppliers = Array.Empty<object>() }, world.Company, world.Branch))
        {
            await saved.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using var nobody = await world.Approver.GetAsync(Enquiries(rfq.Id()), world.Company, world.Branch);
        nobody.StatusCode.ShouldBe(HttpStatusCode.OK, "viewing the RFQ is enough to read what would be sent");

        var stranger = await AdminPerson.CreateAsync(platform);
        stranger.UseCompany(world.Company);
        stranger.AddBranch(world.Company, world.Branch);
        using var refused = await stranger.GetAsync(Enquiries(rfq.Id()), world.Company, world.Branch);
        await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    // ---- saving ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_plan_is_saved_with_its_own_words_for_a_supplier_and_what_is_left_out_is_not_asked()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        var number = rfq.Text("number")!;

        var saved = await ActivityWatch.DuringAsync(platform, async () =>
        {
            plan = await SaveAsync(
                world.Sender,
                world,
                rfq.Id(),
                plan,
                [Choice(SupplierOf(plan, world.One.Code)), Choice(SupplierOf(plan, world.Two.Code), subject: $"Urgent: {number}", body: "Special words for this one.")],
                subject: $"Quotation wanted, {number}",
                body: "Common words.");
        });

        plan.GetProperty("hasSavedText").GetBoolean().ShouldBeTrue();
        plan.Text("subject").ShouldBe($"Quotation wanted, {number}");
        plan.Text("body").ShouldBe("Common words.");
        plan.GetProperty("replyBy").GetString().ShouldBe("2026-12-20");
        var one = SupplierOf(plan, world.One.Code);
        var two = SupplierOf(plan, world.Two.Code);
        one.Text("status").ShouldBe("not_sent");
        one.GetProperty("enquiryId").GetInt64().ShouldBeGreaterThan(0);
        one.GetProperty("hasOwnText").GetBoolean().ShouldBeFalse();
        one.Text("subject").ShouldBe($"Quotation wanted, {number}", "what a supplier is not given its own words for is told the common ones");
        two.GetProperty("hasOwnText").GetBoolean().ShouldBeTrue();
        two.Text("subject").ShouldBe($"Urgent: {number}");
        two.Text("body").ShouldBe("Special words for this one.");

        var entries = saved.Where(entry => entry.Entity == "Rfq").ToList();
        entries.ShouldNotBeEmpty();
        JsonSerializer.Serialize(saved.Select(entry => new { entry.Description, entry.Old, entry.New, entry.Metadata })).ShouldNotContain("Secret", Case.Insensitive, "the log names a supplier by its ID only");

        // Leaving a supplier out removes its enquiry; leaving a line out narrows it.
        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.One.Code))], subject: plan.Text("subject"), body: plan.Text("body"));
        plan.GetProperty("suppliers").EnumerateArray().Single(supplier => supplier.Text("supplierCode") == world.Two.Code).Text("status").ShouldBe("not_planned");
        var none = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.One.Code), lines: [])], subject: plan.Text("subject"), body: plan.Text("body"));
        SupplierOf(none, world.One.Code).Text("status").ShouldBe("not_planned", "a supplier with no line is not asked");
    }

    [Fact]
    public async Task The_day_in_the_default_words_follows_the_day_to_reply_by_until_a_person_writes_their_own_words()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        plan.Text("body")!.ShouldContain("as soon as possible");

        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [], subject: plan.Text("subject"), body: plan.Text("body"), replyBy: "2026-12-20");
        plan.Text("body")!.ShouldContain("by 20 December 2026");

        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [], subject: plan.Text("subject"), body: plan.Text("body"), replyBy: "2026-12-27");
        plan.Text("body")!.ShouldContain("by 27 December 2026", Case.Sensitive, "the words the person did not touch follow the day");
        plan.Text("body")!.ShouldNotContain("20 December");

        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [], subject: plan.Text("subject"), body: "My own words, reply by the end of the month.", replyBy: "2027-01-05");
        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [], subject: plan.Text("subject"), body: plan.Text("body"), replyBy: "2027-01-12");
        plan.Text("body").ShouldBe("My own words, reply by the end of the month.", "words a person wrote are never changed for them");
    }

    [Fact]
    public async Task The_subject_must_hold_the_RFQ_number_and_a_supplier_can_only_be_asked_about_what_it_supplies()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        var one = SupplierOf(plan, world.One.Code);
        var other = SupplierOf(plan, world.Two.Code);

        using (var noNumber = await world.Sender.PutAsync(Enquiries(rfq.Id()), new { version = plan.Version(), subject = "Please quote", body = "Words", suppliers = new[] { Choice(one) } }, world.Company, world.Branch))
        {
            (await noNumber.ProblemAsync(HttpStatusCode.BadRequest, "rfq.enquiry_subject_invalid")).FieldsOf().ShouldBe(["subject"]);
        }

        using (var ownNoNumber = await world.Sender.PutAsync(Enquiries(rfq.Id()), new { version = plan.Version(), subject = plan.Text("subject"), body = "Words", suppliers = new[] { Choice(one, subject: "Please quote") } }, world.Company, world.Branch))
        {
            await ownNoNumber.ProblemAsync(HttpStatusCode.BadRequest, "rfq_enquiry.subject_lacks_number");
        }

        // A line of another supplier's cannot be put in.
        using (var wrongLine = await world.Sender.PutAsync(Enquiries(rfq.Id()), new { version = plan.Version(), subject = plan.Text("subject"), body = "Words", suppliers = new[] { Choice(one, lines: [.. LineIds(one), .. LineIds(other)]) } }, world.Company, world.Branch))
        {
            await wrongLine.ProblemAsync(HttpStatusCode.BadRequest, "rfq_enquiry.line_not_supplied");
        }

        // A supplier that is not offered at all cannot be named.
        using (var stranger = await world.Sender.PutAsync(Enquiries(rfq.Id()), new { version = plan.Version(), subject = plan.Text("subject"), body = "Words", suppliers = new[] { new { supplierId = 1L, lineIds = new[] { 1L }, subject = (string?)null, body = (string?)null } } }, world.Company, world.Branch))
        {
            await stranger.ProblemAsync(HttpStatusCode.BadRequest, "rfq_enquiry.supplier_not_offered");
        }

        // Based on what was read, or refused.
        using (var stale = await world.Sender.PutAsync(Enquiries(rfq.Id()), new { version = plan.Version() + 5, subject = plan.Text("subject"), body = "Words", suppliers = new[] { Choice(one) } }, world.Company, world.Branch))
        {
            await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        }

        // None of the refusals saved anything.
        (await ReadAsync(world.Sender, world, Enquiries(rfq.Id()))).GetProperty("hasSavedText").GetBoolean().ShouldBeFalse();
    }

    // ---- sending ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sending_goes_out_from_the_organizations_mailbox_with_a_reference_only_that_suppliers_items_and_nothing_about_the_customer_and_happens_once()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var number = rfq.Text("number")!;
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        plan = await SaveAsync(
            world.Sender,
            world,
            rfq.Id(),
            plan,
            [Choice(SupplierOf(plan, world.One.Code)), Choice(SupplierOf(plan, world.Two.Code), subject: $"Second chance for {number}")],
            subject: $"Request for quotation {number}",
            body: "Please quote for the items in the attached sheets.");
        var one = SupplierOf(plan, world.One.Code);
        var two = SupplierOf(plan, world.Two.Code);

        // The enquiry is on its way and then sent, and the RFQ is Sent. The first send is one entry of the log, naming the supplier by its ID.
        JsonElement sent = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => sent = await SendAsync(world.Sender, world, rfq.Id(), one.GetProperty("enquiryId").GetInt64()));
        sent.Text("rfqStatus").ShouldBe("sent");
        var sentOne = SupplierOf(sent, world.One.Code);
        sentOne.Text("status").ShouldBe("sent");
        sentOne.Text("sentByName").ShouldNotBeNull();
        sentOne.GetProperty("hasSheet").GetBoolean().ShouldBeTrue();
        sentOne.Text("subject").ShouldBe($"Request for quotation {number}", "a person reads the words without the reference");
        sentOne.GetProperty("hasOwnText").GetBoolean().ShouldBeFalse("it went with what every supplier is told");
        SupplierOf(sent, world.Two.Code).Text("status").ShouldBe("not_sent");

        var logged = entries.Where(entry => entry.Type == "SendRfq").ShouldHaveSingleItem();
        logged.Description.ShouldBe($"Sent the enquiry of RFQ '{number}' to supplier '{world.One.Code}'");
        JsonSerializer.Serialize(entries.Select(entry => new { entry.Description, entry.Old, entry.New, entry.Metadata })).ShouldNotContain("Secret", Case.Insensitive);

        var delivered = platform.Delivery.From(MailTestKit.OrganizationAddress).ShouldHaveSingleItem();
        delivered.Route.Method.ShouldBe("smtp");
        delivered.Route.Username.ShouldBe(MailTestKit.OrganizationAddress, "signed in to the mail server as the organization, though the person has a mail account of their own");
        delivered.Route.SenderName.ShouldBe(MailTestKit.OrganizationName);
        delivered.Route.KeepCopy.ShouldBeTrue("what suppliers are asked is correspondence: the mailbox keeps it");
        platform.Delivery.From(world.OwnAddress).ShouldBeEmpty();
        delivered.Message.To.ShouldBe(SecretMail);
        delivered.Message.Subject.ShouldBe($"Request for quotation {number} [Ref {one.GetProperty("enquiryId").GetInt64()}]", "the reference is what a reply is found by");
        delivered.Message.Body.ShouldBe("Please quote for the items in the attached sheets.");
        delivered.Message.Attachments.Select(file => file.FileName).Order().ToList().ShouldBe([$"{number} enquiry {world.One.Code}.pdf", $"{number} enquiry {world.One.Code}.xlsx"]);

        // What the first supplier gets holds its own item and no other, and nothing of the customer's.
        var excel = await TextOfAsync(delivered.Message.Attachments.Single(file => file.FileName.EndsWith(".xlsx", StringComparison.Ordinal)));
        var pdf = await TextOfAsync(delivered.Message.Attachments.Single(file => file.FileName.EndsWith(".pdf", StringComparison.Ordinal)));
        foreach (var (label, text) in new[] { ("excel", excel), ("pdf", pdf) })
        {
            string.Join('\n', text).ShouldContain("BREATHER", Case.Insensitive, $"{label}: {string.Join(" | ", text)}");
            string.Join('\n', text).ShouldNotContain("VALVE", Case.Insensitive);
            string.Join('\n', text).ShouldNotContain("GASKET", Case.Insensitive);
            string.Join('\n', text).ShouldContain(number);
            string.Join('\n', text).ShouldContain(world.One.Code);
        }

        excel.ShouldContain("BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR", "a cell of the Excel file holds the line as it was written");

        var everything = string.Join('\n', [delivered.Message.Subject, delivered.Message.Body, .. delivered.Message.Attachments.Select(file => file.FileName), .. excel, .. pdf]);
        foreach (var customerWord in new[] { CustomerName, "Gulf Gas", CustomerRfqNumber, BuyerName, world.CustomerCode })
        {
            everything.ShouldNotContain(customerWord, Case.Insensitive, "the supplier is not told who the customer is");
        }

        foreach (var secret in SecretWords)
        {
            everything.ShouldNotContain(secret, Case.Insensitive);
        }

        // Asking again for the same enquiry sends nothing again.
        await RefusedAsync(world.Sender, world, rfq.Id(), one.GetProperty("enquiryId").GetInt64(), HttpStatusCode.Conflict, "rfq_enquiry.already_sent");
        platform.Delivery.From(MailTestKit.OrganizationAddress).Count.ShouldBe(1);

        // The second supplier has its own subject, its contact's address, and only its own item.
        var second = await SendAsync(world.Sender, world, rfq.Id(), two.GetProperty("enquiryId").GetInt64());
        SupplierOf(second, world.Two.Code).Text("status").ShouldBe("sent");
        SupplierOf(second, world.Two.Code).GetProperty("hasOwnText").GetBoolean().ShouldBeTrue();
        var deliveredTwo = platform.Delivery.From(MailTestKit.OrganizationAddress)[^1];
        deliveredTwo.Message.To.ShouldBe(HiddenContactMail);
        deliveredTwo.Message.Subject.ShouldBe($"Second chance for {number} [Ref {two.GetProperty("enquiryId").GetInt64()}]");
        var excelTwo = string.Join('\n', await TextOfAsync(deliveredTwo.Message.Attachments.Single(file => file.FileName.EndsWith(".xlsx", StringComparison.Ordinal))));
        excelTwo.ShouldContain("VALVE,RLF,AIR,36,SST");
        excelTwo.ShouldNotContain("BREATHER");

        // The file that was sent can be downloaded as it was sent.
        using var download = await world.Sender.GetAsync($"{Enquiries(rfq.Id())}/{one.GetProperty("enquiryId").GetInt64()}/sheet?format=xlsx", world.Company, world.Branch);
        download.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await download.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(delivered.Message.Attachments.Single(file => file.FileName.EndsWith(".xlsx", StringComparison.Ordinal)).Content);
        download.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
    }

    [Fact]
    public async Task A_refusal_by_the_mail_service_is_kept_without_the_address_and_the_enquiry_can_be_sent_again()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.One.Code))], subject: plan.Text("subject"), body: plan.Text("body"));
        var enquiry = SupplierOf(plan, world.One.Code).GetProperty("enquiryId").GetInt64();

        platform.Delivery.Refuse($"550 5.1.1 <{SecretMail}> user unknown");
        var failure = await RefusedAsync(world.Sender, world, rfq.Id(), enquiry, HttpStatusCode.UnprocessableEntity, "mail.delivery_failed");
        (failure.Text("detail") ?? string.Empty).ShouldNotContain("secret-trading", Case.Insensitive);

        var after = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        var failed = SupplierOf(after, world.One.Code);
        failed.Text("status").ShouldBe("failed");
        failed.GetProperty("attempts").GetInt32().ShouldBe(1);
        failed.Text("lastError").ShouldNotBeNull().ShouldContain("user unknown");
        failed.Text("lastError")!.ShouldNotContain("secret-trading", Case.Insensitive);
        after.Text("rfqStatus").ShouldBe("approved", "nothing has gone, so the RFQ is not Sent");

        platform.Delivery.Reset();
        var again = await SendAsync(world.Sender, world, rfq.Id(), enquiry);
        SupplierOf(again, world.One.Code).Text("status").ShouldBe("sent");
        SupplierOf(again, world.One.Code).GetProperty("attempts").GetInt32().ShouldBe(2);
        again.Text("rfqStatus").ShouldBe("sent");
        platform.Delivery.From(MailTestKit.OrganizationAddress).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Nobody_needs_a_mail_account_of_their_own_and_without_the_organizations_mail_nothing_goes()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.One.Code)), Choice(SupplierOf(plan, world.Two.Code))], subject: plan.Text("subject"), body: plan.Text("body"));

        // A person of Identity who has set up nothing.
        var bare = await TestAccounts.CreateUserAsync(platform.Identity.Services);
        var person = await AdminPerson.ForUserAsync(platform, bare, Sending());
        person.UseCompany(world.Company);
        person.AddBranch(world.Company, world.Branch);

        var sender = await ReadAsync(person, world, $"{Rfqs}/enquiry-sender");
        sender.Text("address").ShouldBe(MailTestKit.OrganizationAddress);
        sender.Text("name").ShouldBe(MailTestKit.OrganizationName);
        sender.GetProperty("canSend").GetBoolean().ShouldBeTrue();
        sender.IsNull("problem").ShouldBeTrue();

        var sent = await SendAsync(person, world, rfq.Id(), SupplierOf(plan, world.One.Code).GetProperty("enquiryId").GetInt64());
        SupplierOf(sent, world.One.Code).Text("status").ShouldBe("sent");
        platform.Delivery.From(MailTestKit.OrganizationAddress).Count.ShouldBe(1);

        // Without the organization's mail nobody can send, whatever they have set up for themselves; the words say who can put it right.
        await MailTestKit.ClearOrganizationAsync();
        var without = await ReadAsync(world.Sender, world, $"{Rfqs}/enquiry-sender");
        without.GetProperty("canSend").GetBoolean().ShouldBeFalse();
        without.Text("problem").ShouldNotBeNull().ShouldContain("administrator");

        await RefusedAsync(world.Sender, world, rfq.Id(), SupplierOf(plan, world.Two.Code).GetProperty("enquiryId").GetInt64(), HttpStatusCode.UnprocessableEntity, "mail.not_configured");
        platform.Delivery.All.Count.ShouldBe(1);
        SupplierOf(await ReadAsync(world.Sender, world, Enquiries(rfq.Id())), world.Two.Code).Text("status").ShouldBe("failed");

        // Which mailbox it is, is for whoever may look at RFQs.
        var stranger = await AdminPerson.CreateAsync(platform);
        stranger.UseCompany(world.Company);
        stranger.AddBranch(world.Company, world.Branch);
        using var refused = await stranger.GetAsync($"{Rfqs}/enquiry-sender", world.Company, world.Branch);
        await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    [Fact]
    public async Task Two_people_who_try_the_same_enquiry_one_after_the_other_send_it_once()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.One.Code))], subject: plan.Text("subject"), body: plan.Text("body"));
        var enquiry = SupplierOf(plan, world.One.Code).GetProperty("enquiryId").GetInt64();
        await SendAsync(world.Sender, world, rfq.Id(), enquiry);

        // The mail left, but what came of it was lost on the way back: a colleague finds it still on its way, waits, and asks again.
        await AdminDb.ExecuteAsync("UPDATE administration.rfq_enquiries SET status = 'Sending', sent_at = null, modified_at = now() - interval '10 minutes' WHERE id = @id", ("id", enquiry));

        var colleague = await AdminPerson.ForUserAsync(platform, await TestAccounts.CreateUserAsync(platform.Identity.Services), Sending());
        colleague.UseCompany(world.Company);
        colleague.AddBranch(world.Company, world.Branch);
        var again = await SendAsync(colleague, world, rfq.Id(), enquiry);

        SupplierOf(again, world.One.Code).Text("status").ShouldBe("sent");
        platform.Delivery.All.Count.ShouldBe(1, "the mail service remembers what it sent for the organization, whoever asks");
    }

    [Fact]
    public async Task A_supplier_with_no_address_is_listed_as_one_that_cannot_be_sent()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world, withNoMailLine: true);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));

        var silent = SupplierOf(plan, world.NoMail.Code);
        silent.GetProperty("canBeSent").GetBoolean().ShouldBeFalse();
        silent.Text("cannotBeSentBecause").ShouldBe("This supplier has no email address on record.");

        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.NoMail.Code))], subject: plan.Text("subject"), body: plan.Text("body"));
        await RefusedAsync(world.Sender, world, rfq.Id(), SupplierOf(plan, world.NoMail.Code).GetProperty("enquiryId").GetInt64(), HttpStatusCode.UnprocessableEntity, "rfq_enquiry.no_recipient");
        platform.Delivery.All.ShouldBeEmpty();
    }

    [Fact]
    public async Task Naming_the_customer_in_the_words_that_go_to_a_supplier_is_warned_about_and_sent_only_when_the_person_says_so()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world, specification: "For use at the Gulf Gas Operations plant, tag T-100");
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        var warnings = SupplierOf(plan, world.One.Code).GetProperty("warnings").EnumerateArray().ToList();
        warnings.Select(warning => (warning.Text("code"), warning.Text("where"))).ShouldBe([("customer_named", "Line 1, specification")]);
        SupplierOf(plan, world.Two.Code).GetProperty("warnings").GetArrayLength().ShouldBe(0, "a supplier that is not asked about that line is not warned about it");

        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.One.Code))], subject: plan.Text("subject"), body: plan.Text("body"));
        var enquiry = SupplierOf(plan, world.One.Code).GetProperty("enquiryId").GetInt64();

        await RefusedAsync(world.Sender, world, rfq.Id(), enquiry, HttpStatusCode.Conflict, "rfq_enquiry.needs_acknowledgement");
        platform.Delivery.All.ShouldBeEmpty();

        var sent = await SendAsync(world.Sender, world, rfq.Id(), enquiry, acknowledge: true);
        SupplierOf(sent, world.One.Code).Text("status").ShouldBe("sent");
        platform.Delivery.From(MailTestKit.OrganizationAddress).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Delivery_terms_that_name_the_customer_are_warned_about_for_every_supplier()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world, incoterm: CustomerName);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        foreach (var code in new[] { world.One.Code, world.Two.Code })
        {
            var warning = SupplierOf(plan, code).GetProperty("warnings").EnumerateArray().ShouldHaveSingleItem();
            (warning.Text("code"), warning.Text("where"), warning.Text("message")).ShouldBe(("customer_named", "The delivery terms", "The delivery terms name the customer."));
        }

        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.One.Code))], subject: plan.Text("subject"), body: plan.Text("body"));
        await RefusedAsync(world.Sender, world, rfq.Id(), SupplierOf(plan, world.One.Code).GetProperty("enquiryId").GetInt64(), HttpStatusCode.Conflict, "rfq_enquiry.needs_acknowledgement");
        platform.Delivery.All.ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_people_sending_the_same_enquiry_at_once_send_it_once()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.One.Code))], subject: plan.Text("subject"), body: plan.Text("body"));
        var enquiry = SupplierOf(plan, world.One.Code).GetProperty("enquiryId").GetInt64();

        platform.Delivery.TakeTime(TimeSpan.FromMilliseconds(700));
        var first = world.Sender.PostAsync($"{Enquiries(rfq.Id())}/{enquiry.ToString(CultureInfo.InvariantCulture)}/send", new { acknowledgeWarnings = false }, world.Company, world.Branch);
        await Task.Delay(250, Ct);
        using var second = await world.Sender.PostAsync($"{Enquiries(rfq.Id())}/{enquiry.ToString(CultureInfo.InvariantCulture)}/send", new { acknowledgeWarnings = false }, world.Company, world.Branch);
        using var firstDone = await first;

        firstDone.StatusCode.ShouldBe(HttpStatusCode.OK, await firstDone.Content.ReadAsStringAsync(Ct));
        await second.ProblemAsync(HttpStatusCode.Conflict, "rfq_enquiry.being_sent");
        platform.Delivery.From(MailTestKit.OrganizationAddress).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_sheet_can_be_looked_at_before_it_is_sent_and_only_in_the_formats_that_exist()
    {
        var world = await SetUpAsync();
        var rfq = await ApprovedRfqAsync(world);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        plan = await SaveAsync(world.Sender, world, rfq.Id(), plan, [Choice(SupplierOf(plan, world.One.Code))], subject: plan.Text("subject"), body: plan.Text("body"));
        var enquiry = SupplierOf(plan, world.One.Code).GetProperty("enquiryId").GetInt64();

        foreach (var (format, type) in new[] { ("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), ("pdf", "application/pdf") })
        {
            using var response = await world.Approver.GetAsync($"{Enquiries(rfq.Id())}/{enquiry.ToString(CultureInfo.InvariantCulture)}/sheet?format={format}", world.Company, world.Branch);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            response.Content.Headers.ContentType?.MediaType.ShouldBe(type);
            response.Content.Headers.ContentDisposition?.FileName?.Trim('"').ShouldBe($"{rfq.Text("number")} enquiry {world.One.Code}.{format}");
            (await response.Content.ReadAsByteArrayAsync(Ct)).Length.ShouldBeGreaterThan(1000);
        }

        using var unknown = await world.Approver.GetAsync($"{Enquiries(rfq.Id())}/{enquiry.ToString(CultureInfo.InvariantCulture)}/sheet?format=doc", world.Company, world.Branch);
        await unknown.ProblemAsync(HttpStatusCode.BadRequest, "rfq_enquiry.unknown_format");
        using var missing = await world.Approver.GetAsync($"{Enquiries(rfq.Id())}/{(enquiry + 12345).ToString(CultureInfo.InvariantCulture)}/sheet?format=pdf", world.Company, world.Branch);
        await missing.ProblemAsync(HttpStatusCode.NotFound, "rfq_enquiry.not_found");
    }

    // ---- what the company says by default ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_company_can_write_its_own_default_words_and_the_RFQ_starts_from_them()
    {
        var world = await SetUpAsync();

        var before = await ReadAsync(world.Creator, world, Settings);
        before.Text("defaultEnquirySubject").ShouldBe("Request for quotation {number}");
        before.Text("defaultEnquiryBody")!.ShouldContain("{replyBy}");
        before.IsNull("enquirySubject").ShouldBeTrue();

        using (var noNumber = await world.Creator.PutAsync(Settings, new { approverRoleId = world.Role, enquirySubject = "Please quote", enquiryBody = "Words", version = before.Version() }, world.Company, world.Branch))
        {
            (await noNumber.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["enquirySubject"]);
        }

        var logged = await ActivityWatch.DuringAsync(platform, async () =>
        {
            using var saved = await world.Creator.PutAsync(Settings, new { approverRoleId = world.Role, enquirySubject = "Quotation request {number}", enquiryBody = "Hello. Reply {replyBy}. Ref {number}.", version = before.Version() }, world.Company, world.Branch);
            saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        });
        logged.ShouldHaveSingleItem().Description.ShouldBe("Changed the text of the email to suppliers");

        var rfq = await ApprovedRfqAsync(world);
        var plan = await ReadAsync(world.Sender, world, Enquiries(rfq.Id()));
        plan.Text("subject").ShouldBe($"Quotation request {rfq.Text("number")}");
        plan.Text("body").ShouldBe($"Hello. Reply as soon as possible. Ref {rfq.Text("number")}.");
        plan.Text("defaultSubject").ShouldBe(plan.Text("subject"));
    }
}
