using System.Text.Json;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Roles;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.Services.IntegrationTests.Permissions.PermissionsTestKit;

namespace CompanyERP.Services.IntegrationTests.Permissions;

/// <summary>
/// <c>/api/v1/administration/roles/{id}/users</c>: the people who hold a role, and giving or taking the role from the role's side, under the same safeguards as a person's
/// access page.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class RoleMembersEndpointTests(PlatformFixture platform)
{
    private IServiceProvider Identity => platform.Identity.Services;

    private static async Task<(long Id, string Code)> RoleAsync(Visitor admin, params (string Page, string Action)[] grants)
    {
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        if (grants.Length > 0)
        {
            await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), [.. grants.Select(grant => Grant(grant.Page, grant.Action))]);
        }

        return (id, role.StringProperty("code")!);
    }

    private static async Task<JsonElement> ListAsync(Visitor caller, long roleId, string query = "")
    {
        using var response = await caller.IdentityGetAsync(RoleUsers(roleId, query));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static long[] IdsOf(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt64())];

    // --- the people of a role -------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_has_the_platforms_paging_envelope_and_the_agreed_fields()
    {
        var admin = await AdministratorAsync(platform);
        var (id, code) = await RoleAsync(admin);
        var person = await UsersTestKit.CreateUserAsync(admin, displayName: "Grace Hopper");
        await TestAccounts.AssignRoleAsync(Identity, UsersTestKit.IdOf(person), code);

        var page = await ListAsync(admin, id, "?pageSize=5");

        page.PropertyNames().ShouldBe(["items", "page", "pageSize", "totalCount", "totalPages", "hasPrevious", "hasNext"]);
        page.GetProperty("totalCount").GetInt32().ShouldBe(1);
        var item = page.GetProperty("items").EnumerateArray().Single();
        item.PropertyNames().ShouldBe(["id", "username", "displayName", "isActive"]);
        item.GetProperty("id").GetInt64().ShouldBe(UsersTestKit.IdOf(person));
        item.StringProperty("displayName").ShouldBe("Grace Hopper");
        item.GetProperty("isActive").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_role_nobody_holds_has_an_empty_list_and_a_role_that_does_not_exist_is_a_404()
    {
        var admin = await AdministratorAsync(platform);
        var (id, _) = await RoleAsync(admin);

        (await ListAsync(admin, id)).GetProperty("items").GetArrayLength().ShouldBe(0);

        using var response = await admin.IdentityGetAsync(RoleUsers(long.MaxValue));
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(response)).ShouldBe("role.not_found");
    }

    [Fact]
    public async Task The_list_pages_sorts_searches_and_never_overlaps()
    {
        var admin = await AdministratorAsync(platform);
        var (id, code) = await RoleAsync(admin);
        var prefix = $"mem-{Guid.NewGuid():N}"[..12];
        var people = new List<long>();
        for (var index = 0; index < 5; index++)
        {
            var person = await UsersTestKit.CreateUserAsync(admin, username: $"{prefix}-{index}", displayName: index % 2 == 0 ? "Even Person" : "Odd Person");
            await TestAccounts.AssignRoleAsync(Identity, UsersTestKit.IdOf(person), code);
            people.Add(UsersTestKit.IdOf(person));
        }

        var seen = new List<long>();
        for (var page = 1; page <= 3; page++)
        {
            var body = await ListAsync(admin, id, $"?pageSize=2&page={page}&sortBy=username");
            body.GetProperty("totalCount").GetInt32().ShouldBe(5);
            body.GetProperty("totalPages").GetInt32().ShouldBe(3);
            seen.AddRange(IdsOf(body));
        }

        seen.ShouldBe(people, "ordered by username, each person once");
        IdsOf(await ListAsync(admin, id, "?sortBy=username&sortDirection=desc&pageSize=1")).ShouldBe([people[^1]]);
        (await ListAsync(admin, id, $"?search={prefix}-3")).GetProperty("totalCount").GetInt32().ShouldBe(1);
        (await ListAsync(admin, id, "?search=EVEN%20person")).GetProperty("totalCount").GetInt32().ShouldBe(3, "search ignores case and looks in the display name");
        (await ListAsync(admin, id, $"?search={prefix}%25")).GetProperty("totalCount").GetInt32().ShouldBe(0, "a percent sign in a search is a letter, not a wildcard");
    }

    [Fact]
    public async Task The_status_filter_shows_the_switched_off_and_a_person_who_was_deleted_is_not_among_the_people_of_the_role()
    {
        var admin = await AdministratorAsync(platform);
        var (id, code) = await RoleAsync(admin);
        var on = await UsersTestKit.CreateUserAsync(admin);
        var off = await UsersTestKit.CreateUserAsync(admin);
        var gone = await UsersTestKit.CreateUserAsync(admin);
        foreach (var person in new[] { on, off, gone })
        {
            await TestAccounts.AssignRoleAsync(Identity, UsersTestKit.IdOf(person), code);
        }

        (await admin.IdentityPostAsync(UsersTestKit.Url(UsersTestKit.IdOf(off), "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityDeleteAsync(UsersTestKit.Url(UsersTestKit.IdOf(gone)))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        IdsOf(await ListAsync(admin, id)).Order().ShouldBe([.. new[] { UsersTestKit.IdOf(on), UsersTestKit.IdOf(off) }.Order()]);
        IdsOf(await ListAsync(admin, id, "?status=active")).ShouldBe([UsersTestKit.IdOf(on)]);
        IdsOf(await ListAsync(admin, id, "?status=inactive")).ShouldBe([UsersTestKit.IdOf(off)]);
        IdsOf(await ListAsync(admin, id, "?status=deleted")).ShouldBe([UsersTestKit.IdOf(gone)]);

        using var bad = await admin.IdentityGetAsync(RoleUsers(id, "?status=nonsense"));
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(bad)).ShouldBe(["status"]);
    }

    [Fact]
    public async Task Only_the_people_of_that_role_are_listed()
    {
        var admin = await AdministratorAsync(platform);
        var (first, firstCode) = await RoleAsync(admin);
        var (second, secondCode) = await RoleAsync(admin);
        var one = await UsersTestKit.CreateUserAsync(admin);
        var other = await UsersTestKit.CreateUserAsync(admin);
        await TestAccounts.AssignRoleAsync(Identity, UsersTestKit.IdOf(one), firstCode);
        await TestAccounts.AssignRoleAsync(Identity, UsersTestKit.IdOf(other), secondCode);

        IdsOf(await ListAsync(admin, first)).ShouldBe([UsersTestKit.IdOf(one)]);
        IdsOf(await ListAsync(admin, second)).ShouldBe([UsersTestKit.IdOf(other)]);
    }

    // --- giving a role ----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Giving_a_role_makes_the_person_one_of_its_people_and_answers_with_them()
    {
        var admin = await AdministratorAsync(platform);
        var (id, _) = await RoleAsync(admin, (CompanyPage, "view"));
        var person = await UsersTestKit.CreateUserAsync(admin, displayName: "Ada Lovelace");

        using var response = await admin.IdentityPostAsync(RoleUsers(id), new { userId = UsersTestKit.IdOf(person) });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var member = await response.ReadJsonAsync();
        member.PropertyNames().ShouldBe(["id", "username", "displayName", "isActive"]);
        member.GetProperty("id").GetInt64().ShouldBe(UsersTestKit.IdOf(person));
        IdsOf(await ListAsync(admin, id)).ShouldBe([UsersTestKit.IdOf(person)]);

        var effective = await EffectiveAsync(admin, Effective(UsersTestKit.IdOf(person)));
        AllowedBy(effective).ShouldBe([PermissionCodes.Administration.Basic.Companies.Company.View]);
    }

    [Fact]
    public async Task Giving_a_role_the_person_already_has_changes_nothing_and_is_not_an_error()
    {
        var admin = await AdministratorAsync(platform);
        var (id, _) = await RoleAsync(admin);
        var person = await UsersTestKit.CreateUserAsync(admin);
        (await admin.IdentityPostAsync(RoleUsers(id), new { userId = UsersTestKit.IdOf(person) })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var before = await AccessVersionAsync(admin, UsersTestKit.IdOf(person));

        using var again = await admin.IdentityPostAsync(RoleUsers(id), new { userId = UsersTestKit.IdOf(person) });

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        IdsOf(await ListAsync(admin, id)).Length.ShouldBe(1);
        (await AccessVersionAsync(admin, UsersTestKit.IdOf(person))).ShouldBe(before, "nothing was written");
        (await TestAccounts.ActivityOfAsync(platform, "User", UsersTestKit.IdOf(person))).Count(row => row.Type == ActivityTypes.ChangeUserRole).ShouldBe(1);
    }

    private static async Task<long> AccessVersionAsync(Visitor caller, long userId)
    {
        using var response = await caller.IdentityGetAsync(UsersTestKit.Url(userId, "access"));
        return (await response.ReadJsonAsync()).GetProperty("version").GetInt64();
    }

    [Fact]
    public async Task Giving_or_taking_a_role_moves_the_persons_version_so_an_access_page_read_before_it_cannot_be_saved_over_it()
    {
        var admin = await AdministratorAsync(platform);
        var (id, _) = await RoleAsync(admin);
        var person = await UsersTestKit.CreateUserAsync(admin);
        var read = await AccessVersionAsync(admin, UsersTestKit.IdOf(person));

        (await admin.IdentityPostAsync(RoleUsers(id), new { userId = UsersTestKit.IdOf(person) })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var afterGiving = await AccessVersionAsync(admin, UsersTestKit.IdOf(person));
        afterGiving.ShouldNotBe(read);

        using (var stale = await admin.IdentityPutAsync(UsersTestKit.Url(UsersTestKit.IdOf(person), "access"), new { version = read, roleIds = Array.Empty<long>(), companies = Array.Empty<object>() }))
        {
            stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeAsync(stale)).ShouldBe("conflict.stale_record");
        }

        (await admin.IdentityDeleteAsync(RoleUsers(id, $"/{Id(UsersTestKit.IdOf(person))}"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AccessVersionAsync(admin, UsersTestKit.IdOf(person))).ShouldNotBe(afterGiving, "taking it away moves it too");
    }

    [Fact]
    public async Task Giving_a_role_without_saying_who_is_a_400_and_a_person_or_role_that_does_not_exist_is_a_404()
    {
        var admin = await AdministratorAsync(platform);
        var (id, _) = await RoleAsync(admin);

        using (var nobody = await admin.IdentityPostAsync(RoleUsers(id), new { }))
        {
            nobody.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await FieldsAsync(nobody)).ShouldBe(["userId"]);
        }

        using (var noPerson = await admin.IdentityPostAsync(RoleUsers(id), new { userId = long.MaxValue }))
        {
            noPerson.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await CodeAsync(noPerson)).ShouldBe("user.not_found");
        }

        var person = await UsersTestKit.CreateUserAsync(admin);
        using var noRole = await admin.IdentityPostAsync(RoleUsers(long.MaxValue), new { userId = UsersTestKit.IdOf(person) });
        noRole.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(noRole)).ShouldBe("role.not_found");
    }

    [Fact]
    public async Task A_role_that_was_deleted_and_a_person_who_was_deleted_cannot_be_given()
    {
        var admin = await AdministratorAsync(platform);
        var (gone, _) = await RoleAsync(admin);
        (await admin.IdentityDeleteAsync($"{Roles}/{Id(gone)}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var person = await UsersTestKit.CreateUserAsync(admin);

        (await admin.IdentityPostAsync(RoleUsers(gone), new { userId = UsersTestKit.IdOf(person) })).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var (live, _) = await RoleAsync(admin);
        (await admin.IdentityDeleteAsync(UsersTestKit.Url(UsersTestKit.IdOf(person)))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.IdentityPostAsync(RoleUsers(live), new { userId = UsersTestKit.IdOf(person) })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // --- the safeguards of a person's access page ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_role_that_grants_more_than_the_caller_holds_can_be_neither_given_nor_taken_away_by_them_and_one_they_hold_everything_of_can()
    {
        var admin = await AdministratorAsync(platform);
        var caller = await ManagerAsync(platform, (CompanyPage, "view"));
        var (small, _) = await RoleAsync(admin, (CompanyPage, "view"));
        var (big, bigCode) = await RoleAsync(admin, (CompanyPage, "view"), (CompanyPage, "delete"));
        var person = await UsersTestKit.CreateUserAsync(admin);
        await TestAccounts.AssignRoleAsync(Identity, UsersTestKit.IdOf(person), bigCode);

        using (var give = await caller.IdentityPostAsync(RoleUsers(big), new { userId = UsersTestKit.IdOf(await UsersTestKit.CreateUserAsync(admin)) }))
        {
            give.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(give)).ShouldBe("access.role_exceeds_your_permissions");
        }

        using (var take = await caller.IdentityDeleteAsync(RoleUsers(big, $"/{Id(UsersTestKit.IdOf(person))}")))
        {
            take.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(take)).ShouldBe("access.role_exceeds_your_permissions");
        }

        IdsOf(await ListAsync(admin, big)).ShouldBe([UsersTestKit.IdOf(person)], "the refused calls changed nothing");

        (await caller.IdentityPostAsync(RoleUsers(small), new { userId = UsersTestKit.IdOf(person) })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await caller.IdentityDeleteAsync(RoleUsers(small, $"/{Id(UsersTestKit.IdOf(person))}"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_system_administrator_role_can_be_given_only_by_somebody_who_holds_everything_it_grants()
    {
        var admin = await AdministratorAsync(platform);
        var moduleAdministrator = await UsersTestKit.WithAsync(platform, [.. EveryPermissionExcept().Where(permission => permission.Page.StartsWith("administration.", StringComparison.Ordinal))]);
        var systemRole = await RoleIdAsync(Identity, "system-administrator");
        var person = await UsersTestKit.CreateUserAsync(admin);

        using (var refused = await moduleAdministrator.IdentityPostAsync(RoleUsers(systemRole), new { userId = UsersTestKit.IdOf(person) }))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a module administrator cannot make a system administrator");
            (await CodeAsync(refused)).ShouldBe("access.role_exceeds_your_permissions");
        }

        (await admin.IdentityPostAsync(RoleUsers(systemRole), new { userId = UsersTestKit.IdOf(person) })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_person_outside_the_callers_scope_cannot_be_given_a_role_or_have_one_taken_and_the_answer_is_the_same_as_on_the_access_page()
    {
        var admin = await AdministratorAsync(platform);
        var theirs = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await ManagerAsync(platform);
        var (id, code) = await RoleAsync(admin);
        var person = await UsersTestKit.CreateUserAsync(admin);
        await TestAccounts.GiveAccessAsync(Identity, UsersTestKit.IdOf(person), theirs);
        await TestAccounts.AssignRoleAsync(Identity, UsersTestKit.IdOf(person), code);

        using var give = await caller.IdentityPostAsync(RoleUsers(id), new { userId = UsersTestKit.IdOf(person) });
        give.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(give)).ShouldBe("user.outside_your_scope");

        using var take = await caller.IdentityDeleteAsync(RoleUsers(id, $"/{Id(UsersTestKit.IdOf(person))}"));
        take.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(take)).ShouldBe("user.outside_your_scope");
        IdsOf(await ListAsync(admin, id)).ShouldBe([UsersTestKit.IdOf(person)]);
    }

    [Fact]
    public async Task The_platforms_own_identity_has_no_roles_to_give_or_take()
    {
        var admin = await AdministratorAsync(platform);
        var (id, _) = await RoleAsync(admin);

        using var response = await admin.IdentityPostAsync(RoleUsers(id), new { userId = CompanyERP.SharedKernel.Identity.SystemIdentity.SystemUserId });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("user.system_immutable");
    }

    // --- taking a role away ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Taking_a_role_away_is_a_204_and_the_person_is_no_longer_one_of_its_people_and_taking_it_again_is_not_an_error()
    {
        var admin = await AdministratorAsync(platform);
        var (id, code) = await RoleAsync(admin, (CompanyPage, "view"));
        var person = await UsersTestKit.CreateUserAsync(admin);
        await TestAccounts.AssignRoleAsync(Identity, UsersTestKit.IdOf(person), code);

        (await admin.IdentityDeleteAsync(RoleUsers(id, $"/{Id(UsersTestKit.IdOf(person))}"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        IdsOf(await ListAsync(admin, id)).ShouldBeEmpty();
        AllowedBy(await EffectiveAsync(admin, Effective(UsersTestKit.IdOf(person)))).ShouldBeEmpty();

        (await admin.IdentityDeleteAsync(RoleUsers(id, $"/{Id(UsersTestKit.IdOf(person))}"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await TestAccounts.ActivityOfAsync(platform, "User", UsersTestKit.IdOf(person))).Count(row => row.Type == ActivityTypes.ChangeUserRole).ShouldBe(1, "the second call changed nothing, so it left no entry");
    }

    [Fact]
    public async Task Taking_a_role_from_a_person_who_does_not_exist_or_from_a_role_that_does_not_is_a_404()
    {
        var admin = await AdministratorAsync(platform);
        var (id, _) = await RoleAsync(admin);

        using var noPerson = await admin.IdentityDeleteAsync(RoleUsers(id, $"/{Id(long.MaxValue)}"));
        noPerson.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(noPerson)).ShouldBe("user.not_found");

        var person = await UsersTestKit.CreateUserAsync(admin);
        using var noRole = await admin.IdentityDeleteAsync(RoleUsers(long.MaxValue, $"/{Id(UsersTestKit.IdOf(person))}"));
        noRole.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(noRole)).ShouldBe("role.not_found");
    }

    [Fact]
    public async Task The_last_active_system_administrator_cannot_lose_the_role_and_while_another_is_active_it_can_be_taken()
    {
        var administrator = (await TestAccounts.CreateUserAsync(Identity, roleCodes: "system-administrator")).Id;
        var other = (await TestAccounts.CreateUserAsync(Identity, roleCodes: "system-administrator")).Id;
        var systemRole = await RoleIdAsync(Identity, "system-administrator");

        var (alone, together) = await TransactionalHelpers.AsTheOnlyAdministratorsAsync<(Result<Unit> Alone, Result<Unit> Together)>(Identity, TransactionalHelpers.EveryoneIs(), [administrator], async (provider, db) =>
        {
            var remove = provider.GetRequiredService<IHandler<RemoveRoleMemberCommand, Unit>>();
            var losing = await remove.HandleAsync(new RemoveRoleMemberCommand(systemRole, administrator), Ct);

            // Another administrator becomes active again inside the same transaction: now the first can lose it.
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.users SET is_active = true WHERE id = {other}", Ct);
            var sharing = await remove.HandleAsync(new RemoveRoleMemberCommand(systemRole, administrator), Ct);
            return (losing, sharing);
        });

        alone.IsFailure.ShouldBeTrue();
        alone.Error.Code.ShouldBe("user.last_administrator");
        alone.Error.Type.ShouldBe(ErrorType.Conflict);
        together.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_person_who_is_switched_off_can_lose_the_system_administrator_role_whoever_else_holds_it()
    {
        var off = (await TestAccounts.CreateUserAsync(Identity, roleCodes: "system-administrator")).Id;
        await TestAccounts.DeactivateUserAsync(Identity, off);
        var systemRole = await RoleIdAsync(Identity, "system-administrator");

        var result = await TransactionalHelpers.AsTheOnlyAdministratorsAsync(Identity, TransactionalHelpers.EveryoneIs(), [off], (provider, _) =>
            provider.GetRequiredService<IHandler<RemoveRoleMemberCommand, Unit>>().HandleAsync(new RemoveRoleMemberCommand(systemRole, off), Ct));

        result.IsSuccess.ShouldBeTrue("someone who is switched off is not an active holder, so losing the role costs nothing");
    }

    // --- the record of it -------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Each_change_is_one_change_user_role_entry_against_the_person_with_the_roles_before_and_after_like_the_access_page_writes_it()
    {
        var admin = await AdministratorAsync(platform);
        var (id, code) = await RoleAsync(admin);
        var person = await UsersTestKit.CreateUserAsync(admin);
        var personId = UsersTestKit.IdOf(person);

        await admin.IdentityPostAsync(RoleUsers(id), new { userId = personId });
        await admin.IdentityDeleteAsync(RoleUsers(id, $"/{Id(personId)}"));

        var entries = (await TestAccounts.ActivityOfAsync(platform, "User", personId)).Where(row => row.Type is ActivityTypes.ChangeUserRole or ActivityTypes.Update).ToList();

        entries.Select(row => row.Type).ShouldBe([ActivityTypes.ChangeUserRole, ActivityTypes.ChangeUserRole], "no generic update for the touched record");
        entries.ShouldAllBe(row => row.UserId == admin.User.Id);

        var added = entries[0];
        added.Description.ShouldContain("added");
        added.Old!.Value.GetProperty("roles").GetArrayLength().ShouldBe(0);
        var after = added.New!.Value.GetProperty("roles").EnumerateArray().Single();
        after.GetProperty("code").GetString().ShouldBe(code);
        after.GetProperty("id").GetInt64().ShouldBe(id);

        var removed = entries[1];
        removed.Description.ShouldContain("removed");
        removed.Old!.Value.GetProperty("roles").EnumerateArray().Single().GetProperty("code").GetString().ShouldBe(code);
        removed.New!.Value.GetProperty("roles").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_refused_call_leaves_nothing_in_the_activity_log()
    {
        var admin = await AdministratorAsync(platform);
        var caller = await ManagerAsync(platform);
        var (id, _) = await RoleAsync(admin, (CompanyPage, "delete"));
        var person = await UsersTestKit.CreateUserAsync(admin);

        (await caller.IdentityPostAsync(RoleUsers(id), new { userId = UsersTestKit.IdOf(person) })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await TestAccounts.ActivityOfAsync(platform, "User", UsersTestKit.IdOf(person))).ShouldNotContain(row => row.Type == ActivityTypes.ChangeUserRole);
    }
}
