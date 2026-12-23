using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Approval of RFQs and what people are told about it, through real HTTP on the real databases, with Administration asking the real Identity for the roles: the company chooses a role; an RFQ
/// that is complete is submitted; every holder of the role is told (by the role, not by a copy for each person); one of them approves or returns it and it leaves every list at once; the person
/// who made it is told; and two decisions at once give one success.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class RfqApprovalTests(PlatformFixture platform)
{
    private const string Rfqs = "/api/v1/operations/rfqs";
    private const string Settings = "/api/v1/operations/rfq-settings";
    private const string Notifications = "/api/v1/me/notifications";
    private const string Customers = "/api/v1/operations/customers";
    private const string Units = "/api/v1/procurement/units-of-measure";
    private const string Items = "/api/v1/procurement/items";
    private const string Uploads = "/api/v1/operations/rfq-files";
    private const string Imports = "/api/v1/operations/rfq-imports";

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string[] RfqRights() => [.. Records(PermissionCodes.Operations.Activity.Rfqs.Rfq.Page)];

    private static string[] Keeper() =>
    [
        .. RfqRights(),
        PermissionCodes.Operations.Settings.RfqSettings.Rfqs.View,
        PermissionCodes.Operations.Settings.RfqSettings.Rfqs.Edit,
        .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
        .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
        .. Records(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Page),
    ];

    /// <summary>The company, its two branches, a customer, a unit, an item, the role that approves, and the people: the creator, two approvers, and somebody who may work with RFQs but is none.</summary>
    private sealed record World(AdminPerson Creator, AdminPerson First, AdminPerson Second, AdminPerson Outsider, long Company, long Branch, long Other, long Customer, long Unit, long Item, long Role, string RoleName);

    private async Task<(long Id, string Name)> NewRoleAsync()
    {
        var code = await TestAccounts.CreateRoleAsync(platform.Identity.Services);
        await using var scope = platform.Identity.Services.CreateAsyncScope();
        var role = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Roles.SingleAsync(candidate => candidate.Code == code, Ct);
        return (role.Id, role.Name);
    }

    private async Task<AdminPerson> PersonAsync(long company, long branch, long other, params string[] permissions)
    {
        var person = await AdminPerson.CreateAsync(platform, permissions);
        person.UseCompany(company);
        person.AddBranch(company, branch);
        person.AddBranch(company, other);
        return person;
    }

    private async Task<World> SetUpAsync(bool chooseRole = true)
    {
        var creator = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await creator.MakeCompanyAsync()).Id();
        creator.UseCompany(company);
        var branch = (await creator.MakeBranchAsync(company)).Id();
        var other = (await creator.MakeBranchAsync(company)).Id();
        var first = await PersonAsync(company, branch, other, RfqRights());
        var second = await PersonAsync(company, branch, other, RfqRights());
        var outsider = await PersonAsync(company, branch, other, RfqRights());
        var (role, roleName) = await NewRoleAsync();
        first.HoldRole(role);
        second.HoldRole(role);

        var world = new World(creator, first, second, outsider, company, branch, other, 0, 0, 0, role, roleName);
        var customer = await CreateAsync(world, Customers, new { code = AdminNames.Code("CUS"), name = "Gulf Gas" });
        var unit = await CreateAsync(world, Units, new { code = "EA", name = "Each" });
        var item = await CreateAsync(world, Items, new { code = "ITM-1", name = "Valve", unitId = unit.Id() });
        world = world with { Customer = customer.Id(), Unit = unit.Id(), Item = item.Id() };

        if (chooseRole)
        {
            await ChooseRoleAsync(world, role);
        }

        return world;
    }

    private static async Task<JsonElement> CreateAsync(World world, string url, object body)
    {
        using var response = await world.Creator.PostAsync(url, body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> ReadAsync(AdminPerson person, World world, string url, long? branch = null)
    {
        using var response = await person.GetAsync(url, world.Company, branch ?? world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static async Task ChooseRoleAsync(World world, long? role)
    {
        var current = await ReadAsync(world.Creator, world, Settings);
        using var response = await world.Creator.PutAsync(Settings, new { approverRoleId = role, version = current.Version() }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>A draft with one complete line, ready to be submitted.</summary>
    private static async Task<JsonElement> DraftAsync(World world, string title = "Valves", bool complete = true)
    {
        var lines = complete
            ? new object[] { new { description = "Valve", quantity = 2, itemId = world.Item, unitId = world.Unit } }
            : new object[] { new { description = "Valve", quantity = 2 } };
        return await CreateAsync(world, Rfqs, new { customerId = world.Customer, title, lines });
    }

    private static async Task<JsonElement> SubmitAsync(World world, JsonElement rfq, AdminPerson? by = null)
    {
        using var response = await (by ?? world.Creator).PostAsync($"{At(Rfqs, rfq.Id())}/submit", new { version = rfq.Version() }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> DecideAsync(AdminPerson person, World world, long rfqId, string decision, object? body = null)
    {
        using var response = await person.PostAsync($"{At(Rfqs, rfqId)}/{decision}", body, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> RefusedAsync(AdminPerson person, World world, long rfqId, string action, object? body, HttpStatusCode status, string code)
    {
        using var response = await person.PostAsync($"{At(Rfqs, rfqId)}/{action}", body, world.Company, world.Branch);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> ToldAsync(AdminPerson person) => await (await person.GetAsync(Notifications)).ReadJsonAsync();

    private static List<JsonElement> Items_(JsonElement told) => [.. told.GetProperty("items").EnumerateArray()];

    // ---- who approves ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_company_chooses_the_role_that_approves_RFQs_from_the_roles_Identity_has_and_the_change_is_in_the_log()
    {
        var world = await SetUpAsync(chooseRole: false);

        var none = await ReadAsync(world.Creator, world, Settings);
        none.IsNull("approverRoleId").ShouldBeTrue();
        none.Version().ShouldBe(0u);

        var roles = (await ReadAsync(world.Creator, world, $"{Settings}/roles")).EnumerateArray().ToList();
        roles.ShouldContain(role => role.GetProperty("id").GetInt64() == world.Role && role.Text("name") == world.RoleName);
        roles.ShouldAllBe(role => role.PropertyNames().Order().SequenceEqual(new[] { "code", "id", "name" }), "a role is its id, its code and its name, and nothing of what it grants");

        var saved = await ActivityWatch.DuringAsync(platform, async () => await ChooseRoleAsync(world, world.Role));
        var entry = saved.ShouldHaveSingleItem();
        (entry.Type, entry.Module, entry.Section, entry.Entity).ShouldBe(("ModifySettings", "Operations", "Settings", "RfqSettings"));
        entry.Description.ShouldBe($"Chose the role that approves RFQs: {world.RoleName}");

        var now = await ReadAsync(world.Creator, world, Settings);
        (now.GetProperty("approverRoleId").GetInt64(), now.Text("approverRoleName")).ShouldBe((world.Role, world.RoleName));

        // Based on what was read, or refused; and only a role that exists and is switched on.
        using (var stale = await world.Creator.PutAsync(Settings, new { approverRoleId = world.Role, version = 0 }, world.Company, world.Branch))
        {
            await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        }

        using (var unknown = await world.Creator.PutAsync(Settings, new { approverRoleId = 999_999_999_999, version = now.Version() }, world.Company, world.Branch))
        {
            await unknown.ProblemAsync(HttpStatusCode.BadRequest, "rfq_settings.role_unavailable");
        }

        // Nobody can be chosen too.
        await ChooseRoleAsync(world, null);
        (await ReadAsync(world.Creator, world, Settings)).IsNull("approverRoleId").ShouldBeTrue();
    }

    [Fact]
    public async Task The_company_chooses_the_roles_that_are_told_of_a_supplier_quotation_and_the_other_settings_do_not_touch_them()
    {
        var world = await SetUpAsync(chooseRole: false);
        var (second, secondName) = await NewRoleAsync();

        async Task<JsonElement> SaveAsync(object body)
        {
            using var response = await world.Creator.PutAsync(Settings, body, world.Company, world.Branch);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return await response.ReadJsonAsync();
        }

        static (long, string?)[] ToldOf(JsonElement settings) => [.. settings.GetProperty("quotationRoles").EnumerateArray().Select(role => (role.Id(), role.Text("name")))];

        var none = await ReadAsync(world.Creator, world, Settings);
        ToldOf(none).ShouldBeEmpty();

        // Twice the same role is that role; the log says which they are.
        JsonElement saved = default;
        var entries = await ActivityWatch.DuringAsync(platform, async () => saved = await SaveAsync(new { quotationRoleIds = new[] { world.Role, second, world.Role }, version = none.Version() }));
        ToldOf(saved).ShouldBe([(world.Role, world.RoleName), (second, secondName)], ignoreOrder: true);
        var entry = entries.ShouldHaveSingleItem();
        entry.Type.ShouldBe("ModifySettings");
        entry.Description.ShouldStartWith("Chose the roles that are told when a supplier quotation arrives: ");
        entry.Description.ShouldContain(world.RoleName);
        entry.Description.ShouldContain(secondName);

        // The cards of the page save one after another: what one does not speak of stays as it is.
        saved = await SaveAsync(new { approverRoleId = world.Role, version = saved.Version() });
        ToldOf(saved).Length.ShouldBe(2);
        saved = await SaveAsync(new { approverRoleId = world.Role, enquirySubject = "Our request {number}", version = saved.Version() });
        ToldOf(await ReadAsync(world.Creator, world, Settings)).Length.ShouldBe(2);

        // Saving what is there already changes nothing, and is no entry.
        (await ActivityWatch.DuringAsync(platform, async () => saved = await SaveAsync(new { approverRoleId = world.Role, enquirySubject = "Our request {number}", quotationRoleIds = new[] { second, world.Role }, version = saved.Version() }))).ShouldBeEmpty();

        using (var unknown = await world.Creator.PutAsync(Settings, new { approverRoleId = world.Role, quotationRoleIds = new[] { world.Role, 999_999_999_999 }, version = saved.Version() }, world.Company, world.Branch))
        {
            await unknown.ProblemAsync(HttpStatusCode.BadRequest, "rfq_settings.role_unavailable");
            (await unknown.Content.ReadAsStringAsync(Ct)).ShouldContain("quotationRoleIds");
        }

        // Empty: nobody is told.
        entries = await ActivityWatch.DuringAsync(platform, async () => saved = await SaveAsync(new { approverRoleId = world.Role, enquirySubject = "Our request {number}", quotationRoleIds = Array.Empty<long>(), version = saved.Version() }));
        ToldOf(saved).ShouldBeEmpty();
        entries.ShouldHaveSingleItem().Description.ShouldBe("Chose that no role is told when a supplier quotation arrives");
    }

    [Fact]
    public async Task What_a_person_may_do_with_the_settings_is_what_they_were_given()
    {
        var world = await SetUpAsync();
        var reader = await PersonAsync(world.Company, world.Branch, world.Other, PermissionCodes.Operations.Settings.RfqSettings.Rfqs.View);

        (await ReadAsync(reader, world, Settings)).GetProperty("approverRoleId").GetInt64().ShouldBe(world.Role);
        using (var changed = await reader.PutAsync(Settings, new { approverRoleId = (long?)null, version = 1 }, world.Company, world.Branch))
        {
            await changed.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using var nobody = await world.Outsider.GetAsync(Settings, world.Company, world.Branch);
        await nobody.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    // ---- submitting ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_RFQ_is_not_submitted_while_nobody_is_chosen_to_approve_it_or_while_it_is_not_complete()
    {
        var world = await SetUpAsync(chooseRole: false);
        var complete = await DraftAsync(world);
        complete.GetProperty("submitProblems").GetArrayLength().ShouldBe(0, "a complete draft has nothing missing");

        await RefusedAsync(world.Creator, world, complete.Id(), "submit", new { version = complete.Version() }, HttpStatusCode.UnprocessableEntity, "rfq.no_approver");

        await ChooseRoleAsync(world, world.Role);
        var empty = await CreateAsync(world, Rfqs, new { customerId = world.Customer });
        var incomplete = await DraftAsync(world, complete: false);

        empty.GetProperty("submitProblems").EnumerateArray().Select(problem => problem.GetString()).ShouldBe(["Add the items the customer asked for."]);
        incomplete.GetProperty("submitProblems").EnumerateArray().Select(problem => problem.GetString()).ShouldBe(["Line 1 has no item yet. Choose one, or ask for a new one.", "Line 1 has no unit of measure. Choose one."]);

        var problem = await RefusedAsync(world.Creator, world, incomplete.Id(), "submit", new { version = incomplete.Version() }, HttpStatusCode.BadRequest, "rfq.not_ready");
        problem.FieldErrors("rfq").ShouldBe(["Line 1 has no item yet. Choose one, or ask for a new one.", "Line 1 has no unit of measure. Choose one."]);
        problem.Text("detail")!.ShouldContain("1 more");
        (await ReadAsync(world.Creator, world, At(Rfqs, incomplete.Id()))).Text("status").ShouldBe("draft");

        // An item that has been switched off since is no item to ask suppliers about.
        await RefusedAsync(world.Creator, world, empty.Id(), "submit", new { version = empty.Version() }, HttpStatusCode.BadRequest, "rfq.not_ready");
        using var off = await world.Creator.PostAsync($"{At(Items, world.Item)}/deactivate", null, world.Company, world.Branch);
        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        var read = await ReadAsync(world.Creator, world, At(Rfqs, complete.Id()));
        read.GetProperty("submitProblems").EnumerateArray().Select(entry => entry.GetString()).ShouldBe(["Line 1: item ITM-1 is switched off. Choose another, or switch it on."]);
    }

    [Fact]
    public async Task A_submitted_RFQ_is_frozen_names_the_role_and_every_holder_of_it_is_told_and_nobody_else()
    {
        var world = await SetUpAsync();
        var draft = await DraftAsync(world);

        var submitted = await SubmitAsync(world, draft);

        submitted.Text("status").ShouldBe("submitted");
        submitted.Flag("isChangeable").ShouldBeFalse();
        submitted.Text("approverRoleName").ShouldBe(world.RoleName);
        submitted.Text("statusChangedByName").ShouldBe($"Test {world.Creator.Username}");
        submitted.GetProperty("submitProblems").GetArrayLength().ShouldBe(0);
        submitted.Flag("canApprove").ShouldBeFalse("the creator does not hold the role");

        // It cannot be changed, deleted or submitted again.
        using (var put = await world.Creator.PutAsync(At(Rfqs, draft.Id()), new { customerId = world.Customer, title = "Changed", version = submitted.Version() }, world.Company, world.Branch))
        {
            await put.ProblemAsync(HttpStatusCode.Conflict, "rfq.not_changeable");
        }

        await RefusedAsync(world.Creator, world, draft.Id(), "submit", new { version = submitted.Version() }, HttpStatusCode.Conflict, "rfq.not_changeable");
        await RefusedAsync(world.Creator, world, draft.Id(), "submit", new { version = 1 }, HttpStatusCode.Conflict, "conflict.stale_record");

        // The holders of the role are told, each on their own: with the number, where it is, and what to do.
        foreach (var holder in new[] { world.First, world.Second })
        {
            var told = await ToldAsync(holder);
            told.GetProperty("unreadCount").GetInt32().ShouldBe(1);
            var item = Items_(told).ShouldHaveSingleItem();
            item.Text("kind").ShouldBe("rfq.submitted");
            item.Text("title").ShouldBe($"{submitted.Text("number")} is waiting for your approval");
            item.Text("body")!.ShouldContain("Gulf Gas");
            item.Text("link").ShouldBe($"/operations/rfqs?view={draft.Id()}");
            item.GetProperty("companyId").GetInt64().ShouldBe(world.Company);
            item.Flag("isRead").ShouldBeFalse();
            (await ReadAsync(holder, world, At(Rfqs, draft.Id()))).Flag("canApprove").ShouldBeTrue();
        }

        // Nobody else: not the person who made it (they are not in the role), not somebody who works with RFQs and is not.
        foreach (var other in new[] { world.Creator, world.Outsider })
        {
            Items_(await ToldAsync(other)).ShouldBeEmpty();
            (await (await other.GetAsync($"{Notifications}/unread-count")).ReadJsonAsync()).GetProperty("count").GetInt32().ShouldBe(0);
        }
    }

    [Fact]
    public async Task A_person_given_the_role_after_the_RFQ_was_submitted_still_sees_the_request()
    {
        var world = await SetUpAsync();
        var submitted = await SubmitAsync(world, await DraftAsync(world));

        var late = await PersonAsync(world.Company, world.Branch, world.Other, RfqRights());
        Items_(await ToldAsync(late)).ShouldBeEmpty();

        late.HoldRole(world.Role);

        Items_(await ToldAsync(late)).ShouldHaveSingleItem().Text("title")!.ShouldContain(submitted.Text("number")!);
        (await ReadAsync(late, world, At(Rfqs, submitted.Id()))).Flag("canApprove").ShouldBeTrue();

        // And one who loses it no longer does.
        late.LoseRole(world.Role);
        Items_(await ToldAsync(late)).ShouldBeEmpty();
        await RefusedAsync(late, world, submitted.Id(), "approve", null, HttpStatusCode.Forbidden, "rfq.not_an_approver");
    }

    // ---- deciding --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task One_approver_approves_it_the_request_leaves_every_list_and_the_person_who_made_it_is_told()
    {
        var world = await SetUpAsync();
        var submitted = await SubmitAsync(world, await DraftAsync(world));

        // Somebody who does not hold the role cannot, whatever else they may do with RFQs.
        await RefusedAsync(world.Outsider, world, submitted.Id(), "approve", null, HttpStatusCode.Forbidden, "rfq.not_an_approver");
        await RefusedAsync(world.Creator, world, submitted.Id(), "approve", null, HttpStatusCode.Forbidden, "rfq.not_an_approver");

        var logged = await ActivityWatch.DuringAsync(platform, async () => await DecideAsync(world.First, world, submitted.Id(), "approve"));
        var approved = await ReadAsync(world.Second, world, At(Rfqs, submitted.Id()));

        approved.Text("status").ShouldBe("approved");
        approved.Flag("isChangeable").ShouldBeFalse();
        approved.Flag("canApprove").ShouldBeFalse("it is not waiting any more");
        approved.Text("statusChangedByName").ShouldBe($"Test {world.First.Username}");

        // One entry, about the RFQ, with its own name.
        var entry = logged.Single(seen => seen.Type == "ApproveRfq");
        (entry.Module, entry.Section, entry.Entity, entry.RecordId).ShouldBe(("Operations", "Activity", "Rfq", ActivityWatch.Id(submitted.Id())));
        entry.Description.ShouldBe($"Approved RFQ '{submitted.Text("number")}'");

        // The request left both lists at once; the person who made it was told.
        foreach (var approver in new[] { world.First, world.Second })
        {
            Items_(await ToldAsync(approver)).ShouldBeEmpty();
            (await (await approver.GetAsync($"{Notifications}/unread-count")).ReadJsonAsync()).GetProperty("count").GetInt32().ShouldBe(0);
        }

        var told = Items_(await ToldAsync(world.Creator)).ShouldHaveSingleItem();
        told.Text("kind").ShouldBe("rfq.approved");
        told.Text("title").ShouldBe($"{submitted.Text("number")} was approved");
        told.Text("body")!.ShouldContain($"Test {world.First.Username} approved it");
        told.Text("body")!.ShouldContain("ready for supplier quotation");

        // The second approver finds it decided.
        await RefusedAsync(world.Second, world, submitted.Id(), "approve", null, HttpStatusCode.Conflict, "rfq.not_waiting_for_approval");
        await RefusedAsync(world.Second, world, submitted.Id(), "return", new { reason = "Too late" }, HttpStatusCode.Conflict, "rfq.not_waiting_for_approval");
    }

    [Fact]
    public async Task Two_decisions_at_once_give_one_success_and_one_refusal_and_one_notice_to_the_creator()
    {
        var world = await SetUpAsync();
        var submitted = await SubmitAsync(world, await DraftAsync(world));

        var answers = await Task.WhenAll(
            world.First.PostAsync($"{At(Rfqs, submitted.Id())}/approve", null, world.Company, world.Branch),
            world.Second.PostAsync($"{At(Rfqs, submitted.Id())}/return", new { reason = "Prices are missing" }, world.Company, world.Branch));
        try
        {
            answers.Select(answer => (int)answer.StatusCode).Order().ToList().ShouldBe([200, 409]);
            var refused = answers.Single(answer => answer.StatusCode == HttpStatusCode.Conflict);
            _ = await refused.ProblemAsync(HttpStatusCode.Conflict, "rfq.not_waiting_for_approval");
        }
        finally
        {
            foreach (var answer in answers)
            {
                answer.Dispose();
            }
        }

        // The creator was told once, of whichever won.
        Items_(await ToldAsync(world.Creator)).ShouldHaveSingleItem();
        Items_(await ToldAsync(world.First)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_RFQ_is_returned_with_a_reason_the_creator_sees_it_changes_it_and_submits_it_again()
    {
        var world = await SetUpAsync();
        var submitted = await SubmitAsync(world, await DraftAsync(world));

        // A reason is needed, and is not too long.
        await RefusedAsync(world.First, world, submitted.Id(), "return", new { reason = "  " }, HttpStatusCode.BadRequest, null!);
        await RefusedAsync(world.First, world, submitted.Id(), "return", new { reason = new string('x', 501) }, HttpStatusCode.BadRequest, null!);
        await RefusedAsync(world.Outsider, world, submitted.Id(), "return", new { reason = "Because" }, HttpStatusCode.Forbidden, "rfq.not_an_approver");

        var logged = await ActivityWatch.DuringAsync(platform, async () => await DecideAsync(world.Second, world, submitted.Id(), "return", new { reason = "  Add the delivery date.  " }));
        var returned = await ReadAsync(world.Creator, world, At(Rfqs, submitted.Id()));

        returned.Text("status").ShouldBe("returned");
        returned.Flag("isChangeable").ShouldBeTrue("a returned RFQ can be changed again");
        returned.Text("returnReason").ShouldBe("Add the delivery date.");
        var entry = logged.Single(seen => seen.Type == "ReturnRfq");
        entry.Description.ShouldBe($"Returned RFQ '{submitted.Text("number")}'");
        entry.New!.Value.GetRawText().ShouldContain("Add the delivery date.");

        var told = Items_(await ToldAsync(world.Creator)).ShouldHaveSingleItem();
        (told.Text("kind"), told.Text("title")).ShouldBe(("rfq.returned", $"{submitted.Text("number")} was returned"));
        told.Text("body").ShouldBe($"Test {world.Second.Username}: Add the delivery date.");
        Items_(await ToldAsync(world.First)).ShouldBeEmpty("the request was answered");

        // The creator changes it and sends it again: the reason is gone, and the approvers are asked once more.
        using var put = await world.Creator.PutAsync(At(Rfqs, submitted.Id()), new { customerId = world.Customer, title = "Valves, with a date", version = returned.Version() }, world.Company, world.Branch);
        put.StatusCode.ShouldBe(HttpStatusCode.OK, await put.Content.ReadAsStringAsync(Ct));
        var again = await SubmitAsync(world, await put.ReadJsonAsync());

        again.Text("status").ShouldBe("submitted");
        again.IsNull("returnReason").ShouldBeTrue();
        Items_(await ToldAsync(world.First)).ShouldHaveSingleItem().Text("kind").ShouldBe("rfq.submitted");
    }

    [Fact]
    public async Task A_creator_who_holds_the_role_may_approve_their_own_RFQ()
    {
        var world = await SetUpAsync();
        var both = await PersonAsync(world.Company, world.Branch, world.Other, [.. RfqRights()]);
        both.HoldRole(world.Role);
        var draft = await CreateAsync(world with { Creator = world.Creator }, Rfqs, new { customerId = world.Customer, lines = new object[] { new { description = "Valve", quantity = 1, itemId = world.Item, unitId = world.Unit } } });

        // Made by them: their own session makes the RFQ (so it carries their name), then they submit and approve it.
        using var made = await both.PostAsync(Rfqs, new { customerId = world.Customer, lines = new object[] { new { description = "Valve", quantity = 1, itemId = world.Item, unitId = world.Unit } } }, world.Company, world.Branch);
        var own = await made.ReadJsonAsync();
        own.Text("createdByName").ShouldBe($"Test {both.Username}");
        _ = await SubmitAsync(world, own, both);

        Items_(await ToldAsync(both)).ShouldHaveSingleItem().Text("kind").ShouldBe("rfq.submitted");
        var approved = await DecideAsync(both, world, own.Id(), "approve");
        approved.Text("status").ShouldBe("approved");
        Items_(await ToldAsync(both)).ShouldHaveSingleItem().Text("kind").ShouldBe("rfq.approved");
        draft.Id().ShouldNotBe(own.Id());
    }

    // ---- what a reading of files asks to be looked at ---------------------------------------------------------------------------

    [Fact]
    public async Task An_RFQ_made_from_files_that_still_asks_to_be_checked_is_not_submitted_until_a_person_says_they_have()
    {
        var world = await SetUpAsync();
        var sheet = SampleFiles.Xlsx(("Items", [
            new object?[] { "Number", "Name", "Description", "Unit of Measure", "Quantity", "Requested Delivery Date" },
            new object?[] { "3.13.5", "GASKET,SPIRAL", "GASKET,SPIRAL", "EA", 2, "03/01/2027 02:55:00" },
        ]));
        using var client = platform.Administration.CreateClient();
        using var upload = new HttpRequestMessage(HttpMethod.Post, Uploads);
        upload.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", world.Creator.Token);
        upload.Headers.Add(CompanyERP.Contracts.ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        upload.Headers.Add(CompanyERP.Contracts.ErpHeaders.BranchId, world.Branch.ToString(CultureInfo.InvariantCulture));
        upload.Content = new MultipartFormDataContent { { new ByteArrayContent(sheet), "file", "RFQ 5000123456-VALVES.xlsx" } };
        using var uploaded = await client.SendAsync(upload, Ct);
        var file = (await uploaded.ReadJsonAsync()).Id();
        using var reading = await world.Creator.PostAsync(Imports, new { customerId = world.Customer, fileIds = new[] { file } }, world.Company, world.Branch);
        var import = await reading.ReadJsonAsync();
        var rfq = await ReadAsync(world.Creator, world, At(Rfqs, import.GetProperty("rfqId").GetInt64()));

        // The line is matched by nothing here, so it has no item: that, and the check, are what is missing.
        var problems = rfq.GetProperty("submitProblems").EnumerateArray().Select(problem => problem.GetString()!).ToList();
        problems.ShouldContain("Line 1 has no item yet. Choose one, or ask for a new one.");
        problems.ShouldContain(problem => problem.StartsWith("Look at what the reading", StringComparison.Ordinal));

        // The item is chosen; the check is still outstanding.
        using var chosen = await world.Creator.PutAsync(At(Rfqs, rfq.Id()), new
        {
            customerId = world.Customer,
            version = rfq.Version(),
            lines = new object[] { new { id = rfq.GetProperty("lines")[0].Id(), description = "GASKET,SPIRAL", quantity = 2, itemId = world.Item, unitId = world.Unit } },
        }, world.Company, world.Branch);
        var changed = await chosen.ReadJsonAsync();
        changed.GetProperty("submitProblems").GetArrayLength().ShouldBe(1);
        await RefusedAsync(world.Creator, world, changed.Id(), "submit", new { version = changed.Version() }, HttpStatusCode.BadRequest, "rfq.not_ready");

        // Said they have looked: nothing is missing.
        using var looked = await world.Creator.PostAsync($"{At(Imports, import.Id())}/checked", null, world.Company, world.Branch);
        looked.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ready = await ReadAsync(world.Creator, world, At(Rfqs, changed.Id()));
        ready.GetProperty("submitProblems").GetArrayLength().ShouldBe(0);
        (await SubmitAsync(world, ready)).Text("status").ShouldBe("submitted");
    }

    // ---- reading what one is told ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_one_is_told_is_read_one_at_a_time_or_all_at_once_by_each_person_alone_and_only_where_they_may_work()
    {
        var world = await SetUpAsync();
        var one = await SubmitAsync(world, await DraftAsync(world, "First"));
        var two = await SubmitAsync(world, await DraftAsync(world, "Second"));

        var told = await ToldAsync(world.First);
        told.GetProperty("unreadCount").GetInt32().ShouldBe(2);
        var items = Items_(told);
        items.Select(item => item.Text("title")).ShouldBe([$"{two.Text("number")} is waiting for your approval", $"{one.Text("number")} is waiting for your approval"], "the newest first");

        // Read by one person; the other still has it unread.
        using (var read = await world.First.PostAsync($"{Notifications}/{items[0].Id()}/read", null))
        {
            read.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using (var again = await world.First.PostAsync($"{Notifications}/{items[0].Id()}/read", null))
        {
            again.StatusCode.ShouldBe(HttpStatusCode.NoContent, "reading it twice is not an error");
        }

        var afterRead = await ToldAsync(world.First);
        afterRead.GetProperty("unreadCount").GetInt32().ShouldBe(1);
        Items_(afterRead).Select(item => (item.Id(), item.Flag("isRead"))).ShouldBe([(items[0].Id(), true), (items[1].Id(), false)]);
        (await ToldAsync(world.Second)).GetProperty("unreadCount").GetInt32().ShouldBe(2);

        // What one may not be shown is not there: another person's own notice, an unknown one, and a request in a branch one may not use.
        using (var foreign = await world.Outsider.PostAsync($"{Notifications}/{items[1].Id()}/read", null))
        {
            await foreign.ProblemAsync(HttpStatusCode.NotFound, "notification.not_found");
        }

        var elsewhere = await AdminPerson.CreateAsync(platform, RfqRights());
        elsewhere.UseCompany(world.Company, allBranches: false, world.Other);
        elsewhere.HoldRole(world.Role);
        Items_(await ToldAsync(elsewhere)).ShouldBeEmpty("the requests are about the first branch, and this person works in the second");
        elsewhere.UseCompany(world.Company);
        Items_(await ToldAsync(elsewhere)).Count.ShouldBe(2);

        // All at once.
        using (var all = await world.Second.PostAsync($"{Notifications}/read-all", null))
        {
            all.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var allRead = await ToldAsync(world.Second);
        allRead.GetProperty("unreadCount").GetInt32().ShouldBe(0);
        Items_(allRead).ShouldAllBe(item => item.Flag("isRead"));
        (await ToldAsync(world.First)).GetProperty("unreadCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Another_company_is_told_nothing_and_a_person_with_no_token_nothing_at_all()
    {
        var world = await SetUpAsync();
        _ = await SubmitAsync(world, await DraftAsync(world));

        var stranger = await AdminPerson.CreateAsync(platform, RfqRights());
        stranger.HoldRole(world.Role);
        var otherCompany = (await world.Creator.MakeCompanyAsync()).Id();
        stranger.UseCompany(otherCompany);
        Items_(await ToldAsync(stranger)).ShouldBeEmpty("the role is the same, but the company is not theirs");

        using var anonymous = platform.Administration.CreateClient();
        using var response = await anonymous.GetAsync(new Uri(Notifications, UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
