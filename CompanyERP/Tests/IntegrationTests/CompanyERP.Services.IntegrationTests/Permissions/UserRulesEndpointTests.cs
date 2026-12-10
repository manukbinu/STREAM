using System.Text.Json;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.Services.IntegrationTests.Permissions.PermissionsTestKit;

namespace CompanyERP.Services.IntegrationTests.Permissions;

/// <summary>
/// <c>/api/v1/administration/users/{id}/permissions</c>: the permissions a person is given or refused directly, apart from their roles. Every rule has its stable code and
/// its test: a denial needs a reason, nobody gives what they do not hold, nobody forbids themselves the means to manage access, somebody is always able to administer, and
/// a person outside the caller's scope cannot be changed.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class UserRulesEndpointTests(PlatformFixture platform)
{
    private const string CompanyView = PermissionCodes.Administration.Basic.Companies.Company.View;

    private IServiceProvider Identity => platform.Identity.Services;

    private static async Task<JsonElement> PersonAsync(Visitor admin) => await UsersTestKit.CreateUserAsync(admin);

    private static async Task<long> AccessVersionAsync(Visitor caller, long userId)
    {
        using var response = await caller.IdentityGetAsync(UsersTestKit.Url(userId, "access"));
        return (await response.ReadJsonAsync()).GetProperty("version").GetInt64();
    }

    // --- reading -----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_person_has_no_direct_permissions_and_the_version_is_the_persons_own()
    {
        var admin = await AdministratorAsync(platform);
        var person = await PersonAsync(admin);

        var body = await ReadRulesAsync(admin, UsersTestKit.IdOf(person));

        body.PropertyNames().ShouldBe(["version", "rules"]);
        body.GetProperty("rules").GetArrayLength().ShouldBe(0);
        VersionOf(body).ShouldBe(UsersTestKit.VersionOf(person));
        VersionOf(body).ShouldBe(await AccessVersionAsync(admin, UsersTestKit.IdOf(person)), "the one version of the person, as on the access page");
    }

    [Fact]
    public async Task A_person_who_does_not_exist_or_was_deleted_or_is_the_platforms_own_identity_is_a_404()
    {
        var admin = await AdministratorAsync(platform);
        var gone = await PersonAsync(admin);
        (await admin.IdentityDeleteAsync(UsersTestKit.Url(UsersTestKit.IdOf(gone)))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        foreach (var id in new[] { long.MaxValue, UsersTestKit.IdOf(gone), CompanyERP.SharedKernel.Identity.SystemIdentity.SystemUserId })
        {
            using var read = await admin.IdentityGetAsync(UserRules(id));
            read.StatusCode.ShouldBe(HttpStatusCode.NotFound, Id(id));
            (await CodeAsync(read)).ShouldBe("user.not_found");

            using var save = await admin.IdentityPostAsync(UserRules(id), new { node = CompanyPage, action = "view", effect = "grant" });
            (await CodeAsync(save)).ShouldBeOneOf("user.not_found", "user.system_immutable");
            save.StatusCode.ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Conflict);
        }
    }

    // --- setting a rule -----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Giving_a_permission_lists_the_rule_and_the_person_holds_it_at_once_even_with_no_role()
    {
        var admin = await AdministratorAsync(platform);
        var created = await TestAccounts.CreateUserAsync(Identity);
        var person = await Visitor.SignInAsync(platform, created);
        (await HeldByAsync(person)).ShouldBeEmpty();

        var body = await SaveRuleAsync(admin, created.Id, CompanyPage, "view", "grant", "covers for Ada");

        body.GetProperty("rules").GetArrayLength().ShouldBe(1);
        var rule = body.GetProperty("rules").EnumerateArray().Single();
        rule.PropertyNames().ShouldBe(["id", "node", "action", "effect", "reason"]);
        rule.StringProperty("node").ShouldBe(CompanyPage);
        rule.StringProperty("action").ShouldBe("view");
        rule.StringProperty("effect").ShouldBe("grant");
        rule.StringProperty("reason").ShouldBe("covers for Ada");
        RulesOf(await ReadRulesAsync(admin, created.Id)).ShouldBe([$"{CompanyPage}|view|grant"]);
        (await HeldByAsync(person)).ShouldBe([CompanyView]);
    }

    [Fact]
    public async Task Taking_a_permission_away_beats_what_the_persons_role_grants()
    {
        var admin = await AdministratorAsync(platform);
        var role = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "view"), (CompanyPage, "edit"));
        var created = await TestAccounts.CreateUserAsync(Identity, roleCodes: role);
        var person = await Visitor.SignInAsync(platform, created);
        (await HeldByAsync(person)).Length.ShouldBe(2);

        await SaveRuleAsync(admin, created.Id, CompanyPage, "edit", "deny", "not trusted with it");

        (await HeldByAsync(person)).ShouldBe([CompanyView], "only the denied action is gone");
        RulesOf(await ReadRulesAsync(admin, created.Id)).ShouldBe([$"{CompanyPage}|edit|deny"]);
    }

    [Fact]
    public async Task A_rule_is_on_a_node_at_any_level_for_one_action_or_all_and_the_list_is_in_the_order_of_the_menu()
    {
        var admin = await AdministratorAsync(platform);
        var person = await PersonAsync(admin);
        var id = UsersTestKit.IdOf(person);

        await SaveRuleAsync(admin, id, YearPage, "reopen", "grant");
        await SaveRuleAsync(admin, id, PermissionCodes.Administration.Basic.Section, "export", "deny", "no exports");
        await SaveRuleAsync(admin, id, BranchPage, "all", "grant");
        await SaveRuleAsync(admin, id, CompanyPage, "view", "grant");

        RulesOf(await ReadRulesAsync(admin, id)).ShouldBe(
        [
            $"{PermissionCodes.Administration.Basic.Section}|export|deny",
            $"{CompanyPage}|view|grant",
            $"{BranchPage}|all|grant",
            $"{YearPage}|reopen|grant",
        ]);
    }

    [Fact]
    public async Task There_is_one_rule_per_node_and_action_so_setting_another_replaces_it_and_keeps_its_place()
    {
        var admin = await AdministratorAsync(platform);
        var person = await PersonAsync(admin);
        var id = UsersTestKit.IdOf(person);

        var first = await SaveRuleAsync(admin, id, CompanyPage, "view", "grant", "first");
        var ruleId = RuleIdOf(first, CompanyPage, "view");

        var denied = await SaveRuleAsync(admin, id, CompanyPage, "view", "deny", "changed my mind");
        RulesOf(denied).ShouldBe([$"{CompanyPage}|view|deny"]);
        RuleIdOf(denied, CompanyPage, "view").ShouldBe(ruleId, "the same rule, changed");
        denied.GetProperty("rules").EnumerateArray().Single().StringProperty("reason").ShouldBe("changed my mind");

        var granted = await SaveRuleAsync(admin, id, CompanyPage, "view", "grant");
        RulesOf(granted).ShouldBe([$"{CompanyPage}|view|grant"]);
        granted.GetProperty("rules").EnumerateArray().Single().GetProperty("reason").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task The_same_rule_again_changes_nothing_and_a_new_reason_alone_changes_only_the_reason()
    {
        var admin = await AdministratorAsync(platform);
        var person = await PersonAsync(admin);
        var id = UsersTestKit.IdOf(person);
        await SaveRuleAsync(admin, id, CompanyPage, "view", "deny", "old reason");

        var same = await SaveRuleAsync(admin, id, CompanyPage, "view", "deny", "  old reason ");
        same.GetProperty("rules").EnumerateArray().Single().StringProperty("reason").ShouldBe("old reason");

        var explained = await SaveRuleAsync(admin, id, CompanyPage, "view", "deny", "a better reason");
        RulesOf(explained).ShouldBe([$"{CompanyPage}|view|deny"]);
        explained.GetProperty("rules").EnumerateArray().Single().StringProperty("reason").ShouldBe("a better reason");
    }

    [Fact]
    public async Task Effect_is_read_without_regard_to_case()
    {
        var admin = await AdministratorAsync(platform);
        var person = await PersonAsync(admin);

        RulesOf(await SaveRuleAsync(admin, UsersTestKit.IdOf(person), CompanyPage, "view", "GRANT")).ShouldBe([$"{CompanyPage}|view|grant"]);
    }

    // --- what is refused as invalid ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_denial_needs_a_reason_of_one_to_five_hundred_characters_and_a_grant_may_have_none()
    {
        var admin = await AdministratorAsync(platform);
        var person = await PersonAsync(admin);
        var url = UserRules(UsersTestKit.IdOf(person));

        foreach (var reason in new string?[] { null, string.Empty, "   " })
        {
            using var missing = await admin.IdentityPostAsync(url, new { node = CompanyPage, action = "view", effect = "deny", reason });
            missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"[{reason}]");
            (await FieldsAsync(missing)).ShouldBe(["reason"]);
        }

        using var tooLong = await admin.IdentityPostAsync(url, new { node = CompanyPage, action = "view", effect = "deny", reason = new string('x', 501) });
        tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(tooLong)).ShouldBe(["reason"]);

        using var longest = await admin.IdentityPostAsync(url, new { node = CompanyPage, action = "view", effect = "deny", reason = new string('x', 500) });
        longest.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var grantTooLong = await admin.IdentityPostAsync(url, new { node = CompanyPage, action = "edit", effect = "grant", reason = new string('x', 501) });
        grantTooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var grantWithNone = await admin.IdentityPostAsync(url, new { node = CompanyPage, action = "edit", effect = "grant" });
        grantWithNone.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_missing_node_action_or_effect_and_an_effect_that_is_neither_is_a_400_on_the_field()
    {
        var admin = await AdministratorAsync(platform);
        var url = UserRules(UsersTestKit.IdOf(await PersonAsync(admin)));

        using var nothing = await admin.IdentityPostAsync(url, new { });
        nothing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(nothing)).ShouldBe(["action", "effect", "node"]);

        using var odd = await admin.IdentityPostAsync(url, new { node = CompanyPage, action = "view", effect = "allow" });
        odd.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(odd)).ShouldBe(["effect"]);
    }

    [Fact]
    public async Task A_node_that_is_not_in_the_catalog_is_a_422_on_node_and_an_action_it_does_not_offer_a_422_on_action()
    {
        var admin = await AdministratorAsync(platform);
        var url = UserRules(UsersTestKit.IdOf(await PersonAsync(admin)));

        using var node = await admin.IdentityPostAsync(url, new { node = "administration.nowhere", action = "view", effect = "grant" });
        node.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(node)).ShouldBe("permissions.unknown_node");
        (await FieldsAsync(node)).ShouldBe(["node"]);

        using var action = await admin.IdentityPostAsync(url, new { node = CompanyPage, action = "reopen", effect = "grant" });
        action.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeAsync(action)).ShouldBe("permissions.invalid_action");
        (await FieldsAsync(action)).ShouldBe(["action"]);
    }

    // --- nobody gives what they do not hold -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_caller_gives_a_permission_they_hold_and_cannot_give_one_they_do_not_and_the_answer_names_it()
    {
        var admin = await AdministratorAsync(platform);
        var manager = await ManagerAsync(platform, (CompanyPage, "view"));
        var person = await PersonAsync(admin);
        var id = UsersTestKit.IdOf(person);

        await SaveRuleAsync(manager, id, CompanyPage, "view", "grant");

        using var refused = await manager.IdentityPostAsync(UserRules(id), new { node = CompanyPage, action = "all", effect = "grant" });
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(refused)).ShouldBe("permissions.exceeds_yours");
        (await MessageAsync(refused)).ShouldContain(PermissionCodes.Administration.Basic.Companies.Company.Edit);
        RulesOf(await ReadRulesAsync(admin, id)).ShouldBe([$"{CompanyPage}|view|grant"], "the refused rule was not written");
    }

    [Fact]
    public async Task A_person_who_does_not_hold_reopen_locked_cannot_give_it_directly_by_any_grant_that_covers_it()
    {
        var admin = await AdministratorAsync(platform);
        var caller = await UsersTestKit.WithAsync(platform, [.. EveryPermissionExcept(PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.ReopenLocked, PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.ReopenLocked)]);
        var id = UsersTestKit.IdOf(await PersonAsync(admin));

        foreach (var (node, action) in new[] { (YearPage, "reopen-locked"), (YearPage, "all"), (PermissionCodes.Administration.Basic.FinancialManagement.Menu, "all"), (AdministrationModule, "all") })
        {
            using var response = await caller.IdentityPostAsync(UserRules(id), new { node, action, effect = "grant" });

            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{action} on {node}");
            (await CodeAsync(response)).ShouldBe("permissions.exceeds_yours");
            (await MessageAsync(response)).ShouldContain("reopen-locked");
        }

        await SaveRuleAsync(caller, id, YearPage, "reopen", "grant");
        await SaveRuleAsync(admin, id, YearPage, "reopen-locked", "grant", "the controller covers the lock");
    }

    [Fact]
    public async Task A_denial_needs_nothing_of_the_caller_beyond_the_right_to_manage_access()
    {
        var admin = await AdministratorAsync(platform);
        var manager = await ManagerAsync(platform);
        var id = UsersTestKit.IdOf(await PersonAsync(admin));

        var denied = await SaveRuleAsync(manager, id, AdministrationModule, "all", "deny", "suspended pending review");

        RulesOf(denied).ShouldBe([$"{AdministrationModule}|all|deny"]);
    }

    [Fact]
    public async Task Turning_a_denial_into_a_grant_is_held_to_the_rule_of_a_grant()
    {
        var admin = await AdministratorAsync(platform);
        var manager = await ManagerAsync(platform);
        var id = UsersTestKit.IdOf(await PersonAsync(admin));
        await SaveRuleAsync(manager, id, CompanyPage, "edit", "deny", "no more");

        using var response = await manager.IdentityPostAsync(UserRules(id), new { node = CompanyPage, action = "edit", effect = "grant" });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(response)).ShouldBe("permissions.exceeds_yours");
        RulesOf(await ReadRulesAsync(admin, id)).ShouldBe([$"{CompanyPage}|edit|deny"]);
    }

    // --- nobody locks themselves out ----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(AccessPage, "edit")]
    [InlineData(AccessPage, "all")]
    [InlineData(RolePermissionsPage, "edit")]
    [InlineData(AdministrationModule, "all")]
    [InlineData(PermissionCodes.Administration.Basic.Section, "edit")]
    public async Task Nobody_can_deny_themselves_the_means_to_manage_access(string node, string action)
    {
        var caller = await AdministratorAsync(platform);

        using var response = await caller.IdentityPostAsync(UserRules(caller.User.Id), new { node, action, effect = "deny", reason = "a mistake" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("permissions.cannot_lock_yourself_out");
        (await ReadRulesAsync(caller, caller.User.Id)).GetProperty("rules").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_denial_that_leaves_managing_access_alone_is_fine_on_ones_own_account_and_anybody_elses_may_be_denied_it()
    {
        var admin = await AdministratorAsync(platform);
        var person = await PersonAsync(admin);

        await SaveRuleAsync(admin, admin.User.Id, CompanyPage, "export", "deny", "no more exports for me");
        await SaveRuleAsync(admin, admin.User.Id, AccessPage, "view", "deny", "viewing is not editing");
        await SaveRuleAsync(admin, UsersTestKit.IdOf(person), AccessPage, "edit", "deny", "not for them");
        await SaveRuleAsync(admin, UsersTestKit.IdOf(person), AdministrationModule, "all", "deny", "left the company");
    }

    // --- somebody is always able to administer --------------------------------------------------------------------------------------------------------

    private async Task<(long Id, Visitor? Visitor)> NewAdministratorAsync() => ((await TestAccounts.CreateUserAsync(Identity, roleCodes: "system-administrator")).Id, null);

    private static Task<Result<UserRules>> SaveAsync(IServiceProvider provider, long userId, string node, string action, string effect, string? reason = "because") =>
        provider.GetRequiredService<IHandler<SaveUserRuleCommand, UserRules>>().HandleAsync(new SaveUserRuleCommand(userId, node, action, effect, reason), Ct);

    [Fact]
    public async Task A_denial_that_would_leave_nobody_able_to_administer_is_refused_as_the_last_administrator_and_one_in_another_module_is_not()
    {
        var (administrator, _) = await NewAdministratorAsync();

        var (module, part, other, kept) = await TransactionalHelpers.AsTheOnlyAdministratorsAsync<(Result<UserRules> Module, Result<UserRules> Part, Result<UserRules> Other, string[] Kept)>(
            Identity,
            TransactionalHelpers.EveryoneIs(),
            [administrator],
            async (provider, _) =>
            {
                var wholeModule = await SaveAsync(provider, administrator, AdministrationModule, "all", "deny");
                var onePermission = await SaveAsync(provider, administrator, CompanyPage, "export", "deny");
                var elsewhere = await SaveAsync(provider, administrator, PermissionCodes.Settings.LoginPage.Page, "edit", "deny");
                var stillThere = (await provider.GetRequiredService<IHandler<GetUserRulesQuery, UserRules>>().HandleAsync(new GetUserRulesQuery(administrator), Ct)).Value.Rules.Select(rule => $"{rule.Node}|{rule.Action}").ToArray();
                return (wholeModule, onePermission, elsewhere, stillThere);
            });

        module.IsFailure.ShouldBeTrue();
        module.Error.Code.ShouldBe("user.last_administrator");
        module.Error.Type.ShouldBe(ErrorType.Conflict);
        part.Error.Code.ShouldBe("user.last_administrator", "losing any of administration is losing it");
        other.IsSuccess.ShouldBeTrue("a denial in another module takes nothing of administration");
        kept.ShouldBe([$"{PermissionCodes.Settings.LoginPage.Page}|edit"]);
    }

    [Fact]
    public async Task With_two_administrators_the_first_denial_is_allowed_and_the_second_which_would_leave_nobody_is_refused()
    {
        var (first, _) = await NewAdministratorAsync();
        var (second, _) = await NewAdministratorAsync();

        var (one, two, lifted, again) = await TransactionalHelpers.AsTheOnlyAdministratorsAsync<(Result<UserRules> One, Result<UserRules> Two, Result<UserRules> Lifted, Result<UserRules> Again)>(
            Identity,
            TransactionalHelpers.EveryoneIs(),
            [first, second],
            async (provider, _) =>
            {
                var denyFirst = await SaveAsync(provider, first, AccessPage, "edit", "deny");
                var denySecond = await SaveAsync(provider, second, AccessPage, "edit", "deny");

                var firstRule = denyFirst.Value.Rules.Single().Id;
                var lift = await provider.GetRequiredService<IHandler<RemoveUserRuleCommand, UserRules>>().HandleAsync(new RemoveUserRuleCommand(first, firstRule), Ct);
                var denySecondNow = await SaveAsync(provider, second, AccessPage, "edit", "deny");
                return (denyFirst, denySecond, lift, denySecondNow);
            });

        one.IsSuccess.ShouldBeTrue("the second administrator keeps everything");
        two.Error.Code.ShouldBe("user.last_administrator");
        lifted.IsSuccess.ShouldBeTrue("lifting a denial can never leave nobody");
        again.IsSuccess.ShouldBeTrue("with the first whole again, the second may be denied");
    }

    [Fact]
    public async Task While_other_administrators_are_active_an_administrator_may_be_denied_and_the_denial_takes_effect()
    {
        var admin = await AdministratorAsync(platform);
        var created = await TestAccounts.CreateUserAsync(Identity, roleCodes: "system-administrator");
        var person = await Visitor.SignInAsync(platform, created);

        await SaveRuleAsync(admin, created.Id, CompanyPage, "export", "deny", "no exports");

        (await HeldByAsync(person)).ShouldNotContain(PermissionCodes.Administration.Basic.Companies.Company.Export);
        (await HeldByAsync(person)).ShouldContain(CompanyView);
    }

    // --- who may be changed ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_outside_the_callers_scope_cannot_be_given_or_refused_anything_and_cannot_have_a_rule_lifted_but_may_be_looked_at()
    {
        var admin = await AdministratorAsync(platform);
        var theirs = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await ManagerAsync(platform);
        var person = await PersonAsync(admin);
        var id = UsersTestKit.IdOf(person);
        await TestAccounts.GiveAccessAsync(Identity, id, theirs);
        var existing = await SaveRuleAsync(admin, id, CompanyPage, "view", "grant");

        foreach (var effect in new[] { "grant", "deny" })
        {
            using var save = await caller.IdentityPostAsync(UserRules(id), new { node = CompanyPage, action = "view", effect, reason = "because" });
            save.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(save)).ShouldBe("user.outside_your_scope");
        }

        using var lift = await caller.IdentityDeleteAsync(UserRules(id, $"/{Id(RuleIdOf(existing, CompanyPage, "view"))}"));
        lift.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(lift)).ShouldBe("user.outside_your_scope");

        RulesOf(await ReadRulesAsync(caller, id)).ShouldBe([$"{CompanyPage}|view|grant"], "looking is never refused, and nothing was changed");
        (await EffectiveAsync(caller, Effective(id))).GetArrayLength().ShouldBeGreaterThan(0);
    }

    // --- lifting a rule -------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Lifting_a_rule_removes_it_and_answers_with_the_rest_and_the_person_loses_what_it_gave()
    {
        var admin = await AdministratorAsync(platform);
        var created = await TestAccounts.CreateUserAsync(Identity);
        var person = await Visitor.SignInAsync(platform, created);
        await SaveRuleAsync(admin, created.Id, CompanyPage, "view", "grant");
        var both = await SaveRuleAsync(admin, created.Id, BranchPage, "view", "grant");
        (await HeldByAsync(person)).Length.ShouldBe(2);

        using var response = await admin.IdentityDeleteAsync(UserRules(created.Id, $"/{Id(RuleIdOf(both, CompanyPage, "view"))}"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        RulesOf(await response.ReadJsonAsync()).ShouldBe([$"{BranchPage}|view|grant"]);
        (await HeldByAsync(person)).ShouldBe([PermissionCodes.Administration.Basic.Branches.Branch.View]);
    }

    [Fact]
    public async Task A_rule_that_was_lifted_can_be_given_again_the_removed_row_does_not_stand_in_the_way()
    {
        var admin = await AdministratorAsync(platform);
        var id = UsersTestKit.IdOf(await PersonAsync(admin));
        var first = await SaveRuleAsync(admin, id, CompanyPage, "view", "grant");
        (await admin.IdentityDeleteAsync(UserRules(id, $"/{Id(RuleIdOf(first, CompanyPage, "view"))}"))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var again = await SaveRuleAsync(admin, id, CompanyPage, "view", "deny", "second thoughts");

        RulesOf(again).ShouldBe([$"{CompanyPage}|view|deny"]);
        RuleIdOf(again, CompanyPage, "view").ShouldNotBe(RuleIdOf(first, CompanyPage, "view"), "a new rule, not the old one brought back");
    }

    [Fact]
    public async Task A_rule_that_is_not_the_persons_or_is_already_gone_is_a_404()
    {
        var admin = await AdministratorAsync(platform);
        var one = await PersonAsync(admin);
        var other = await PersonAsync(admin);
        var rules = await SaveRuleAsync(admin, UsersTestKit.IdOf(one), CompanyPage, "view", "grant");
        var ruleId = RuleIdOf(rules, CompanyPage, "view");

        using var wrongPerson = await admin.IdentityDeleteAsync(UserRules(UsersTestKit.IdOf(other), $"/{Id(ruleId)}"));
        wrongPerson.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(wrongPerson)).ShouldBe("permissions.rule_not_found");

        (await admin.IdentityDeleteAsync(UserRules(UsersTestKit.IdOf(one), $"/{Id(ruleId)}"))).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var gone = await admin.IdentityDeleteAsync(UserRules(UsersTestKit.IdOf(one), $"/{Id(ruleId)}"));
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(gone)).ShouldBe("permissions.rule_not_found");
    }

    [Fact]
    public async Task Lifting_a_denial_gives_back_what_it_took_so_the_caller_must_hold_that_and_nobody_can_lift_a_denial_given_to_themselves_that_takes_what_they_would_then_exceed()
    {
        var admin = await AdministratorAsync(platform);
        var role = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "view"));
        var viewer = await TestAccounts.CreateUserAsync(Identity, roleCodes: role);
        var denied = await SaveRuleAsync(admin, viewer.Id, CompanyPage, "view", "deny", "restricted");
        var ruleId = RuleIdOf(denied, CompanyPage, "view");

        var without = await ManagerAsync(platform);
        using (var refused = await without.IdentityDeleteAsync(UserRules(viewer.Id, $"/{Id(ruleId)}")))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(refused)).ShouldBe("permissions.exceeds_yours");
            (await MessageAsync(refused)).ShouldContain(CompanyView);
        }

        // The person themselves, given the means to manage access by another role, cannot undo what was done to them: they do not hold what it took.
        var managers = await TestAccounts.CreateRoleAsync(Identity, [.. Management]);
        await TestAccounts.AssignRoleAsync(Identity, viewer.Id, managers);
        var themselves = await Visitor.SignInAsync(platform, viewer);
        using (var self = await themselves.IdentityDeleteAsync(UserRules(viewer.Id, $"/{Id(ruleId)}")))
        {
            self.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(self)).ShouldBe("permissions.exceeds_yours");
        }

        RulesOf(await ReadRulesAsync(admin, viewer.Id)).ShouldBe([$"{CompanyPage}|view|deny"]);

        var holder = await ManagerAsync(platform, (CompanyPage, "view"));
        (await holder.IdentityDeleteAsync(UserRules(viewer.Id, $"/{Id(ruleId)}"))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Lifting_a_denial_that_gives_back_nothing_because_no_role_grants_it_needs_nothing_of_the_caller()
    {
        var admin = await AdministratorAsync(platform);
        var id = UsersTestKit.IdOf(await PersonAsync(admin));
        var rules = await SaveRuleAsync(admin, id, CompanyPage, "view", "deny", "just in case");
        var caller = await ManagerAsync(platform);

        (await caller.IdentityDeleteAsync(UserRules(id, $"/{Id(RuleIdOf(rules, CompanyPage, "view"))}"))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // --- the record of it -------------------------------------------------------------------------------------------------------------------------------

    private static (string Type, string Before, string After, string? Reason)[] Entries(IEnumerable<TestAccounts.ActivityRow> rows) =>
    [
        .. rows
            .Where(row => row.Type is ActivityTypes.GrantPermission or ActivityTypes.RevokePermission)
            .Select(row => (row.Type, row.Old!.Value.StringProperty("effect")!, row.New!.Value.StringProperty("effect")!, row.New!.Value.StringProperty("reason"))),
    ];

    [Fact]
    public async Task Each_rule_given_changed_or_lifted_is_one_entry_against_the_person_a_grant_or_a_revoke_by_what_it_does_to_them_with_the_rule_before_and_after()
    {
        var admin = await AdministratorAsync(platform);
        var person = await PersonAsync(admin);
        var id = UsersTestKit.IdOf(person);

        await SaveRuleAsync(admin, id, CompanyPage, "view", "grant", "cover");
        await SaveRuleAsync(admin, id, CompanyPage, "view", "grant", "cover");
        var denied = await SaveRuleAsync(admin, id, CompanyPage, "view", "deny", "no more");
        await SaveRuleAsync(admin, id, CompanyPage, "view", "deny", "no more, and here is why");
        var lifted = await admin.IdentityDeleteAsync(UserRules(id, $"/{Id(RuleIdOf(denied, CompanyPage, "view"))}"));
        lifted.StatusCode.ShouldBe(HttpStatusCode.OK);
        await SaveRuleAsync(admin, id, BranchPage, "edit", "deny", "never");

        var rows = await TestAccounts.ActivityOfAsync(platform, "User", id);

        rows.Select(row => row.Type).Where(type => type != ActivityTypes.Create).ShouldBe(
        [
            ActivityTypes.GrantPermission,
            ActivityTypes.RevokePermission,
            ActivityTypes.RevokePermission,
            ActivityTypes.GrantPermission,
            ActivityTypes.RevokePermission,
        ]);
        rows.Where(row => row.Type != ActivityTypes.Create).ShouldAllBe(row => row.UserId == admin.User.Id);

        Entries(rows).ShouldBe(
        [
            (ActivityTypes.GrantPermission, "none", "grant", "cover"),
            (ActivityTypes.RevokePermission, "grant", "deny", "no more"),
            (ActivityTypes.RevokePermission, "deny", "deny", "no more, and here is why"),
            (ActivityTypes.GrantPermission, "deny", "none", null),
            (ActivityTypes.RevokePermission, "none", "deny", "never"),
        ]);

        var grant = rows.First(row => row.Type == ActivityTypes.GrantPermission);
        grant.New!.Value.StringProperty("node").ShouldBe(CompanyPage);
        grant.New!.Value.StringProperty("action").ShouldBe("view");
        grant.Description.ShouldContain("Granted");
        grant.Metadata!.Value.StringProperty("nodeName").ShouldBe("Company");
        grant.Metadata!.Value.StringProperty("label").ShouldBe(person.StringProperty("username"));
        rows.Where(row => row.Type == ActivityTypes.RevokePermission).First().Description.ShouldContain("Took away");
        rows.Select(row => row.Type).ShouldNotContain(ActivityTypes.Update, "a rule is not an update of the person");
    }

    [Fact]
    public async Task A_refused_rule_leaves_nothing_in_the_activity_log()
    {
        var admin = await AdministratorAsync(platform);
        var manager = await ManagerAsync(platform);
        var id = UsersTestKit.IdOf(await PersonAsync(admin));

        (await manager.IdentityPostAsync(UserRules(id), new { node = CompanyPage, action = "view", effect = "grant" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.IdentityPostAsync(UserRules(id), new { node = CompanyPage, action = "view", effect = "deny" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await TestAccounts.ActivityOfAsync(platform, "User", id)).Select(row => row.Type).ShouldBe([ActivityTypes.Create]);
    }

    // --- the version ---------------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Rules_are_immediate_and_do_not_move_the_persons_version_so_the_access_page_and_the_profile_stay_valid()
    {
        var admin = await AdministratorAsync(platform);
        var person = await PersonAsync(admin);
        var id = UsersTestKit.IdOf(person);
        var before = await AccessVersionAsync(admin, id);

        var saved = await SaveRuleAsync(admin, id, CompanyPage, "view", "grant");
        await SaveRuleAsync(admin, id, CompanyPage, "view", "deny", "reason");
        using var lifted = await admin.IdentityDeleteAsync(UserRules(id, $"/{Id(RuleIdOf(saved, CompanyPage, "view"))}"));

        VersionOf(saved).ShouldBe(before);
        VersionOf(await lifted.ReadJsonAsync()).ShouldBe(before);
        (await AccessVersionAsync(admin, id)).ShouldBe(before);
        using var edit = await admin.IdentityPutAsync(UsersTestKit.Url(id), new { displayName = "Edited after the rules", email = person.StringProperty("email"), version = UsersTestKit.VersionOf(person) });
        edit.StatusCode.ShouldBe(HttpStatusCode.OK, "the profile read before the rules is still current");
    }
}
