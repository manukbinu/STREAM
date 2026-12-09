using System.Text.Json;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Organization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Users;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.Services.IntegrationTests.UsersTestKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The rules no permission can talk its way past, each with its stable code and its test: nobody manages a person who has more access than they have, and the last active
/// System Administrator can be neither switched off, nor deleted, nor lose the role.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class UsersSafeguardsTests(PlatformFixture platform)
{
    private IServiceProvider Identity => platform.Identity.Services;

    /// <summary>Someone who may do everything to people and their access, but only within their own companies: they have the company (or the one branch) and nothing else.</summary>
    private async Task<Visitor> LimitedAsync(long companyId, long? branchId = null)
    {
        var caller = await WithAsync(
            platform,
            UserPermission("view"),
            UserPermission("edit"),
            UserPermission("delete"),
            UserPermission("restore"),
            AccessPermission("view"),
            AccessPermission("edit"));
        await TestAccounts.GiveAccessAsync(Identity, caller.User.Id, companyId, branchId);
        return caller;
    }

    private async Task<JsonElement> PersonWithAccessAsync(Visitor admin, long? companyId = null, long? branchId = null)
    {
        var person = await CreateUserAsync(admin);
        if (companyId is { } company)
        {
            await TestAccounts.GiveAccessAsync(Identity, IdOf(person), company, branchId);
        }

        return person;
    }

    /// <summary>Every change a caller can make to a person, so each rule is checked against all of them.</summary>
    private static List<(string Name, Func<Task<HttpResponseMessage>> Send)> Changes(Visitor caller, JsonElement person)
    {
        var id = IdOf(person);
        return
        [
            ("edit", () => caller.IdentityPutAsync(Url(id), new { displayName = "Changed by the caller", email = person.StringProperty("email"), version = VersionOf(person) })),
            ("activate", () => caller.IdentityPostAsync(Url(id, "activate"))),
            ("deactivate", () => caller.IdentityPostAsync(Url(id, "deactivate"))),
            ("reset", () => caller.IdentityPostAsync(Url(id, "reset-password"), new { newPassword = "a-password-set-by-the-caller-1" })),
            ("delete", () => caller.IdentityDeleteAsync(Url(id))),
            ("restore", () => caller.IdentityPostAsync(Url(id, "restore"))),
            ("access", () => caller.IdentityPutAsync(Url(id, "access"), new { version = 1, roleIds = Array.Empty<long>(), companies = Array.Empty<object>() })),
        ];
    }

    private static async Task ShouldBeRefusedAsOutsideTheCallersScopeAsync(Visitor caller, Visitor admin, JsonElement person)
    {
        foreach (var (name, send) in Changes(caller, person))
        {
            using var response = await send();
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, name);
            (await CodeAsync(response)).ShouldBe("user.outside_your_scope", name);
        }

        // Nothing happened to them.
        using var after = await admin.IdentityGetAsync(Url(IdOf(person)));
        var unchanged = await after.ReadJsonAsync();
        unchanged.StringProperty("displayName").ShouldBe(person.StringProperty("displayName"));
        unchanged.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        unchanged.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
        VersionOf(unchanged).ShouldBe(VersionOf(person));
    }

    // --- somebody without every company -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_caller_cannot_change_a_person_who_has_a_company_that_is_not_theirs()
    {
        var admin = await AdministratorAsync(platform);
        var mine = await TestAccounts.CreateCompanyAsync(platform);
        var theirs = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await LimitedAsync(mine);

        await ShouldBeRefusedAsOutsideTheCallersScopeAsync(caller, admin, await PersonWithAccessAsync(admin, theirs));
    }

    [Fact]
    public async Task One_company_outside_is_enough_even_when_the_rest_is_inside()
    {
        var admin = await AdministratorAsync(platform);
        var mine = await TestAccounts.CreateCompanyAsync(platform);
        var theirs = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await LimitedAsync(mine);
        var person = await PersonWithAccessAsync(admin, mine);
        await TestAccounts.GiveAccessAsync(Identity, IdOf(person), theirs);

        await ShouldBeRefusedAsOutsideTheCallersScopeAsync(caller, admin, person);
    }

    [Fact]
    public async Task A_caller_cannot_change_a_person_who_may_use_every_company()
    {
        var admin = await AdministratorAsync(platform);
        var mine = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await LimitedAsync(mine);
        var created = await CreateUserAsync(admin);
        await TestAccounts.GrantAllCompaniesAsync(Identity, IdOf(created));
        using var read = await admin.IdentityGetAsync(Url(IdOf(created)));
        var person = await read.ReadJsonAsync();

        await ShouldBeRefusedAsOutsideTheCallersScopeAsync(caller, admin, person);
    }

    [Fact]
    public async Task A_caller_with_one_branch_cannot_change_a_person_who_has_the_whole_company_or_another_branch_of_it()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var mine = await TestAccounts.CreateBranchAsync(platform, company);
        var other = await TestAccounts.CreateBranchAsync(platform, company);
        var caller = await LimitedAsync(company, mine);

        await ShouldBeRefusedAsOutsideTheCallersScopeAsync(caller, admin, await PersonWithAccessAsync(admin, company));
        await ShouldBeRefusedAsOutsideTheCallersScopeAsync(caller, admin, await PersonWithAccessAsync(admin, company, other));
    }

    [Fact]
    public async Task A_caller_changes_a_person_whose_access_lies_inside_their_own_and_one_who_has_none_at_all()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var caller = await LimitedAsync(company);

        foreach (var person in new[] { await PersonWithAccessAsync(admin), await PersonWithAccessAsync(admin, company), await PersonWithAccessAsync(admin, company, branch) })
        {
            using var response = await caller.IdentityPutAsync(Url(IdOf(person)), new { displayName = "Changed by the caller", email = person.StringProperty("email"), version = VersionOf(person) });
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task A_caller_with_one_branch_changes_a_person_who_has_that_branch()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var branch = await TestAccounts.CreateBranchAsync(platform, company);
        var caller = await LimitedAsync(company, branch);
        var person = await PersonWithAccessAsync(admin, company, branch);

        using var response = await caller.IdentityPostAsync(Url(IdOf(person), "deactivate"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_person_with_every_company_changes_anybody_including_someone_who_has_every_company_too()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var everything = await CreateUserAsync(admin);
        await TestAccounts.GrantAllCompaniesAsync(Identity, IdOf(everything));
        var inCompany = await PersonWithAccessAsync(admin, company);

        (await admin.IdentityPostAsync(Url(IdOf(everything), "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityPostAsync(Url(IdOf(inCompany), "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Looking_is_not_changing_a_caller_may_read_any_person_and_any_access_page_they_have_the_permission_for()
    {
        var admin = await AdministratorAsync(platform);
        var mine = await TestAccounts.CreateCompanyAsync(platform);
        var theirs = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await LimitedAsync(mine);
        var person = await PersonWithAccessAsync(admin, theirs);

        (await caller.IdentityGetAsync(Url(IdOf(person)))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await caller.IdentityGetAsync(Url(IdOf(person), "access"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await caller.IdentityGetAsync(Users)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_caller_changes_their_own_name_whatever_their_scope_because_their_own_access_is_inside_it()
    {
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await LimitedAsync(company);
        using var read = await caller.IdentityGetAsync(Url(caller.User.Id));
        var me = await read.ReadJsonAsync();

        using var response = await caller.IdentityPutAsync(Url(caller.User.Id), new { displayName = "My new name", email = me.StringProperty("email"), version = VersionOf(me) });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_company_that_is_switched_off_or_deleted_still_counts_as_the_callers_so_nothing_is_lost_by_switching_it_off()
    {
        var admin = await AdministratorAsync(platform);
        var company = await TestAccounts.CreateCompanyAsync(platform);
        var caller = await LimitedAsync(company);
        var person = await PersonWithAccessAsync(admin, company);

        await TestAccounts.ApplyOrgEventsAsync(platform, TestAccounts.CompanyEvent(company, OrgChangeKind.Updated, isActive: false));

        using var response = await caller.IdentityPostAsync(Url(IdOf(person), "deactivate"));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, "the company is switched off, but it is still theirs");
    }

    // --- the last administrator ----------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Runs something in a unit of work that is never committed, in which the person is the only active System Administrator: everyone else who holds the role is switched
    /// off inside the transaction, which is rolled back when it ends, so what is a fact for the test is never a fact for anybody else using the same database.
    /// The caller is an administrator with every permission and every company (set up as the request pipeline would).
    /// </summary>
    private async Task<T> AsTheOnlyAdministratorAsync<T>(long administratorId, Func<IServiceProvider, Task<T>> act)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE identity.users SET is_active = false
            WHERE id <> {administratorId} AND is_active AND NOT is_deleted
              AND id IN (SELECT ur.user_id FROM identity.user_roles ur JOIN identity.roles r ON r.id = ur.role_id
                         WHERE r.code = 'system-administrator' AND NOT ur.is_deleted AND NOT r.is_deleted)
            """, Ct);

        var caller = new SecuritySnapshot(
            1000,
            "caller",
            "Caller",
            IsActive: true,
            MustChangePassword: false,
            Version: 1,
            [.. PermissionManifests.All.SelectMany(manifest => manifest.PermissionCodes()).Order(StringComparer.Ordinal)],
            [])
        {
            Scope = new OrgScope(true, null, null, []),
        };
        var http = new DefaultHttpContext();
        http.Items["erp.security.snapshot"] = caller;
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = http;

        try
        {
            return await act(scope.ServiceProvider);
        }
        finally
        {
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = null;
            await transaction.RollbackAsync(Ct);
        }
    }

    private async Task<long> NewAdministratorAsync() =>
        (await TestAccounts.CreateUserAsync(Identity, roleCodes: "system-administrator")).Id;

    [Fact]
    public async Task The_last_active_system_administrator_cannot_be_switched_off()
    {
        var administrator = await NewAdministratorAsync();

        var result = await AsTheOnlyAdministratorAsync(administrator, provider =>
            provider.GetRequiredService<IHandler<DeactivateUserCommand, UserDetail>>().HandleAsync(new DeactivateUserCommand(administrator), Ct));

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("user.last_administrator");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
        (await TestAccounts.ReadAsync(Identity, db => db.Users.Where(user => user.Id == administrator).Select(user => user.IsActive).SingleAsync(Ct))).ShouldBeTrue("nothing was written");
    }

    [Fact]
    public async Task The_last_active_system_administrator_cannot_be_deleted()
    {
        var administrator = await NewAdministratorAsync();

        var result = await AsTheOnlyAdministratorAsync(administrator, provider =>
            provider.GetRequiredService<IHandler<DeleteUserCommand, Unit>>().HandleAsync(new DeleteUserCommand(administrator), Ct));

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("user.last_administrator");
        (await TestAccounts.ReadAsync(Identity, db => db.Users.AnyAsync(user => user.Id == administrator, Ct))).ShouldBeTrue("the person is still there");
    }

    [Fact]
    public async Task The_last_active_system_administrator_cannot_lose_the_role_but_can_keep_it_through_a_save_that_leaves_it_alone()
    {
        var administrator = await NewAdministratorAsync();

        var (lose, keep) = await AsTheOnlyAdministratorAsync(administrator, async provider =>
        {
            var form = (await provider.GetRequiredService<IHandler<GetUserAccessQuery, UserAccess>>().HandleAsync(new GetUserAccessQuery(administrator), Ct)).Value;
            var save = provider.GetRequiredService<IHandler<SaveUserAccessCommand, UserAccess>>();
            var kept = form.Roles.Where(role => role.Assigned).Select(role => role.Id).ToList();

            var losing = await save.HandleAsync(new SaveUserAccessCommand(administrator, form.Version, [], [], null, null), Ct);
            var keeping = await save.HandleAsync(new SaveUserAccessCommand(administrator, form.Version, kept, [], null, null), Ct);
            return (losing, keeping);
        });

        lose.IsFailure.ShouldBeTrue();
        lose.Error.Code.ShouldBe("user.last_administrator");
        keep.IsSuccess.ShouldBeTrue("nothing to change is nothing refused");
    }

    [Fact]
    public async Task A_second_active_administrator_makes_every_one_of_those_allowed_and_a_switched_off_one_does_not_count()
    {
        var admin = await AdministratorAsync(platform);
        var first = await CreateUserAsync(admin);
        var second = await CreateUserAsync(admin);
        foreach (var person in new[] { first, second })
        {
            await TestAccounts.AssignRoleAsync(Identity, IdOf(person), "system-administrator");
        }

        // Two active administrators besides the one signed in: either may be switched off.
        (await admin.IdentityPostAsync(Url(IdOf(first), "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityPostAsync(Url(IdOf(second), "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK, "the signed-in administrator is still active");
        (await admin.IdentityDeleteAsync(Url(IdOf(first)))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_switched_off_administrator_can_lose_the_role_whoever_else_holds_it()
    {
        var administrator = await NewAdministratorAsync();
        await TestAccounts.DeactivateUserAsync(Identity, administrator);

        var result = await AsTheOnlyAdministratorAsync(administrator, async provider =>
        {
            var form = (await provider.GetRequiredService<IHandler<GetUserAccessQuery, UserAccess>>().HandleAsync(new GetUserAccessQuery(administrator), Ct)).Value;
            return await provider.GetRequiredService<IHandler<SaveUserAccessCommand, UserAccess>>().HandleAsync(new SaveUserAccessCommand(administrator, form.Version, [], [], null, null), Ct);
        });

        result.IsSuccess.ShouldBeTrue("someone who is switched off is not an active holder, so losing the role costs nothing");
    }
}
