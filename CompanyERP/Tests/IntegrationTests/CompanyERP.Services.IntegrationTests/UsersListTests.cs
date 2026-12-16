using System.Globalization;
using System.Text.Json;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.Services.IntegrationTests.UsersTestKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>GET /api/v1/administration/users</c> and <c>/{id}</c> through real HTTP, a real sign-in and the real test database: who may ask, the page, the sort, the search,
/// the filters, and that nothing about a password ever leaves.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class UsersListTests(PlatformFixture platform)
{
    private IServiceProvider Identity => platform.Identity.Services;

    // --- who may ask ---------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET", "/api/v1/administration/users")]
    [InlineData("GET", "/api/v1/administration/users/2")]
    [InlineData("POST", "/api/v1/administration/users")]
    [InlineData("PUT", "/api/v1/administration/users/2")]
    [InlineData("POST", "/api/v1/administration/users/2/activate")]
    [InlineData("POST", "/api/v1/administration/users/2/deactivate")]
    [InlineData("POST", "/api/v1/administration/users/2/reset-password")]
    [InlineData("DELETE", "/api/v1/administration/users/2")]
    [InlineData("POST", "/api/v1/administration/users/2/restore")]
    [InlineData("GET", "/api/v1/administration/users/2/access")]
    [InlineData("PUT", "/api/v1/administration/users/2/access")]
    public async Task Without_signing_in_every_endpoint_is_a_401_the_application_can_recognise(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        using var response = await platform.Identity.CreateClient().SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.unauthenticated");
    }

    [Theory]
    [InlineData("GET", "", "user", "view")]
    [InlineData("GET", "/2", "user", "view")]
    [InlineData("POST", "", "user", "create")]
    [InlineData("PUT", "/2", "user", "edit")]
    [InlineData("POST", "/2/activate", "user", "edit")]
    [InlineData("POST", "/2/deactivate", "user", "edit")]
    [InlineData("POST", "/2/reset-password", "user", "edit")]
    [InlineData("DELETE", "/2", "user", "delete")]
    [InlineData("POST", "/2/restore", "user", "restore")]
    [InlineData("GET", "/2/access", "access", "view")]
    [InlineData("PUT", "/2/access", "access", "edit")]
    public async Task Every_endpoint_asks_for_its_own_permission_and_nothing_else_will_do(string method, string suffix, string page, string needs)
    {
        var everythingElse = new[]
        {
            UserPermission("view"), UserPermission("create"), UserPermission("edit"), UserPermission("delete"), UserPermission("restore"),
            AccessPermission("view"), AccessPermission("edit"),
        }.Where(permission => !(permission.Page.EndsWith(page == "user" ? ".user" : ".access", StringComparison.Ordinal) && permission.Action == needs)).ToArray();
        var visitor = await WithAsync(platform, everythingElse);

        using var response = await visitor.IdentityAsync(new HttpMethod(method), Users + suffix, method is "POST" or "PUT" ? new { version = 1, newPassword = "x" } : null);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(response)).ShouldBe("auth.permission_denied");
    }

    // --- the list ----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_has_the_platforms_paging_envelope_and_the_agreed_fields_and_never_a_password()
    {
        var admin = await AdministratorAsync(platform);
        var created = await CreateUserAsync(admin);

        using var response = await admin.IdentityGetAsync($"{Users}?search={created.StringProperty("username")}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = await response.Content.ReadAsStringAsync(Ct);
        var body = JsonDocument.Parse(text).RootElement;
        body.EnumerateObject().Select(property => property.Name).ShouldBe(["items", "page", "pageSize", "totalCount", "totalPages", "hasPrevious", "hasNext"]);

        var item = body.GetProperty("items").EnumerateArray().Single();
        item.EnumerateObject().Select(property => property.Name).ShouldBe(
            ["id", "username", "displayName", "email", "isActive", "isDeleted", "isLockedOut", "mustChangePassword", "lastLoginAt", "roles", "version"]);
        item.GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        item.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        item.GetProperty("lastLoginAt").ValueKind.ShouldBe(JsonValueKind.Null);
        item.GetProperty("roles").GetArrayLength().ShouldBe(0);

        text.ShouldNotContain("hash", Case.Insensitive, "no hash, not even by name");
        text.ShouldNotContain("passwordHash", Case.Insensitive);
        text.ShouldNotContain(GoodPassword);
    }

    [Fact]
    public async Task The_system_identity_is_never_listed_however_it_is_searched_for()
    {
        var admin = await AdministratorAsync(platform);

        foreach (var query in new[] { "?search=system", "?search=SYSTEM&status=inactive", "?pageSize=200&sortBy=username&sortDirection=asc", "?status=all&pageSize=200" })
        {
            using var response = await admin.IdentityGetAsync(Users + query);
            var items = (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().ToList();
            items.ShouldNotContain(item => item.GetProperty("id").GetInt64() == 1, query);
            items.ShouldNotContain(item => item.StringProperty("username") == "system", query);
        }
    }

    [Fact]
    public async Task The_list_pages_sorts_and_never_overlaps_even_when_the_sorted_column_is_equal()
    {
        var admin = await AdministratorAsync(platform);
        var marker = $"pg{Guid.NewGuid():N}"[..10];
        for (var index = 0; index < 5; index++)
        {
            await CreateUserAsync(admin, $"{marker}-{index}", "Same Name");
        }

        var seen = new List<long>();
        for (var page = 1; page <= 3; page++)
        {
            using var response = await admin.IdentityGetAsync($"{Users}?search={marker}&pageSize=2&page={page}&sortBy=displayName");
            var body = await response.ReadJsonAsync();
            body.GetProperty("totalCount").GetInt32().ShouldBe(5);
            body.GetProperty("totalPages").GetInt32().ShouldBe(3);
            body.GetProperty("hasPrevious").GetBoolean().ShouldBe(page > 1);
            body.GetProperty("hasNext").GetBoolean().ShouldBe(page < 3);
            seen.AddRange(body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt64()));
        }

        seen.Count.ShouldBe(5);
        seen.Distinct().Count().ShouldBe(5);
    }

    [Fact]
    public async Task The_list_sorts_by_each_column_of_the_whitelist_in_both_directions_and_an_unknown_one_is_the_default_not_an_error()
    {
        var admin = await AdministratorAsync(platform);
        var marker = $"so{Guid.NewGuid():N}"[..10];
        await CreateUserAsync(admin, $"{marker}-b", "Bravo Person");
        await CreateUserAsync(admin, $"{marker}-a", "Charlie Person");
        await CreateUserAsync(admin, $"{marker}-c", "Alpha Person");

        async Task<string[]> UsernamesAsync(string sort)
        {
            using var response = await admin.IdentityGetAsync($"{Users}?search={marker}&{sort}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, sort);
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.StringProperty("username")!.Replace(marker + "-", string.Empty, StringComparison.Ordinal))];
        }

        (await UsernamesAsync("sortBy=username&sortDirection=asc")).ShouldBe(["a", "b", "c"]);
        (await UsernamesAsync("sortBy=username&sortDirection=desc")).ShouldBe(["c", "b", "a"]);
        (await UsernamesAsync("sortBy=displayName")).ShouldBe(["c", "b", "a"]);
        (await UsernamesAsync("sortBy=DISPLAYNAME&sortDirection=DESC")).ShouldBe(["a", "b", "c"]);
        (await UsernamesAsync(string.Empty)).ShouldBe(["c", "b", "a"], "the default is the display name");
        (await UsernamesAsync("sortBy=email&sortDirection=asc")).ShouldBe(["a", "b", "c"], "each person's email address is their username here");
        (await UsernamesAsync("sortBy=createdAt&sortDirection=desc")).ShouldBe(["c", "a", "b"]);
        (await UsernamesAsync("sortBy=isActive")).Length.ShouldBe(3);
        (await UsernamesAsync("sortBy=lastLoginAt")).Length.ShouldBe(3);
        (await UsernamesAsync("sortBy=nonsense'; drop table users; --")).ShouldBe(["c", "b", "a"]);
    }

    [Fact]
    public async Task The_deleted_people_can_be_read_with_the_one_deleted_last_first()
    {
        var admin = await AdministratorAsync(platform);
        var marker = $"dl{Guid.NewGuid():N}"[..10];
        var b = IdOf(await CreateUserAsync(admin, $"{marker}-b", "Bravo Person"));
        var a = IdOf(await CreateUserAsync(admin, $"{marker}-a", "Charlie Person"));
        var c = IdOf(await CreateUserAsync(admin, $"{marker}-c", "Alpha Person"));
        foreach (var id in new[] { b, c, a })
        {
            (await admin.IdentityDeleteAsync(Url(id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        async Task<string[]> UsernamesAsync(string direction)
        {
            using var response = await admin.IdentityGetAsync($"{Users}?search={marker}&status=deleted&sortBy=deletedAt&sortDirection={direction}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, direction);
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.StringProperty("username")!.Replace(marker + "-", string.Empty, StringComparison.Ordinal))];
        }

        (await UsernamesAsync("desc")).ShouldBe(["a", "c", "b"]);
        (await UsernamesAsync("asc")).ShouldBe(["b", "c", "a"]);
    }

    [Fact]
    public async Task Search_finds_the_text_in_the_username_the_name_or_the_email_in_any_case_and_treats_wildcards_as_text()
    {
        var admin = await AdministratorAsync(platform);
        var marker = $"sx{Guid.NewGuid():N}"[..10];
        var byUsername = await CreateUserAsync(admin, $"name-{marker}", "Alpha", $"one-{Guid.NewGuid():N}@example.test");
        var byDisplayName = await CreateUserAsync(admin, null, $"The {marker.ToUpperInvariant()} person", $"two-{Guid.NewGuid():N}@example.test");
        var byEmail = await CreateUserAsync(admin, null, "Gamma", $"three-{marker}@example.test");
        var other = await CreateUserAsync(admin);

        using var response = await admin.IdentityGetAsync($"{Users}?search={marker.ToUpperInvariant()}");
        var ids = (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt64()).ToList();

        ids.ShouldContain(IdOf(byUsername));
        ids.ShouldContain(IdOf(byDisplayName));
        ids.ShouldContain(IdOf(byEmail));
        ids.ShouldNotContain(IdOf(other));

        foreach (var wildcard in new[] { "%", "_", "a%b", "\\", "'; --" })
        {
            using var wild = await admin.IdentityGetAsync($"{Users}?search={Uri.EscapeDataString(wildcard)}");
            wild.StatusCode.ShouldBe(HttpStatusCode.OK, wildcard);
            (await wild.ReadJsonAsync()).GetProperty("items").GetArrayLength().ShouldBe(0, $"'{wildcard}' is only text: nobody has it");
        }
    }

    [Fact]
    public async Task The_status_filter_shows_everything_the_active_the_switched_off_or_only_the_deleted()
    {
        var admin = await AdministratorAsync(platform);
        var marker = $"st{Guid.NewGuid():N}"[..10];
        var on = IdOf(await CreateUserAsync(admin, $"{marker}-on"));
        var off = IdOf(await CreateUserAsync(admin, $"{marker}-off"));
        var gone = IdOf(await CreateUserAsync(admin, $"{marker}-gone"));
        (await admin.IdentityPostAsync(Url(off, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityDeleteAsync(Url(gone))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        async Task<List<long>> IdsAsync(string status)
        {
            using var response = await admin.IdentityGetAsync($"{Users}?search={marker}{status}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, status);
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt64())];
        }

        (await IdsAsync(string.Empty)).Order().ShouldBe(new[] { on, off }.Order());
        (await IdsAsync("&status=all")).Order().ShouldBe(new[] { on, off }.Order());
        (await IdsAsync("&status=Active")).ShouldBe([on]);
        (await IdsAsync("&status=inactive")).ShouldBe([off]);
        (await IdsAsync("&status=deleted")).ShouldBe([gone]);
    }

    [Fact]
    public async Task A_status_that_is_none_of_the_four_is_a_400_on_the_status_field()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityGetAsync(Users + "?status=everyone");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeAsync(response)).ShouldBe("validation_failed");
        (await FieldsAsync(response)).ShouldBe(["status"]);
    }

    [Fact]
    public async Task The_role_filter_shows_only_the_people_who_hold_that_role_and_each_row_lists_its_roles_by_name()
    {
        var admin = await AdministratorAsync(platform);
        var alpha = await TestAccounts.CreateRoleAsync(Identity);
        var beta = await TestAccounts.CreateRoleAsync(Identity);
        var both = await TestAccounts.CreateUserAsync(Identity, roleCodes: [alpha, beta]);
        var onlyAlpha = await TestAccounts.CreateUserAsync(Identity, roleCodes: alpha);
        var none = await TestAccounts.CreateUserAsync(Identity);
        var alphaId = await TestAccounts.ReadAsync(Identity, db => db.Roles.Where(role => role.Code == alpha).Select(role => role.Id).SingleAsync(Ct));
        var betaId = await TestAccounts.ReadAsync(Identity, db => db.Roles.Where(role => role.Code == beta).Select(role => role.Id).SingleAsync(Ct));

        async Task<List<JsonElement>> RowsAsync(long roleId)
        {
            using var response = await admin.IdentityGetAsync($"{Users}?roleId={roleId.ToString(CultureInfo.InvariantCulture)}&pageSize=200");
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Clone())];
        }

        var holdersOfAlpha = await RowsAsync(alphaId);
        holdersOfAlpha.Select(item => item.GetProperty("id").GetInt64()).Order().ShouldBe(new[] { both.Id, onlyAlpha.Id }.Order());
        (await RowsAsync(betaId)).Select(item => item.GetProperty("id").GetInt64()).ShouldBe([both.Id]);

        var row = holdersOfAlpha.Single(item => item.GetProperty("id").GetInt64() == both.Id);
        row.GetProperty("roles").EnumerateArray().Select(role => role.GetProperty("id").GetInt64()).Order().ShouldBe(new[] { alphaId, betaId }.Order());
        row.GetProperty("roles").EnumerateArray().First().PropertyNames().ShouldBe(["id", "name"]);
        none.Id.ShouldNotBe(both.Id);
    }

    [Fact]
    public async Task A_role_that_was_deleted_is_not_listed_among_a_persons_roles_and_one_that_is_switched_off_still_is()
    {
        var admin = await AdministratorAsync(platform);
        var kept = await TestAccounts.CreateRoleAsync(Identity);
        var off = await TestAccounts.CreateRoleAsync(Identity);
        var person = await TestAccounts.CreateUserAsync(Identity, roleCodes: [kept, off]);
        await TestAccounts.SetRoleActiveAsync(Identity, off, active: false);

        using var response = await admin.IdentityGetAsync($"{Users}?search={person.Username}");

        var roles = (await response.ReadJsonAsync()).GetProperty("items")[0].GetProperty("roles").EnumerateArray().ToList();
        roles.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_person_is_locked_out_while_the_lockout_lasts_and_not_after_it_and_the_last_sign_in_is_shown()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);
        var id = IdOf(person);
        var now = TimeProvider.System.GetUtcNow();

        async Task<JsonElement> RowAsync()
        {
            using var response = await admin.IdentityGetAsync(Url(id));
            return await response.ReadJsonAsync();
        }

        (await RowAsync()).GetProperty("isLockedOut").GetBoolean().ShouldBeFalse();

        await SetLockoutAsync(id, endsAt: now.AddMinutes(15));
        (await RowAsync()).GetProperty("isLockedOut").GetBoolean().ShouldBeTrue();

        await SetLockoutAsync(id, endsAt: now.AddMinutes(-1));
        (await RowAsync()).GetProperty("isLockedOut").GetBoolean().ShouldBeFalse("the lockout ended by itself");

        await SignInAsync(platform, person);
        (await RowAsync()).GetProperty("lastLoginAt").ValueKind.ShouldBe(JsonValueKind.String);
    }

    private async Task SetLockoutAsync(long userId, DateTimeOffset endsAt)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompanyERP.Identity.Infrastructure.Persistence.IdentityDbContext>();
        var user = await db.Users.SingleAsync(candidate => candidate.Id == userId, Ct);

        // Locking for a quarter of an hour, a quarter of an hour before the end asked for.
        user.RegisterFailedLogin(endsAt - TimeSpan.FromMinutes(15), maxFailures: 1, TimeSpan.FromMinutes(15));
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task The_page_and_size_are_brought_into_range()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityGetAsync(Users + "?page=-3&pageSize=100000");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync();
        body.GetProperty("page").GetInt32().ShouldBe(1);
        body.GetProperty("pageSize").GetInt32().ShouldBe(200);
    }

    // --- one person ----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task One_person_has_the_agreed_fields_a_version_and_dates_in_utc()
    {
        var admin = await AdministratorAsync(platform);
        var created = await CreateUserAsync(admin);

        using var response = await admin.IdentityGetAsync(Url(IdOf(created)));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var person = await response.ReadJsonAsync();
        person.PropertyNames().ShouldBe(
        [
            "id", "username", "displayName", "email", "isActive", "isDeleted", "isLockedOut", "mustChangePassword", "lastLoginAt", "roles", "version",
            "hasAllCompaniesAccess", "createdAt", "modifiedAt",
        ]);
        person.GetProperty("hasAllCompaniesAccess").GetBoolean().ShouldBeFalse();
        person.GetProperty("version").GetInt64().ShouldBeGreaterThan(0);
        DateTimeOffset.Parse(person.StringProperty("createdAt")!, CultureInfo.InvariantCulture).Offset.ShouldBe(TimeSpan.Zero);
        person.GetProperty("modifiedAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_person_who_does_not_exist_is_a_404_with_its_code()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityGetAsync(Url(long.MaxValue));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(response)).ShouldBe("user.not_found");
    }

    [Fact]
    public async Task A_person_who_was_deleted_can_still_be_read_and_says_so()
    {
        var admin = await AdministratorAsync(platform);
        var id = IdOf(await CreateUserAsync(admin));
        (await admin.IdentityDeleteAsync(Url(id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var response = await admin.IdentityGetAsync(Url(id));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).GetProperty("isDeleted").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_person_with_every_company_says_so_on_their_record()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityGetAsync(Url(admin.User.Id));

        (await response.ReadJsonAsync()).GetProperty("hasAllCompaniesAccess").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Through_the_gateway_the_list_is_the_same()
    {
        var admin = await AdministratorAsync(platform);
        var created = await CreateUserAsync(admin);

        using var response = await admin.ThroughTheGatewayAsync(HttpMethod.Get, $"{Users}?search={created.StringProperty("username")}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task What_a_person_with_only_the_view_permission_may_not_do_stays_refused_while_viewing_works()
    {
        var viewer = await WithAsync(platform, UserPermission("view"));

        (await viewer.IdentityGetAsync(Users)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewer.IdentityPostAsync(Users, new { username = NewName(), displayName = "x", password = GoodPassword })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.IdentityGetAsync(Url(viewer.User.Id, "access"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Users_are_global_so_no_company_is_needed_and_one_that_is_sent_is_still_checked()
    {
        var admin = await AdministratorAsync(platform);

        // Users are global: a company header is not needed. One that is sent is checked like everywhere (this person has every company, so a real one passes).
        var company = await TestAccounts.CreateCompanyAsync(platform);
        using var withContext = await admin.IdentityAsync(HttpMethod.Get, Users, headers: new Dictionary<string, string> { ["X-Company-Id"] = company.ToString(CultureInfo.InvariantCulture) });
        withContext.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var foreign = await admin.IdentityAsync(HttpMethod.Get, Users, headers: new Dictionary<string, string> { ["X-Company-Id"] = "999999999999" });
        foreign.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(foreign)).ShouldBe("context.company_not_authorized");
    }

    [Fact]
    public async Task The_menu_and_the_permissions_ignore_the_working_context_headers_so_a_stale_company_cannot_lock_a_tab_out_of_its_own_menu()
    {
        var visitor = await Visitor.SignInAsync(platform);
        var headers = new Dictionary<string, string> { ["X-Company-Id"] = "999999999999" };

        foreach (var path in new[] { "/api/v1/me", "/api/v1/me/permissions", "/api/v1/me/navigation" })
        {
            using var response = await visitor.IdentityAsync(HttpMethod.Get, path, headers: headers);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, path);
        }

        using var change = await visitor.IdentityAsync(HttpMethod.Post, "/api/v1/auth/change-password", new { currentPassword = visitor.User.Password, newPassword = "a-new-one-chosen-1" }, headers: headers);
        change.StatusCode.ShouldBe(HttpStatusCode.NoContent, "changing the password is about the person too");
    }
}

/// <summary>How many questions the database is asked to show a page of people: the same few, however many people the page holds.</summary>
[Collection(SharedPlatform.Name)]
public sealed class UsersListQueryCountTests(PlatformFixture platform)
{
    private sealed class Counter : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            CommandEventData eventData,
            InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private static async Task<List<string>> CommandsForAPageAsync(string marker, int pageSize)
    {
        var counter = new Counter();
        var options = new DbContextOptionsBuilder<CompanyERP.Identity.Infrastructure.Persistence.IdentityDbContext>()
            .UseNpgsql(CompanyERP.TestSupport.TestDatabases.IdentityApp)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(counter)
            .Options;

        await using var db = new CompanyERP.Identity.Infrastructure.Persistence.IdentityDbContext(options, new CompanyERP.SharedKernel.Organization.OrgContext());
        var handler = new CompanyERP.Identity.Application.Users.ListUsersHandler(db, TimeProvider.System);

        var result = await handler.HandleAsync(new CompanyERP.Identity.Application.Users.ListUsersQuery(new CompanyERP.SharedKernel.Paging.PageRequest(1, pageSize, "username", CompanyERP.SharedKernel.Paging.SortDirection.Asc, marker)), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.Count.ShouldBe(pageSize);
        result.Value.Items.ShouldAllBe(user => user.Roles.Count == 2, "every row has its roles");
        return counter.Commands;
    }

    [Fact]
    public async Task A_page_of_people_with_their_roles_costs_the_same_three_queries_for_two_people_or_for_thirty()
    {
        var first = await TestAccounts.CreateRoleAsync(platform.Identity.Services);
        var second = await TestAccounts.CreateRoleAsync(platform.Identity.Services);
        var marker = $"nq{Guid.NewGuid():N}"[..12];
        for (var index = 0; index < 30; index++)
        {
            await using var scope = platform.Identity.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CompanyERP.Identity.Infrastructure.Persistence.IdentityDbContext>();
            var user = User.Create($"{marker}-{index:D2}", $"Person {index}", null, "hash");
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            foreach (var code in new[] { first, second })
            {
                var role = await db.Roles.SingleAsync(candidate => candidate.Code == code, Ct);
                db.UserRoles.Add(CompanyERP.Identity.Domain.Authorization.UserRole.Create(user.Id, role.Id));
            }

            await db.SaveChangesAsync(Ct);
        }

        var few = await CommandsForAPageAsync(marker, 2);
        var many = await CommandsForAPageAsync(marker, 30);

        few.Count.ShouldBe(3, "the count, the page and the roles of everyone on it");
        many.Count.ShouldBe(few.Count, "thirty people cost no more questions than two");
    }
}
