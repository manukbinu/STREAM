using System.Globalization;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The lists of Operations (payment schedules, terms and conditions, document types) through real HTTP on the real database, and the
/// company's choice, list by list, of whether a branch sees only what it added.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class OperationsListsTests(PlatformFixture platform)
{
    private const string Schedules = "/api/v1/operations/payment-schedules";
    private const string Terms = "/api/v1/operations/terms-and-conditions";
    private const string Types = "/api/v1/operations/document-types";
    private const string Settings = "/api/v1/operations/branch-settings";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] Keeper() =>
    [
        .. Records(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Page),
        .. Records(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Page),
        .. Records(PermissionCodes.Operations.Basic.DocumentTypes.DocumentType.Page),
        PermissionCodes.Operations.Settings.BranchSettings.Branches.View,
        PermissionCodes.Operations.Settings.BranchSettings.Branches.Edit,
    ];

    private async Task<(AdminPerson Person, long Company, long First, long Second)> SetUpAsync()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var first = (await person.MakeBranchAsync(company)).Id();
        var second = (await person.MakeBranchAsync(company)).Id();
        return (person, company, first, second);
    }

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static string Short() => Guid.NewGuid().ToString("N")[..12];

    private static async Task<List<long>> IdsAsync(AdminPerson person, string url, long company, long branch)
    {
        using var response = await person.GetAsync(url, company, branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var body = await response.ReadJsonAsync();
        var rows = body.ValueKind == System.Text.Json.JsonValueKind.Array ? body : body.GetProperty("items");
        return [.. rows.EnumerateArray().Select(row => row.Id())];
    }

    private static async Task<System.Text.Json.JsonElement> CreateAsync(AdminPerson person, string url, object body, long company, long branch)
    {
        using var response = await person.PostAsync(url, body, company, branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task ChooseAsync(AdminPerson person, long company, long branch, bool schedules = false, bool terms = false, bool types = false)
    {
        using var current = await person.GetAsync(Settings, company, branch);
        current.StatusCode.ShouldBe(HttpStatusCode.OK, await current.Content.ReadAsStringAsync(Ct));
        var version = (await current.ReadJsonAsync()).Version();

        using var saved = await person.PutAsync(
            Settings,
            new { customers = false, paymentSchedules = schedules, termsAndConditions = terms, documentTypes = types, version },
            company,
            branch);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task A_payment_schedule_is_added_offered_changed_switched_off_deleted_and_restored()
    {
        var (person, company, first, _) = await SetUpAsync();
        var name = AdminNames.Name("Schedule");
        var shortName = Short();

        var schedule = await CreateAsync(person, Schedules, new { name, shortName, days = 30 }, company, first);
        schedule.GetProperty("days").GetInt32().ShouldBe(30);
        schedule.GetProperty("branchId").GetInt64().ShouldBe(first);
        var url = At(Schedules, schedule.Id());
        (await IdsAsync(person, $"{Schedules}/options", company, first)).ShouldContain(schedule.Id());

        using var changed = await person.PutAsync(url, new { name, shortName, days = 45, isActive = false, version = schedule.Version() }, company, first);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        (await IdsAsync(person, $"{Schedules}/options", company, first)).ShouldNotContain(schedule.Id(), "a schedule that is off is not offered");

        using var stale = await person.PutAsync(url, new { name, shortName, days = 60, version = schedule.Version() }, company, first);
        await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");

        using var deleted = await person.DeleteAsync(url, company, first);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await IdsAsync(person, Schedules, company, first)).ShouldNotContain(schedule.Id());
        (await IdsAsync(person, $"{Schedules}?status=deleted", company, first)).ShouldContain(schedule.Id());

        using var restored = await person.PostAsync($"{url}/restore", null, company, first);
        restored.StatusCode.ShouldBe(HttpStatusCode.OK, await restored.Content.ReadAsStringAsync(Ct));
        (await IdsAsync(person, Schedules, company, first)).ShouldContain(schedule.Id());
    }

    [Fact]
    public async Task While_a_list_is_shared_every_branch_sees_an_entry_may_change_it_and_cannot_repeat_its_name()
    {
        var (person, company, first, second) = await SetUpAsync();
        var name = AdminNames.Name("Type");
        var type = await CreateAsync(person, Types, new { name }, company, first);
        var url = At(Types, type.Id());

        (await IdsAsync(person, Types, company, second)).ShouldContain(type.Id());
        (await IdsAsync(person, $"{Types}/options", company, second)).ShouldContain(type.Id());

        using var changed = await person.PutAsync(url, new { name = name + " 2", version = type.Version() }, company, second);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        (await changed.ReadJsonAsync()).GetProperty("branchId").GetInt64().ShouldBe(first, "the entry stays with the branch that added it");

        using var repeated = await person.PostAsync(Types, new { name = (name + " 2").ToUpperInvariant() }, company, second);
        await repeated.ProblemAsync(HttpStatusCode.Conflict, "document_type.name_taken");
    }

    [Fact]
    public async Task Once_a_list_is_branch_wise_a_branch_sees_and_changes_only_what_it_added()
    {
        var (person, company, first, second) = await SetUpAsync();
        var name = AdminNames.Name("Type");
        var ofFirst = await CreateAsync(person, Types, new { name }, company, first);
        var url = At(Types, ofFirst.Id());

        await ChooseAsync(person, company, first, types: true);

        (await IdsAsync(person, Types, company, second)).ShouldNotContain(ofFirst.Id());
        (await IdsAsync(person, $"{Types}/options", company, second)).ShouldNotContain(ofFirst.Id());
        using var read = await person.GetAsync(url, company, second);
        await read.ProblemAsync(HttpStatusCode.NotFound, "document_type.not_found");
        using var change = await person.PutAsync(url, new { name = "Taken over", version = ofFirst.Version() }, company, second);
        await change.ProblemAsync(HttpStatusCode.NotFound, "document_type.not_found");
        using var remove = await person.DeleteAsync(url, company, second);
        await remove.ProblemAsync(HttpStatusCode.NotFound, "document_type.not_found");

        // Each branch has its own list now, so the same name may be used again.
        var ofSecond = await CreateAsync(person, Types, new { name }, company, second);
        (await IdsAsync(person, Types, company, first)).ShouldBe([ofFirst.Id()]);
        (await IdsAsync(person, Types, company, second)).ShouldBe([ofSecond.Id()]);

        // Switching it off again shows everything: nothing was moved or lost.
        await ChooseAsync(person, company, first);
        (await IdsAsync(person, Types, company, second)).Order().ToList().ShouldBe([.. new[] { ofFirst.Id(), ofSecond.Id() }.Order()]);
    }

    [Fact]
    public async Task Each_list_is_chosen_on_its_own()
    {
        var (person, company, first, second) = await SetUpAsync();
        var schedule = await CreateAsync(person, Schedules, new { name = AdminNames.Name("Schedule"), shortName = Short(), days = 0 }, company, first);
        var type = await CreateAsync(person, Types, new { name = AdminNames.Name("Type") }, company, first);

        await ChooseAsync(person, company, first, schedules: true);

        (await IdsAsync(person, Schedules, company, second)).ShouldNotContain(schedule.Id());
        (await IdsAsync(person, Types, company, second)).ShouldContain(type.Id());
    }

    [Fact]
    public async Task A_person_of_one_branch_sees_a_shared_entry_of_another_and_not_a_branch_wise_one()
    {
        var (person, company, first, second) = await SetUpAsync();
        var type = await CreateAsync(person, Types, new { name = AdminNames.Name("Type") }, company, first);
        var local = await AdminPerson.CreateAsync(platform, Keeper());
        local.UseCompany(company, allBranches: false, second);

        (await IdsAsync(local, Types, company, second)).ShouldContain(type.Id());

        await ChooseAsync(person, company, first, types: true);

        (await IdsAsync(local, Types, company, second)).ShouldNotContain(type.Id());
    }

    [Fact]
    public async Task Another_company_never_sees_an_entry()
    {
        var (person, company, first, _) = await SetUpAsync();
        var type = await CreateAsync(person, Types, new { name = AdminNames.Name("Type") }, company, first);
        var (other, otherCompany, otherBranch, _) = await SetUpAsync();

        (await IdsAsync(other, Types, otherCompany, otherBranch)).ShouldNotContain(type.Id());
        using var read = await other.GetAsync(At(Types, type.Id()), otherCompany, otherBranch);
        await read.ProblemAsync(HttpStatusCode.NotFound, "document_type.not_found");
    }

    [Fact]
    public async Task Adding_an_entry_needs_a_branch_and_the_permission_to_add()
    {
        var (person, company, first, _) = await SetUpAsync();

        using var noBranch = await person.PostAsync(Types, new { name = AdminNames.Name("Type") }, company);
        await noBranch.ProblemAsync(HttpStatusCode.BadRequest, "context.branch_required");

        var reader = await AdminPerson.CreateAsync(platform);
        reader.UseCompany(company);
        reader.AddBranch(company, first);
        using var refused = await reader.PostAsync(Types, new { name = AdminNames.Name("Type") }, company, first);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var list = await reader.GetAsync(Types, company, first);
        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var options = await reader.GetAsync($"{Types}/options", company, first);
        options.StatusCode.ShouldBe(HttpStatusCode.OK, "whoever fills in a form needs the dropdown");
    }

    [Fact]
    public async Task Terms_are_offered_to_those_they_apply_to()
    {
        var (person, company, first, _) = await SetUpAsync();
        var forCustomer = await CreateAsync(person, Terms, new { title = AdminNames.Name("Customer"), body = "Pay on time.", appliesTo = "customer" }, company, first);
        var forSupplier = await CreateAsync(person, Terms, new { title = AdminNames.Name("Supplier"), body = "Deliver on time.", appliesTo = "Supplier" }, company, first);
        var forBoth = await CreateAsync(person, Terms, new { title = AdminNames.Name("Both"), body = "Be fair.", appliesTo = "both" }, company, first);
        forSupplier.Text("appliesTo").ShouldBe("supplier");

        var customers = await IdsAsync(person, $"{Terms}/options?for=customer", company, first);
        customers.ShouldContain(forCustomer.Id());
        customers.ShouldContain(forBoth.Id());
        customers.ShouldNotContain(forSupplier.Id());

        using var nobody = await person.PostAsync(Terms, new { title = AdminNames.Name("Other"), body = "x", appliesTo = "everyone" }, company, first);
        nobody.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_branch_wise_choice_starts_off_and_is_saved_over_the_version_that_was_read()
    {
        var (person, company, first, _) = await SetUpAsync();

        using var start = await person.GetAsync(Settings, company, first);
        var choice = await start.ReadJsonAsync();
        choice.GetProperty("customers").GetBoolean().ShouldBeFalse();
        choice.GetProperty("documentTypes").GetBoolean().ShouldBeFalse();
        choice.Version().ShouldBe(0u);

        await ChooseAsync(person, company, first, terms: true);

        using var stale = await person.PutAsync(Settings, new { customers = true, version = 0 }, company, first);
        await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
    }

    [Fact]
    public async Task The_seven_emirates_are_offered_to_anybody_signed_in()
    {
        await AdministrationDatabase.SeedEmiratesAsync(platform.Administration.Services, NullLogger.Instance, Ct);
        var reader = await AdminPerson.CreateAsync(platform);

        using var response = await reader.GetAsync("/api/v1/administration/emirates/options");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var codes = (await response.ReadJsonAsync()).EnumerateArray().Select(emirate => emirate.Text("code")).ToList();

        codes.ShouldBe(["AUH", "DXB", "SHJ", "AJM", "UAQ", "RAK", "FUJ"], ignoreOrder: true);
    }
}
