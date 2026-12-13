using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Permissions.PermissionsTestKit;

namespace CompanyERP.Services.IntegrationTests.Permissions;

/// <summary>
/// <c>GET</c> and <c>PUT /api/v1/administration/roles/{id}/permissions</c>: what a role grants, replaced in one transaction. Every rule has its stable code and its test: the
/// version, what the caller may give, the roles nobody may edit, and what is left in the activity log.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class RolePermissionsEndpointTests(PlatformFixture platform)
{
    private const string YearReopenLocked = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.ReopenLocked;
    private const string PeriodReopenLocked = PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.ReopenLocked;

    private IServiceProvider Identity => platform.Identity.Services;

    // --- reading -----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_role_grants_nothing_and_its_version_is_the_roles_own()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);

        var body = await ReadRoleAsync(admin, id);

        body.PropertyNames().ShouldBe(["version", "system", "grants", "exceedsYours"]);
        body.GetProperty("system").GetBoolean().ShouldBeFalse();
        body.GetProperty("exceedsYours").GetBoolean().ShouldBeFalse();
        GrantsOf(body).ShouldBeEmpty();
        VersionOf(body).ShouldBe(UsersTestKit.VersionOf(role), "the one version of the role's record");
    }

    [Fact]
    public async Task The_system_administrator_role_shows_what_it_grants_and_says_it_is_the_platforms_own()
    {
        var admin = await AdministratorAsync(platform);
        var id = await RoleIdAsync(Identity, "system-administrator");

        var body = await ReadRoleAsync(admin, id);

        body.GetProperty("system").GetBoolean().ShouldBeTrue();
        GrantsOf(body).ShouldBe([Of(AdministrationModule, "all"), Of("hr", "all"), Of("operations", "all"), Of("procurement", "all"), Of("finance", "all"), Of("settings", "all")]);
    }

    [Fact]
    public async Task A_role_that_was_deleted_can_still_be_looked_at_but_not_changed()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var saved = await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"));
        (await admin.IdentityDeleteAsync($"{Roles}/{Id(id)}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        GrantsOf(await ReadRoleAsync(admin, id)).ShouldBe([Of(CompanyPage, "view")]);

        using var response = await admin.IdentityPutAsync(RolePermissions(id), new { version = VersionOf(saved), grants = Array.Empty<object>() });
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(response)).ShouldBe("role.not_found");
    }

    [Fact]
    public async Task A_role_that_does_not_exist_is_a_404_for_reading_and_for_saving()
    {
        var admin = await AdministratorAsync(platform);

        using var read = await admin.IdentityGetAsync(RolePermissions(long.MaxValue));
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(read)).ShouldBe("role.not_found");

        using var save = await admin.IdentityPutAsync(RolePermissions(long.MaxValue), new { version = 1, grants = Array.Empty<object>() });
        save.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(save)).ShouldBe("role.not_found");
    }

    // --- replacing ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Saving_replaces_the_whole_list_and_answers_with_it_in_the_order_of_the_menu()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);

        var first = await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(BranchPage, "view"), Grant(CompanyPage, "edit"), Grant(CompanyPage, "view"));
        GrantsOf(first).ShouldBe([Of(CompanyPage, "view"), Of(CompanyPage, "edit"), Of(BranchPage, "view")], "company before branch, view before edit, whatever was sent first");
        GrantsOf(await ReadRoleAsync(admin, id)).ShouldBe(GrantsOf(first));

        var second = await SaveRoleAsync(admin, id, VersionOf(first), Grant(CompanyPage, "view"), Grant(YearPage, "reopen"));
        GrantsOf(second).ShouldBe([Of(CompanyPage, "view"), Of(YearPage, "reopen")], "what was left out is taken away");
        GrantsOf(await ReadRoleAsync(admin, id)).ShouldBe(GrantsOf(second));
    }

    [Fact]
    public async Task A_grant_may_be_on_a_module_a_section_a_menu_or_a_page_for_one_action_or_for_all()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);

        var saved = await SaveRoleAsync(
            admin,
            UsersTestKit.IdOf(role),
            UsersTestKit.VersionOf(role),
            Grant("settings", "view"),
            Grant(PermissionCodes.Administration.Basic.Section, "edit"),
            Grant(PermissionCodes.Administration.Basic.Roles.Menu, "all"),
            Grant(CompanyPage, "all"),
            Grant(AdministrationModule, "export"));

        GrantsOf(saved).ShouldBe(
        [
            Of(AdministrationModule, "export"),
            Of(PermissionCodes.Administration.Basic.Section, "edit"),
            Of(CompanyPage, "all"),
            Of(PermissionCodes.Administration.Basic.Roles.Menu, "all"),
            Of("settings", "view"),
        ]);
    }

    [Fact]
    public async Task A_grant_sent_twice_is_one_grant_and_all_may_be_given_on_a_section_with_no_page_yet()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);

        var saved = await SaveRoleAsync(admin, UsersTestKit.IdOf(role), UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"), Grant(CompanyPage, "view"), Grant("administration.report", "all"));

        GrantsOf(saved).ShouldBe([Of(CompanyPage, "view"), Of("administration.report", "all")], "the report section comes after the basic one");
    }

    [Fact]
    public async Task The_empty_list_takes_everything_away_and_a_role_with_no_grants_gives_its_people_nothing()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var given = await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(AdministrationModule, "all"));
        var person = await Visitor.SignInAsync(platform, roleCodes: role.StringProperty("code")!);
        (await HeldByAsync(person)).ShouldNotBeEmpty("the role's people hold what it grants");

        var cleared = await SaveRoleAsync(admin, id, VersionOf(given));

        GrantsOf(cleared).ShouldBeEmpty();
        (await HeldByAsync(person)).ShouldBeEmpty("a role that grants nothing gives nothing");
    }

    [Fact]
    public async Task Taking_a_grant_away_and_giving_it_again_works_the_removed_row_does_not_stand_in_the_way()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);

        var first = await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"));
        var second = await SaveRoleAsync(admin, id, VersionOf(first));
        var third = await SaveRoleAsync(admin, id, VersionOf(second), Grant(CompanyPage, "view"));

        GrantsOf(third).ShouldBe([Of(CompanyPage, "view")]);
    }

    [Fact]
    public async Task What_the_role_grants_is_what_its_holders_are_allowed_a_page_grant_for_one_action_a_module_grant_for_everything_beneath_it()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var person = await Visitor.SignInAsync(platform, roleCodes: role.StringProperty("code")!);

        var one = await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"));
        (await HeldByAsync(person)).ShouldBe([PermissionCodes.Administration.Basic.Companies.Company.View]);

        await SaveRoleAsync(admin, id, VersionOf(one), Grant(PermissionCodes.Administration.Basic.Branches.Menu, "all"));
        (await HeldByAsync(person)).ShouldBe(
        [
            PermissionCodes.Administration.Basic.Branches.Branch.Create,
            PermissionCodes.Administration.Basic.Branches.Branch.Delete,
            PermissionCodes.Administration.Basic.Branches.Branch.Edit,
            PermissionCodes.Administration.Basic.Branches.Branch.Export,
            PermissionCodes.Administration.Basic.Branches.Branch.Print,
            PermissionCodes.Administration.Basic.Branches.Branch.Restore,
            PermissionCodes.Administration.Basic.Branches.Branch.View,
        ]);
    }

    // --- what is refused as invalid ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_node_that_is_not_in_the_catalog_is_a_422_that_names_the_item_by_its_place_in_the_list()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);

        using var response = await admin.IdentityPutAsync(
            RolePermissions(UsersTestKit.IdOf(role)),
            new { version = UsersTestKit.VersionOf(role), grants = new object[] { Grant(CompanyPage, "view"), Grant("administration.nowhere", "view") } });

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(response)).ShouldBe("permissions.unknown_node");
        (await FieldsAsync(response)).ShouldBe(["grants[1]"]);
        GrantsOf(await ReadRoleAsync(admin, UsersTestKit.IdOf(role))).ShouldBeEmpty("the whole request was refused, not just the item");
    }

    [Fact]
    public async Task An_action_the_node_does_not_offer_is_a_422_and_every_item_that_cannot_be_given_is_named()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);

        using var response = await admin.IdentityPutAsync(
            RolePermissions(UsersTestKit.IdOf(role)),
            new { version = UsersTestKit.VersionOf(role), grants = new object[] { Grant(CompanyPage, "reopen"), Grant(CompanyPage, "view"), Grant(YearPage, "nonsense") } });

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(response)).ShouldBe("permissions.invalid_action");
        (await FieldsAsync(response)).ShouldBe(["grants[0]", "grants[2]"]);
    }

    [Fact]
    public async Task A_request_with_no_version_or_no_grants_is_a_400_on_the_field_and_an_item_that_is_null_is_a_400_on_the_item()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var url = RolePermissions(UsersTestKit.IdOf(role));

        using (var noVersion = await admin.IdentityPutAsync(url, new { grants = Array.Empty<object>() }))
        {
            noVersion.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await FieldsAsync(noVersion)).ShouldBe(["version"]);
        }

        using (var noGrants = await admin.IdentityPutAsync(url, new { version = UsersTestKit.VersionOf(role) }))
        {
            noGrants.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await FieldsAsync(noGrants)).ShouldBe(["grants"]);
        }

        using var nullItem = await admin.IdentityPutAsync(url, new { version = UsersTestKit.VersionOf(role), grants = new object?[] { null } });
        nullItem.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(nullItem)).ShouldBe(["grants[0]"]);
    }

    [Fact]
    public async Task More_grants_than_a_catalog_can_hold_is_a_400()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);

        using var response = await admin.IdentityPutAsync(
            RolePermissions(UsersTestKit.IdOf(role)),
            new { version = UsersTestKit.VersionOf(role), grants = Enumerable.Range(0, 2001).Select(_ => Grant(CompanyPage, "view")).ToArray() });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(response)).ShouldBe(["grants"]);
    }

    // --- the version --------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_change_moves_the_version_and_a_save_that_changes_nothing_writes_nothing_and_leaves_it()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var seen = new HashSet<long> { UsersTestKit.VersionOf(role) };

        var added = await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"));
        seen.Add(VersionOf(added)).ShouldBeTrue("giving a grant moves it");

        var same = await SaveRoleAsync(admin, id, VersionOf(added), Grant(CompanyPage, "view"));
        VersionOf(same).ShouldBe(VersionOf(added), "nothing changed, so nothing was written");

        var swapped = await SaveRoleAsync(admin, id, VersionOf(same), Grant(CompanyPage, "edit"));
        seen.Add(VersionOf(swapped)).ShouldBeTrue("changing one for another moves it");

        var cleared = await SaveRoleAsync(admin, id, VersionOf(swapped));
        seen.Add(VersionOf(cleared)).ShouldBeTrue("taking them all away moves it");

        seen.Count.ShouldBe(4);
        using var record = await admin.IdentityGetAsync($"{Roles}/{Id(id)}");
        UsersTestKit.VersionOf(await record.ReadJsonAsync()).ShouldBe(VersionOf(cleared), "the role's record and its permissions share one version");
    }

    [Fact]
    public async Task Saving_over_a_version_that_is_not_the_current_one_is_a_409_and_changes_nothing()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var read = await ReadRoleAsync(admin, id);
        await SaveRoleAsync(admin, id, VersionOf(read), Grant(CompanyPage, "view"));

        using var stale = await admin.IdentityPutAsync(RolePermissions(id), new { version = VersionOf(read), grants = new object[] { Grant(BranchPage, "view") } });

        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(stale)).ShouldBe("conflict.stale_record");
        GrantsOf(await ReadRoleAsync(admin, id)).ShouldBe([Of(CompanyPage, "view")], "the second save was refused whole");
    }

    [Fact]
    public async Task A_change_to_the_role_itself_since_the_permissions_were_read_makes_them_stale()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var read = await ReadRoleAsync(admin, id);
        (await admin.IdentityPutAsync($"{Roles}/{Id(id)}", new { name = "Renamed meanwhile", version = UsersTestKit.VersionOf(role) })).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await admin.IdentityPutAsync(RolePermissions(id), new { version = VersionOf(read), grants = new object[] { Grant(CompanyPage, "view") } });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("conflict.stale_record");
    }

    [Fact]
    public async Task An_invented_version_is_stale_too()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);

        foreach (var invented in new long[] { -1, 0, 1L << 40, long.MaxValue })
        {
            using var response = await admin.IdentityPutAsync(RolePermissions(UsersTestKit.IdOf(role)), new { version = invented, grants = Array.Empty<object>() });

            response.StatusCode.ShouldBe(HttpStatusCode.Conflict, Id(invented));
            (await CodeAsync(response)).ShouldBe("conflict.stale_record");
        }
    }

    [Fact]
    public async Task A_save_the_rules_refuse_leaves_the_version_alone_so_the_list_can_be_corrected_and_saved_again()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var read = await ReadRoleAsync(admin, id);

        using (var refused = await admin.IdentityPutAsync(RolePermissions(id), new { version = VersionOf(read), grants = new object[] { Grant(CompanyPage, "reopen") } }))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        VersionOf(await ReadRoleAsync(admin, id)).ShouldBe(VersionOf(read));
        GrantsOf(await SaveRoleAsync(admin, id, VersionOf(read), Grant(CompanyPage, "view"))).ShouldBe([Of(CompanyPage, "view")]);
    }

    [Fact]
    public async Task Two_people_saving_the_same_list_at_the_same_moment_cannot_both_win()
    {
        var admin = await AdministratorAsync(platform);
        var other = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var read = await ReadRoleAsync(admin, id);

        var results = await Task.WhenAll(
            admin.IdentityPutAsync(RolePermissions(id), new { version = VersionOf(read), grants = new object[] { Grant(CompanyPage, "view") } }),
            other.IdentityPutAsync(RolePermissions(id), new { version = VersionOf(read), grants = new object[] { Grant(BranchPage, "view") } }));

        try
        {
            results.Select(result => (int)result.StatusCode).Order().ToArray().ShouldBe([(int)HttpStatusCode.OK, (int)HttpStatusCode.Conflict], "exactly one of them is saved");
            (await CodeAsync(results.Single(result => result.StatusCode == HttpStatusCode.Conflict))).ShouldBe("conflict.stale_record");
        }
        finally
        {
            foreach (var result in results)
            {
                result.Dispose();
            }
        }

        GrantsOf(await ReadRoleAsync(admin, id)).Length.ShouldBe(1, "the loser changed nothing at all");
    }

    // --- roles nobody edits ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_system_administrator_role_cannot_be_edited_by_anybody_not_even_to_send_it_back_as_it_is()
    {
        var admin = await AdministratorAsync(platform);
        var id = await RoleIdAsync(Identity, "system-administrator");
        var read = await ReadRoleAsync(admin, id);

        foreach (var grants in new[] { Array.Empty<object>(), [Grant(AdministrationModule, "all"), Grant("hr", "all"), Grant("operations", "all"), Grant("procurement", "all"), Grant("finance", "all"), Grant("settings", "all")] })
        {
            using var response = await admin.IdentityPutAsync(RolePermissions(id), new { version = VersionOf(read), grants });

            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeAsync(response)).ShouldBe("role.system_immutable");
        }

        GrantsOf(await ReadRoleAsync(admin, id)).ShouldBe([Of(AdministrationModule, "all"), Of("hr", "all"), Of("operations", "all"), Of("procurement", "all"), Of("finance", "all"), Of("settings", "all")]);
    }

    [Fact]
    public async Task A_caller_cannot_edit_a_role_that_already_grants_more_than_they_hold_not_even_to_take_something_away()
    {
        var admin = await AdministratorAsync(platform);
        var manager = await ManagerAsync(platform, (CompanyPage, "view"));
        var code = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "view"), (CompanyPage, "delete"));
        var id = await RoleIdAsync(Identity, code);
        var read = await ReadRoleAsync(admin, id);

        foreach (var grants in new[] { Array.Empty<object>(), [Grant(CompanyPage, "view")], [Grant(CompanyPage, "view"), Grant(CompanyPage, "delete")] })
        {
            using var response = await manager.IdentityPutAsync(RolePermissions(id), new { version = VersionOf(read), grants });

            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(response)).ShouldBe("role.exceeds_your_permissions");
        }

        GrantsOf(await ReadRoleAsync(admin, id)).ShouldBe([Of(CompanyPage, "view"), Of(CompanyPage, "delete")]);
    }

    [Fact]
    public async Task The_answer_says_whether_the_role_grants_more_than_the_caller_holds_so_the_screen_can_open_it_to_look_at_only()
    {
        var admin = await AdministratorAsync(platform);
        var manager = await ManagerAsync(platform, (CompanyPage, "view"));
        var small = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "view"));
        var big = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "view"), (CompanyPage, "delete"));
        var empty = await TestAccounts.CreateRoleAsync(Identity);
        var system = await RoleIdAsync(Identity, "system-administrator");

        (await ReadRoleAsync(manager, await RoleIdAsync(Identity, small))).GetProperty("exceedsYours").GetBoolean().ShouldBeFalse();
        (await ReadRoleAsync(manager, await RoleIdAsync(Identity, empty))).GetProperty("exceedsYours").GetBoolean().ShouldBeFalse("a role that grants nothing is theirs to edit");
        (await ReadRoleAsync(manager, await RoleIdAsync(Identity, big))).GetProperty("exceedsYours").GetBoolean().ShouldBeTrue();
        (await ReadRoleAsync(manager, system)).GetProperty("exceedsYours").GetBoolean().ShouldBeTrue();
        (await ReadRoleAsync(admin, await RoleIdAsync(Identity, big))).GetProperty("exceedsYours").GetBoolean().ShouldBeFalse("the administrator holds everything");
        (await ReadRoleAsync(admin, system)).GetProperty("exceedsYours").GetBoolean().ShouldBeFalse();
    }

    // --- nobody gives what they do not hold -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_caller_edits_a_role_within_what_they_hold_and_cannot_give_anything_beyond_it_and_the_answer_names_it()
    {
        var admin = await AdministratorAsync(platform);
        var manager = await ManagerAsync(platform, (CompanyPage, "view"), (CompanyPage, "edit"));
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);

        var saved = await SaveRoleAsync(manager, id, UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"), Grant(CompanyPage, "edit"));
        GrantsOf(saved).ShouldBe([Of(CompanyPage, "view"), Of(CompanyPage, "edit")]);

        using var response = await manager.IdentityPutAsync(RolePermissions(id), new { version = VersionOf(saved), grants = new object[] { Grant(CompanyPage, "view"), Grant(CompanyPage, "delete") } });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(response)).ShouldBe("permissions.exceeds_yours");
        (await MessageAsync(response)).ShouldContain(PermissionCodes.Administration.Basic.Companies.Company.Delete);
        GrantsOf(await ReadRoleAsync(admin, id)).ShouldBe([Of(CompanyPage, "view"), Of(CompanyPage, "edit")], "a refused save writes nothing");
    }

    [Fact]
    public async Task A_grant_on_a_higher_node_needs_every_permission_it_covers_and_the_answer_names_five_and_counts_the_rest()
    {
        var admin = await AdministratorAsync(platform);
        var manager = await ManagerAsync(platform);
        var role = await CreateRoleAsync(admin);

        using var response = await manager.IdentityPutAsync(RolePermissions(UsersTestKit.IdOf(role)), new { version = UsersTestKit.VersionOf(role), grants = new object[] { Grant(AdministrationModule, "all") } });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(response)).ShouldBe("permissions.exceeds_yours");
        var message = await MessageAsync(response);
        message.ShouldContain(" more");
        message.Count(character => character == ',').ShouldBe(4, "five codes are named, and the rest are only counted");
    }

    [Fact]
    public async Task A_person_who_does_not_hold_reopen_locked_cannot_give_it_to_a_role_by_any_grant_that_covers_it()
    {
        var admin = await AdministratorAsync(platform);
        var caller = await UsersTestKit.WithAsync(platform, [.. EveryPermissionExcept(YearReopenLocked, PeriodReopenLocked)]);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var version = UsersTestKit.VersionOf(role);

        foreach (var grant in new[]
        {
            Grant(YearPage, "reopen-locked"),
            Grant(YearPage, "all"),
            Grant(PermissionCodes.Administration.Basic.FinancialManagement.Menu, "all"),
            Grant(PermissionCodes.Administration.Basic.Section, "reopen-locked"),
            Grant(AdministrationModule, "all"),
        })
        {
            using var response = await caller.IdentityPutAsync(RolePermissions(id), new { version, grants = new[] { grant } });

            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, JsonSerializer.Serialize(grant));
            (await CodeAsync(response)).ShouldBe("permissions.exceeds_yours");
            (await MessageAsync(response)).ShouldContain("reopen-locked");
        }

        var reopen = await SaveRoleAsync(caller, id, version, Grant(YearPage, "reopen"), Grant(YearPage, "close"));
        GrantsOf(reopen).ShouldBe([Of(YearPage, "close"), Of(YearPage, "reopen")], "the other actions of the life cycle are theirs to give");

        var holder = await UsersTestKit.AdministratorAsync(platform);
        var given = await SaveRoleAsync(holder, id, VersionOf(reopen), Grant(YearPage, "reopen-locked"));
        GrantsOf(given).ShouldBe([Of(YearPage, "reopen-locked")], "a person who holds it can give it");
    }

    // --- the record of it ------------------------------------------------------------------------------------------------------------------------

    private static (string Type, string Node, string Action, string Before, string After)[] Entries(IEnumerable<TestAccounts.ActivityRow> rows) =>
    [
        .. rows
            .Where(row => row.Type is ActivityTypes.GrantPermission or ActivityTypes.RevokePermission)
            .Select(row => (row.Type, row.New?.StringProperty("node") ?? row.Old!.Value.StringProperty("node")!, row.New?.StringProperty("action") ?? row.Old!.Value.StringProperty("action")!, row.Old!.Value.StringProperty("effect")!, row.New!.Value.StringProperty("effect")!)),
    ];

    [Fact]
    public async Task Each_grant_given_and_each_grant_taken_away_is_one_entry_against_the_role_with_the_grant_before_and_after_and_nothing_else_is_logged()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin, "Logged grants");
        var id = UsersTestKit.IdOf(role);

        var first = await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"), Grant(BranchPage, "all"));
        var second = await SaveRoleAsync(admin, id, VersionOf(first), Grant(CompanyPage, "view"), Grant(YearPage, "reopen"));
        await SaveRoleAsync(admin, id, VersionOf(second), Grant(CompanyPage, "view"), Grant(YearPage, "reopen"));

        var rows = await TestAccounts.ActivityOfAsync(platform, "Role", id);

        rows.Select(row => row.Type).ShouldBe(
        [
            ActivityTypes.Create,
            ActivityTypes.GrantPermission,
            ActivityTypes.GrantPermission,
            ActivityTypes.RevokePermission,
            ActivityTypes.GrantPermission,
        ]);
        rows.ShouldAllBe(row => row.UserId == admin.User.Id, "attributed to the person who did it");

        Entries(rows).ShouldBe(
        [
            (ActivityTypes.GrantPermission, CompanyPage, "view", "none", "grant"),
            (ActivityTypes.GrantPermission, BranchPage, "all", "none", "grant"),
            (ActivityTypes.RevokePermission, BranchPage, "all", "grant", "none"),
            (ActivityTypes.GrantPermission, YearPage, "reopen", "none", "grant"),
        ],
        ignoreOrder: true);

        var granted = rows.First(row => row.Type == ActivityTypes.GrantPermission);
        granted.Description.ShouldContain("Logged grants");
        granted.Metadata!.Value.StringProperty("label").ShouldBe("Logged grants");
        granted.Metadata!.Value.StringProperty("actionName").ShouldBe("View");
        granted.Metadata!.Value.StringProperty("nodeName").ShouldBe("Company");
    }

    [Fact]
    public async Task A_refused_save_and_a_save_that_changes_nothing_leave_nothing_in_the_activity_log()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);

        (await admin.IdentityPutAsync(RolePermissions(id), new { version = UsersTestKit.VersionOf(role), grants = new object[] { Grant(CompanyPage, "reopen") } })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role));

        (await TestAccounts.ActivityOfAsync(platform, "Role", id)).Select(row => row.Type).ShouldBe([ActivityTypes.Create]);
    }

    [Fact]
    public async Task A_grant_to_a_role_is_not_a_second_entry_for_the_roles_own_row_being_touched()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);

        await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(BranchPage, "view"));

        (await TestAccounts.ActivityOfAsync(platform, "Role", id)).ShouldNotContain(row => row.Type == ActivityTypes.Update, "the row is written to move its version, which says nothing a reader needs");
    }
}
