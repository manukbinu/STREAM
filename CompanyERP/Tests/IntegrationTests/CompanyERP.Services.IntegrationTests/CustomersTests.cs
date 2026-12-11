using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace CompanyERP.Services.IntegrationTests;

/// <summary><c>/api/v1/operations/customers</c> through real HTTP, on the real database.</summary>
[Collection(SharedPlatform.Name)]
public sealed class CustomersTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/operations/customers";
    private const string Schedules = "/api/v1/operations/payment-schedules";
    private const string Terms = "/api/v1/operations/terms-and-conditions";
    private const string Settings = "/api/v1/operations/branch-settings";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Records(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Page),
        .. Records(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Page),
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

    private static string Code() => AdminNames.Code("CUS");

    private static async Task<JsonElement> CreateAsync(World world, string url, object body, long? branch = null)
    {
        using var response = await world.Person.PostAsync(url, body, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static Task<JsonElement> CustomerAsync(World world, object? body = null, long? branch = null) =>
        CreateAsync(world, Url, body ?? new { code = Code(), name = AdminNames.Name("Customer") }, branch);

    private static async Task<JsonElement> ReadAsync(World world, string url, long? branch = null)
    {
        using var response = await world.Person.GetAsync(url, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<List<long>> ListAsync(World world, string query = "", long? branch = null) =>
        [.. (await ReadAsync(world, Url + query, branch)).GetProperty("items").EnumerateArray().Select(row => row.Id())];

    private static async Task<JsonElement> SaveAsync(World world, long id, object body, long? branch = null)
    {
        using var response = await world.Person.PutAsync(At(id), body, world.Company, branch ?? world.First);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task ChooseAsync(World world, bool customers = false, bool schedules = false)
    {
        var version = (await ReadAsync(world, Settings)).Version();
        using var saved = await world.Person.PutAsync(
            Settings,
            new { customers, paymentSchedules = schedules, termsAndConditions = false, documentTypes = false, version },
            world.Company,
            world.First);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    private static List<string?> Names(JsonElement customer, string list, string property) =>
        [.. customer.GetProperty(list).EnumerateArray().Select(row => row.Text(property))];

    [Fact]
    public async Task A_customer_is_added_with_its_details_contacts_terms_and_payment_schedule()
    {
        var world = await SetUpAsync();
        var schedule = await CreateAsync(world, Schedules, new { name = AdminNames.Name("Schedule"), shortName = Guid.NewGuid().ToString("N")[..10], days = 30 });
        var terms = await CreateAsync(world, Terms, new { title = AdminNames.Name("Terms"), body = "Pay on time.", appliesTo = "customer" });
        var code = Code();

        var customer = await CustomerAsync(world, new
        {
            code,
            name = "Example Energy",
            taxNumber = "100000000000003",
            countryCode = "ae",
            emirateCode = "dxb",
            paymentScheduleId = schedule.Id(),
            termIds = new[] { terms.Id() },
            accountNumber = "ACC-1",
            phone = "02 555 0100",
            mobile = "050 555 0100",
            fax = "02 555 0101",
            email = "accounts@example-energy.example",
            website = "www.example-energy.example",
            poBox = "1234",
            address = "Mussafah, Abu Dhabi",
            contacts = new[]
            {
                new { name = "Aisha", number = "050 1", designation = "Buyer", email = "aisha@example-energy.example" },
                new { name = "Omar", number = "050 2", designation = "Accounts", email = "omar@example-energy.example" },
            },
        });

        customer.Text("emirateCode").ShouldBe("DXB");
        customer.Text("countryCode").ShouldBe("AE");
        customer.Text("paymentSchedule").ShouldBe(schedule.Text("name"));
        Names(customer, "terms", "title").ShouldBe([terms.Text("title")]);
        Names(customer, "contacts", "name").ShouldBe(["Aisha", "Omar"]);
        customer.GetProperty("branchId").GetInt64().ShouldBe(world.First);

        var read = await ReadAsync(world, At(customer.Id()));
        Names(read, "contacts", "name").ShouldBe(["Aisha", "Omar"]);
        (await ListAsync(world, "?search=aisha")).ShouldBe([customer.Id()], "a customer is found by a contact's name");
        (await ListAsync(world, $"?search={code.ToLowerInvariant()}")).ShouldBe([customer.Id()]);
    }

    [Fact]
    public async Task Changing_only_the_contacts_and_terms_moves_the_version_and_a_stale_save_is_refused()
    {
        var world = await SetUpAsync();
        var terms = await CreateAsync(world, Terms, new { title = AdminNames.Name("Terms"), body = "Pay on time.", appliesTo = "both" });
        var code = Code();
        var customer = await CustomerAsync(world, new { code, name = "Falcon Fittings", contacts = new[] { new { name = "Aisha" }, new { name = "Omar" } } });
        var aisha = customer.GetProperty("contacts")[0].Id();

        var saved = await SaveAsync(world, customer.Id(), new
        {
            code,
            name = "Falcon Fittings",
            termIds = new[] { terms.Id() },
            contacts = new object[] { new { id = aisha, name = "Aisha K" }, new { name = "Sara" } },
            version = customer.Version(),
        });

        Names(saved, "contacts", "name").ShouldBe(["Aisha K", "Sara"]);
        saved.GetProperty("contacts")[0].Id().ShouldBe(aisha);
        Names(saved, "terms", "title").Count.ShouldBe(1);
        saved.Version().ShouldNotBe(customer.Version());

        using var stale = await world.Person.PutAsync(At(customer.Id()), new { code, name = "Falcon Fittings", version = customer.Version() }, world.Company, world.First);
        await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");

        var cleared = await SaveAsync(world, customer.Id(), new { code, name = "Falcon Fittings", version = saved.Version() });
        Names(cleared, "contacts", "name").ShouldBeEmpty();
        Names(cleared, "terms", "title").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_customer_id_is_used_once_in_a_company_whatever_the_case_or_branch()
    {
        var world = await SetUpAsync();
        var code = Code();
        var customer = await CustomerAsync(world, new { code, name = "One" });

        using var again = await world.Person.PostAsync(Url, new { code = code.ToLowerInvariant(), name = "Two" }, world.Company, world.Second);
        await again.ProblemAsync(HttpStatusCode.Conflict, "customer.code_taken");

        await ChooseAsync(world, customers: true);
        using var hidden = await world.Person.PostAsync(Url, new { code, name = "Two" }, world.Company, world.Second);
        await hidden.ProblemAsync(HttpStatusCode.Conflict, "customer.code_taken");

        // A deleted customer's ID can be used again, and then the old one cannot come back.
        using var deleted = await world.Person.DeleteAsync(At(customer.Id()), world.Company, world.First);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await CustomerAsync(world, new { code, name = "Three" });
        using var restored = await world.Person.PostAsync($"{At(customer.Id())}/restore", null, world.Company, world.First);
        await restored.ProblemAsync(HttpStatusCode.Conflict, "customer.code_taken");
    }

    [Fact]
    public async Task A_customer_that_is_not_active_says_why()
    {
        var world = await SetUpAsync();
        var code = Code();

        using var silent = await world.Person.PostAsync(Url, new { code, name = "Quiet", isActive = false }, world.Company, world.First);
        silent.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var customer = await CustomerAsync(world, new { code, name = "Quiet", isActive = false, inactiveReason = "Licence expired" });
        customer.Text("inactiveReason").ShouldBe("Licence expired");

        using var on = await world.Person.PostAsync($"{At(customer.Id())}/activate", null, world.Company, world.First);
        var active = await on.ReadJsonAsync();
        active.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        active.Text("inactiveReason").ShouldBeNull();

        using var noReason = await world.Person.PostAsync($"{At(customer.Id())}/deactivate", new { reason = "  " }, world.Company, world.First);
        noReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var off = await world.Person.PostAsync($"{At(customer.Id())}/deactivate", new { reason = "Stopped trading" }, world.Company, world.First);
        off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));
        (await off.ReadJsonAsync()).Text("inactiveReason").ShouldBe("Stopped trading");
        (await ListAsync(world, "?status=inactive")).ShouldContain(customer.Id());
    }

    [Fact]
    public async Task An_emirate_belongs_only_to_a_customer_in_the_emirates()
    {
        var world = await SetUpAsync();

        var abroad = await CustomerAsync(world, new { code = Code(), name = "Abroad", countryCode = "GB", emirateCode = "DXB" });
        abroad.Text("emirateCode").ShouldBeNull();

        using var unknown = await world.Person.PostAsync(Url, new { code = Code(), name = "Nowhere", countryCode = "AE", emirateCode = "XXX" }, world.Company, world.First);
        await unknown.ProblemAsync(HttpStatusCode.BadRequest, "customer.emirate_unknown");
    }

    [Fact]
    public async Task Only_what_is_offered_can_be_picked_and_what_is_picked_cannot_be_deleted()
    {
        var world = await SetUpAsync();
        var schedule = await CreateAsync(world, Schedules, new { name = AdminNames.Name("Schedule"), shortName = Guid.NewGuid().ToString("N")[..10], days = 30 });
        var off = await CreateAsync(world, Schedules, new { name = AdminNames.Name("Off"), shortName = Guid.NewGuid().ToString("N")[..10], days = 60, isActive = false });
        var forSuppliers = await CreateAsync(world, Terms, new { title = AdminNames.Name("Supplier"), body = "Deliver.", appliesTo = "supplier" });

        using var inactive = await world.Person.PostAsync(Url, new { code = Code(), name = "A", paymentScheduleId = off.Id() }, world.Company, world.First);
        await inactive.ProblemAsync(HttpStatusCode.BadRequest, "customer.payment_schedule_unavailable");

        using var wrongTerms = await world.Person.PostAsync(Url, new { code = Code(), name = "A", termIds = new[] { forSuppliers.Id() } }, world.Company, world.First);
        await wrongTerms.ProblemAsync(HttpStatusCode.BadRequest, "customer.terms_unavailable");

        await CustomerAsync(world, new { code = Code(), name = "A", paymentScheduleId = schedule.Id() });

        using var delete = await world.Person.DeleteAsync($"{Schedules}/{schedule.Id().ToString(CultureInfo.InvariantCulture)}", world.Company, world.First);
        await delete.ProblemAsync(HttpStatusCode.Conflict, "payment_schedule.in_use");
    }

    [Fact]
    public async Task While_customers_are_shared_another_branch_sees_and_changes_them()
    {
        var world = await SetUpAsync();
        var code = Code();
        var customer = await CustomerAsync(world, new { code, name = "Shared" });

        (await ListAsync(world, branch: world.Second)).ShouldContain(customer.Id());
        var changed = await SaveAsync(world, customer.Id(), new { code, name = "Shared and renamed", contacts = new[] { new { name = "Sara" } }, version = customer.Version() }, world.Second);

        changed.Text("name").ShouldBe("Shared and renamed");
        changed.GetProperty("branchId").GetInt64().ShouldBe(world.First);
    }

    [Fact]
    public async Task While_customers_are_branch_wise_another_branch_cannot_see_or_touch_them()
    {
        var world = await SetUpAsync();
        var code = Code();
        var ofFirst = await CustomerAsync(world, new { code, name = "First's" });
        var ofSecond = await CustomerAsync(world, branch: world.Second);
        await ChooseAsync(world, customers: true);

        (await ListAsync(world, branch: world.Second)).ShouldBe([ofSecond.Id()]);
        (await ListAsync(world)).ShouldBe([ofFirst.Id()]);

        using var read = await world.Person.GetAsync(At(ofFirst.Id()), world.Company, world.Second);
        await read.ProblemAsync(HttpStatusCode.NotFound, "customer.not_found");
        using var change = await world.Person.PutAsync(At(ofFirst.Id()), new { code, name = "Taken", version = ofFirst.Version() }, world.Company, world.Second);
        await change.ProblemAsync(HttpStatusCode.NotFound, "customer.not_found");
        using var off = await world.Person.PostAsync($"{At(ofFirst.Id())}/deactivate", new { reason = "x" }, world.Company, world.Second);
        await off.ProblemAsync(HttpStatusCode.NotFound, "customer.not_found");
        using var delete = await world.Person.DeleteAsync(At(ofFirst.Id()), world.Company, world.Second);
        await delete.ProblemAsync(HttpStatusCode.NotFound, "customer.not_found");

        // A person who has only the second branch, with none selected, sees only that branch's.
        var local = await AdminPerson.CreateAsync(platform, Keeper());
        local.UseCompany(world.Company, allBranches: false, world.Second);
        using var listed = await local.GetAsync(Url, world.Company);
        (await listed.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(row => row.Id()).ToList().ShouldBe([ofSecond.Id()]);
    }

    [Fact]
    public async Task A_shared_customer_keeps_a_schedule_another_branch_could_not_pick()
    {
        var world = await SetUpAsync();
        var schedule = await CreateAsync(world, Schedules, new { name = AdminNames.Name("Schedule"), shortName = Guid.NewGuid().ToString("N")[..10], days = 30 });
        var code = Code();
        var customer = await CustomerAsync(world, new { code, name = "Shared", paymentScheduleId = schedule.Id() });
        await ChooseAsync(world, schedules: true);

        var seen = await ReadAsync(world, At(customer.Id()), world.Second);
        seen.Text("paymentSchedule").ShouldBe(schedule.Text("name"));

        var saved = await SaveAsync(world, customer.Id(), new { code, name = "Shared", paymentScheduleId = schedule.Id(), version = seen.Version() }, world.Second);
        saved.Text("paymentSchedule").ShouldBe(schedule.Text("name"));

        using var picked = await world.Person.PostAsync(Url, new { code = Code(), name = "New", paymentScheduleId = schedule.Id() }, world.Company, world.Second);
        await picked.ProblemAsync(HttpStatusCode.BadRequest, "customer.payment_schedule_unavailable");
    }

    [Fact]
    public async Task Another_company_never_sees_a_customer()
    {
        var world = await SetUpAsync();
        var customer = await CustomerAsync(world);
        var other = await SetUpAsync();

        (await ListAsync(other)).ShouldNotContain(customer.Id());
        using var read = await other.Person.GetAsync(At(customer.Id()), other.Company, other.First);
        await read.ProblemAsync(HttpStatusCode.NotFound, "customer.not_found");
    }

    [Fact]
    public async Task Each_action_needs_its_permission()
    {
        var world = await SetUpAsync();
        var customer = await CustomerAsync(world);
        var reader = await AdminPerson.CreateAsync(platform, PermissionCodes.Operations.Basic.Customers.Customer.View);
        reader.UseCompany(world.Company);
        reader.AddBranch(world.Company, world.First);

        using var read = await reader.GetAsync(At(customer.Id()), world.Company, world.First);
        read.StatusCode.ShouldBe(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(Ct));
        using var add = await reader.PostAsync(Url, new { code = Code(), name = "No" }, world.Company, world.First);
        add.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var delete = await reader.DeleteAsync(At(customer.Id()), world.Company, world.First);
        delete.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
