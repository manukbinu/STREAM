using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The dashboard's figures (docs/adr/0064) through real HTTP on the real database: each part counts what its own list shows, a part is there only for a person who may open that list, the
/// branch a person works in is followed where the list follows it, and no supplier is named.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class DashboardTests(PlatformFixture platform)
{
    private const string Summary = "/api/v1/dashboard/summary";
    private const string Rfqs = "/api/v1/operations/rfqs";
    private const string RfqSettings = "/api/v1/operations/rfq-settings";
    private const string BranchSettings = "/api/v1/operations/branch-settings";
    private const string Customers = "/api/v1/operations/customers";
    private const string Suppliers = "/api/v1/operations/suppliers";
    private const string Units = "/api/v1/procurement/units-of-measure";
    private const string Items = "/api/v1/procurement/items";
    private const string Groups = "/api/v1/procurement/product-groups";
    private const string Since = "2026-03-01";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page),
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Records(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page),
        .. Records(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Page),
        PermissionCodes.Operations.Settings.RfqSettings.Rfqs.View,
        PermissionCodes.Operations.Settings.RfqSettings.Rfqs.Edit,
        PermissionCodes.Operations.Settings.BranchSettings.Branches.View,
        PermissionCodes.Operations.Settings.BranchSettings.Branches.Edit,
    ];

    private sealed record World(AdminPerson Keeper, long Company, long Branch, long Other);

    private async Task<World> SetUpAsync()
    {
        var keeper = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await keeper.MakeCompanyAsync()).Id();
        keeper.UseCompany(company);
        var branch = (await keeper.MakeBranchAsync(company)).Id();
        var other = (await keeper.MakeBranchAsync(company)).Id();
        return new World(keeper, company, branch, other);
    }

    private async Task<AdminPerson> PersonAsync(World world, params string[] permissions)
    {
        var person = await AdminPerson.CreateAsync(platform, permissions);
        person.UseCompany(world.Company);
        person.AddBranch(world.Company, world.Branch);
        person.AddBranch(world.Company, world.Other);
        return person;
    }

    private static async Task<JsonElement> CreateAsync(World world, string url, object body, long? branch = null)
    {
        using var response = await world.Keeper.PostAsync(url, body, world.Company, branch ?? world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> PostAsync(World world, string url, object? body = null)
    {
        using var response = await world.Keeper.PostAsync(url, body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> SummaryAsync(AdminPerson person, World world, long? branch)
    {
        using var response = await person.GetAsync(Summary, world.Company, branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static int Number(JsonElement part, string name) => part.GetProperty(name).GetInt32();

    private static Task<JsonElement> SupplierAsync(World world, string? countryCode = null, long? branch = null) =>
        CreateAsync(world, Suppliers, new { code = AdminNames.Code("SUP"), name = AdminNames.Name("Supplier"), activeFrom = Since, countryCode }, branch);

    private static Task<JsonElement> CustomerAsync(World world, long? branch = null) =>
        CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = AdminNames.Name("Customer") }, branch);

    /// <summary>
    /// Two countries made for the test, with codes no earlier run holds (the test database keeps what earlier runs made, and a supplier may be given any two letters): so that what
    /// the answer calls a country is known.
    /// </summary>
    private async Task<(JsonElement First, JsonElement Second)> TwoCountriesAsync()
    {
        var keeper = await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Basic.Countries.Country.View, PermissionCodes.Administration.Basic.Countries.Country.Create);
        var taken = (await AdminDb.RowsAsync("SELECT code FROM administration.countries")).Select(row => row[0]).ToHashSet(StringComparer.Ordinal);
        var free = Enumerable.Range(0, 26 * 26)
            .Select(i => $"{(char)('A' + (i / 26))}{(char)('A' + (i % 26))}")
            .Where(code => !taken.Contains(code))
            .OrderBy(_ => Random.Shared.Next())
            .Take(2)
            .ToList();

        var made = new List<JsonElement>();
        foreach (var code in free)
        {
            using var response = await keeper.PostAsync("/api/v1/administration/countries", new { code, name = AdminNames.Name("Country") });
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
            made.Add(await response.ReadJsonAsync());
        }

        return (made[0], made[1]);
    }

    private async Task<long> NewRoleAsync()
    {
        var code = await TestAccounts.CreateRoleAsync(platform.Identity.Services);
        await using var scope = platform.Identity.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Roles.SingleAsync(candidate => candidate.Code == code, Ct)).Id;
    }

    [Fact]
    public async Task Each_part_counts_what_its_own_list_shows()
    {
        var world = await SetUpAsync();

        // Customers: two, one of them switched off.
        var customer = await CustomerAsync(world);
        var quiet = await CustomerAsync(world);
        await PostAsync(world, $"{At(Customers, quiet.Id())}/deactivate", new { reason = "No longer trading" });

        // Suppliers: two manufacturers and two others; three have a country, one has none, and one is switched off.
        var (makers, traders) = await TwoCountriesAsync();
        var maker = await MakerKit.MakeAsync(world.Keeper, world.Company, world.Branch, AdminNames.Name("Maker"), countryCode: makers.Text("code"));
        await MakerKit.MakeAsync(world.Keeper, world.Company, world.Branch, AdminNames.Name("Maker"), countryCode: makers.Text("code"));
        var supplier = await SupplierAsync(world, traders.Text("code"));
        var plain = await SupplierAsync(world);
        await MakerKit.DeactivateAsync(world.Keeper, world.Company, world.Branch, plain.Id());

        // Groups and items: two under a sub group of one main group, one straight under another main group, and one under no group; one names a supplier and a manufacturer.
        var mechanical = await CreateAsync(world, Groups, new { level = "main", number = "14", description = "Mechanical" });
        var pumps = await CreateAsync(world, Groups, new { level = "sub", number = "1410", description = "Pumps", parentId = mechanical.Id() });
        var electrical = await CreateAsync(world, Groups, new { level = "main", number = "32", description = "Electrical" });
        await CreateAsync(world, Groups, new { level = "main", number = "52", description = "Chemicals" });
        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        var item = await CreateAsync(world, Items, new
        {
            code = "ITM-1",
            name = "Pump",
            unitId = unit.Id(),
            productGroupId = pumps.Id(),
            supplierIds = new[] { supplier.Id() },
            manufacturers = new[] { new { manufacturerId = maker.Id() } },
        });
        await CreateAsync(world, Items, new { code = "ITM-2", name = "Pump seal", productGroupId = pumps.Id() });
        await CreateAsync(world, Items, new { code = "ITM-3", name = "Cable", productGroupId = electrical.Id() });
        await CreateAsync(world, Items, new { code = "ITM-4", name = "Sundries" });

        // RFQs: one draft, one waiting for approval, one deleted (which no figure counts).
        var role = await NewRoleAsync();
        var settings = await (await world.Keeper.GetAsync(RfqSettings, world.Company, world.Branch)).ReadJsonAsync();
        using (var chosen = await world.Keeper.PutAsync(RfqSettings, new { approverRoleId = role, version = settings.Version() }, world.Company, world.Branch))
        {
            chosen.StatusCode.ShouldBe(HttpStatusCode.OK, await chosen.Content.ReadAsStringAsync(Ct));
        }

        var lines = new object[] { new { description = "Pump", quantity = 2, itemId = item.Id(), unitId = unit.Id() } };
        var draft = await CreateAsync(world, Rfqs, new { customerId = customer.Id(), title = "Pumps", lines });
        var waiting = await CreateAsync(world, Rfqs, new { customerId = customer.Id(), title = "More pumps", lines });
        await PostAsync(world, $"{At(Rfqs, waiting.Id())}/submit", new { version = waiting.Version() });
        var gone = await CreateAsync(world, Rfqs, new { customerId = customer.Id(), title = "A mistake", lines });
        using (var deleted = await world.Keeper.DeleteAsync(At(Rfqs, gone.Id()), world.Company, world.Branch))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync(Ct));
        }

        var summary = await SummaryAsync(world.Keeper, world, world.Branch);

        var customers = summary.GetProperty("customers");
        (Number(customers, "total"), Number(customers, "active")).ShouldBe((2, 1));

        var suppliers = summary.GetProperty("suppliers");
        (Number(suppliers, "total"), Number(suppliers, "active"), Number(suppliers, "manufacturers"), Number(suppliers, "withoutCountry")).ShouldBe((4, 3, 2, 1));
        suppliers.GetProperty("manufacturerCategoryId").GetInt64().ShouldBe(await MakerKit.CategoryAsync(world.Keeper, world.Company, world.Branch));
        suppliers.GetProperty("byCountry").EnumerateArray().Select(country => (country.Text("code"), country.Text("name"), Number(country, "count")))
            .ShouldBe([(makers.Text("code"), makers.Text("name"), 2), (traders.Text("code"), traders.Text("name"), 1)], "the country with most first, each by its name");
        Number(suppliers, "withoutCategory").ShouldBe(2);
        suppliers.GetProperty("byCategory").EnumerateArray().Select(category => (category.Id(), category.Text("name"), Number(category, "count")))
            .ShouldBe([(await MakerKit.CategoryAsync(world.Keeper, world.Company, world.Branch), "Manufacturer", 2)], "a category nobody is of is left out");

        var items = summary.GetProperty("items");
        (Number(items, "total"), Number(items, "active"), Number(items, "mainGroups"), Number(items, "subGroups")).ShouldBe((4, 4, 3, 1));
        (Number(items, "withSuppliers"), Number(items, "withManufacturers"), Number(items, "withoutGroup")).ShouldBe((1, 1, 1));
        items.GetProperty("byMainGroup").EnumerateArray().Select(group => (group.Id(), group.Text("number"), group.Text("description"), Number(group, "count")))
            .ShouldBe([(mechanical.Id(), "14", "Mechanical", 2), (electrical.Id(), "32", "Electrical", 1)], "a main group holds the items of its sub groups, and one with no items is left out");

        var rfqs = summary.GetProperty("rfqs");
        (Number(rfqs, "draft"), Number(rfqs, "submitted"), Number(rfqs, "returned"), Number(rfqs, "approved"), Number(rfqs, "sent")).ShouldBe((1, 1, 0, 0, 0));
        Number(rfqs, "awaitingMyApproval").ShouldBe(0, "the keeper does not hold the role that approves");
        var latest = rfqs.GetProperty("latest").EnumerateArray().ToList();
        latest.Select(rfq => (rfq.Id(), rfq.Text("status"))).ShouldBe([(waiting.Id(), "submitted"), (draft.Id(), "draft")], "newest first, and never a deleted one");
        (latest[0].Text("number"), latest[0].Text("title"), latest[0].Text("customerCode"), latest[0].Text("customerName"))
            .ShouldBe((waiting.Text("number"), "More pumps", customer.Text("code"), customer.Text("name")));

        // How the lists filled up: fourteen days in a row, oldest first, and the last is what the figures say. The company was made a moment ago, so a fortnight ago it had nothing.
        var days = summary.GetProperty("growth").GetProperty("days").EnumerateArray().ToList();
        days.Count.ShouldBe(14);
        var dates = days.Select(day => DateOnly.ParseExact(day.Text("date")!, "yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
        dates.Zip(dates.Skip(1)).ShouldAllBe(pair => pair.Second == pair.First.AddDays(1));
        (Number(days[^1], "customers"), Number(days[^1], "suppliers"), Number(days[^1], "items")).ShouldBe((2, 4, 4));
        (Number(days[0], "customers"), Number(days[0], "suppliers"), Number(days[0], "items")).ShouldBe((0, 0, 0));
        days.Select(day => Number(day, "suppliers")).ShouldBeInOrder(SortDirection.Ascending, "a list only fills up");

        // Whoever holds the role the RFQ was submitted to is told how many wait for them.
        var approver = await PersonAsync(world, PermissionCodes.Operations.Activity.Rfqs.Rfq.View);
        approver.HoldRole(role);
        Number((await SummaryAsync(approver, world, world.Branch)).GetProperty("rfqs"), "awaitingMyApproval").ShouldBe(1);

        // No supplier is named anywhere in the answer: suppliers are counted.
        var text = summary.GetRawText();
        foreach (var named in new[] { maker, supplier, plain })
        {
            text.ShouldNotContain(named.Text("name")!);
            text.ShouldNotContain(named.Text("code")!);
        }
    }

    [Fact]
    public async Task A_part_is_there_only_for_a_person_who_may_open_its_list()
    {
        var world = await SetUpAsync();
        await CustomerAsync(world);
        await SupplierAsync(world, "AE");

        var customersOnly = await PersonAsync(world, PermissionCodes.Operations.Basic.Customers.Customer.View);
        var summary = await SummaryAsync(customersOnly, world, world.Branch);
        Number(summary.GetProperty("customers"), "total").ShouldBe(1);
        (summary.IsNull("rfqs"), summary.IsNull("suppliers"), summary.IsNull("items")).ShouldBe((true, true, true));
        var lastDay = summary.GetProperty("growth").GetProperty("days").EnumerateArray().Last();
        (Number(lastDay, "customers"), lastDay.IsNull("suppliers"), lastDay.IsNull("items")).ShouldBe((1, true, true), "the growth of a list is its list's too");

        var itemsOnly = await PersonAsync(world, PermissionCodes.Procurement.Basic.Items.Item.View);
        summary = await SummaryAsync(itemsOnly, world, world.Branch);
        Number(summary.GetProperty("items"), "total").ShouldBe(0);
        (summary.IsNull("rfqs"), summary.IsNull("customers"), summary.IsNull("suppliers")).ShouldBe((true, true, true));

        // The dashboard is everybody's: a person who may open no list is answered, with nothing.
        var nobody = await PersonAsync(world);
        summary = await SummaryAsync(nobody, world, world.Branch);
        (summary.IsNull("rfqs"), summary.IsNull("customers"), summary.IsNull("suppliers"), summary.IsNull("items"), summary.IsNull("growth")).ShouldBe((true, true, true, true, true));

        // It is a company's figures: without one the request is refused, and a company the person was not given is not theirs to ask about.
        using (var noCompany = await world.Keeper.GetAsync(Summary))
        {
            await noCompany.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
        }

        var stranger = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Basic.Customers.Customer.View);
        using (var notTheirs = await stranger.GetAsync(Summary, world.Company))
        {
            await notTheirs.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        }
    }

    [Fact]
    public async Task The_branch_a_person_works_in_is_followed_where_the_list_follows_it()
    {
        var world = await SetUpAsync();
        var customer = await CustomerAsync(world);
        await CustomerAsync(world, world.Other);
        await SupplierAsync(world, "AE");
        await SupplierAsync(world, "GB", world.Other);
        await CreateAsync(world, Rfqs, new { customerId = customer.Id(), title = "Here" });

        // An RFQ is its branch's: the other branch has none, and with no branch chosen a person sees those of the branches they may use.
        Number((await SummaryAsync(world.Keeper, world, world.Branch)).GetProperty("rfqs"), "draft").ShouldBe(1);
        var elsewhere = await SummaryAsync(world.Keeper, world, world.Other);
        Number(elsewhere.GetProperty("rfqs"), "draft").ShouldBe(0);
        elsewhere.GetProperty("rfqs").GetProperty("latest").GetArrayLength().ShouldBe(0);
        Number((await SummaryAsync(world.Keeper, world, branch: null)).GetProperty("rfqs"), "draft").ShouldBe(1);

        // Customers and suppliers are shared until the company keeps them branch-wise.
        Number(elsewhere.GetProperty("customers"), "total").ShouldBe(2);
        Number(elsewhere.GetProperty("suppliers"), "total").ShouldBe(2);

        var choice = await (await world.Keeper.GetAsync(BranchSettings, world.Company, world.Branch)).ReadJsonAsync();
        using (var saved = await world.Keeper.PutAsync(
            BranchSettings,
            new { customers = true, suppliers = true, paymentSchedules = false, termsAndConditions = false, documentTypes = false, version = choice.Version() },
            world.Company,
            world.Branch))
        {
            saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        }

        var branchWise = await SummaryAsync(world.Keeper, world, world.Other);
        Number(branchWise.GetProperty("customers"), "total").ShouldBe(1);
        Number(branchWise.GetProperty("suppliers"), "total").ShouldBe(1);
        branchWise.GetProperty("suppliers").GetProperty("byCountry").EnumerateArray().Select(country => country.Text("code")).ShouldBe(["GB"]);
        Number((await SummaryAsync(world.Keeper, world, branch: null)).GetProperty("customers"), "total").ShouldBe(2);
    }

    [Fact]
    public async Task A_day_of_the_growth_is_the_companys_own_day()
    {
        var keeper = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await keeper.MakeCompanyAsync(more: new { timeZone = "Pacific/Kiritimati" })).Id();
        keeper.UseCompany(company);
        var branch = (await keeper.MakeBranchAsync(company)).Id();
        var world = new World(keeper, company, branch, branch);
        await CustomerAsync(world);

        // Fourteen hours ahead of UTC: for most of the day its date is not UTC's. The clock is read before and after, in case midnight passes there meanwhile.
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Pacific/Kiritimati");
        var before = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(TimeProvider.System.GetUtcNow(), zone).DateTime);
        var days = (await SummaryAsync(keeper, world, branch)).GetProperty("growth").GetProperty("days").EnumerateArray().ToList();
        var after = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(TimeProvider.System.GetUtcNow(), zone).DateTime);

        var last = DateOnly.ParseExact(days[^1].Text("date")!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        new[] { before, after }.ShouldContain(last);
        Number(days[^1], "customers").ShouldBe(1, "what was made today is there by the end of today, wherever today is");
        Number(days[0], "customers").ShouldBe(0);
    }

    [Fact]
    public async Task The_gateway_sends_the_dashboard_to_Administration()
    {
        using var client = platform.Gateway.CreateClient();

        using var response = await client.GetAsync(Summary, Ct);

        // Administration's own answer to a request that carries no token: the route exists and is its.
        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }
}
