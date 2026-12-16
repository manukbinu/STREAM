using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>/api/v1/administration/roles</c> through real HTTP, a real sign-in and the real test database: who may call it, what each call does, and every refusal with its stable code.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class RolesTests(PlatformFixture platform)
{
    private const string Base = "/api/v1/administration/roles";

    private IServiceProvider Identity => platform.Identity.Services;

    private static string Url(long id, string? action = null) => $"{Base}/{id.ToString(CultureInfo.InvariantCulture)}{(action is null ? string.Empty : "/" + action)}";

    private static string NewCode() => $"r-{Guid.NewGuid():N}"[..30];

    private Task<Visitor> AdministratorAsync() => Visitor.SignInAsync(platform, roleCodes: "system-administrator");

    private async Task<Visitor> WithAsync(params string[] actions)
    {
        var role = await TestAccounts.CreateRoleAsync(Identity, [.. actions.Select(action => (PermissionCodes.Administration.Basic.Roles.Role.Page, action))]);
        return await Visitor.SignInAsync(platform, roleCodes: role);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) => (await response.ReadJsonAsync()).StringProperty("code");

    private static async Task<JsonElement> CreateAsync(Visitor admin, string? code = null, string name = "A test role", string? description = null)
    {
        using var response = await admin.IdentityPostAsync(Base, new { code = code ?? NewCode(), name, description });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    // --- who may ask ---------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET", "/api/v1/administration/roles")]
    [InlineData("GET", "/api/v1/administration/roles/1")]
    [InlineData("POST", "/api/v1/administration/roles")]
    [InlineData("PUT", "/api/v1/administration/roles/1")]
    [InlineData("POST", "/api/v1/administration/roles/1/activate")]
    [InlineData("POST", "/api/v1/administration/roles/1/deactivate")]
    [InlineData("DELETE", "/api/v1/administration/roles/1")]
    [InlineData("POST", "/api/v1/administration/roles/1/restore")]
    public async Task Without_signing_in_every_endpoint_is_a_401_the_application_can_recognise(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        using var response = await platform.Identity.CreateClient().SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.unauthenticated");
    }

    [Theory]
    [InlineData("GET", "", "view")]
    [InlineData("GET", "/1", "view")]
    [InlineData("POST", "", "create")]
    [InlineData("PUT", "/1", "edit")]
    [InlineData("POST", "/1/activate", "edit")]
    [InlineData("POST", "/1/deactivate", "edit")]
    [InlineData("DELETE", "/1", "delete")]
    [InlineData("POST", "/1/restore", "restore")]
    public async Task Every_endpoint_asks_for_its_own_permission_and_nothing_else_will_do(string method, string suffix, string needs)
    {
        var everythingElse = new[] { "view", "create", "edit", "delete", "restore" }.Where(action => action != needs).ToArray();
        var visitor = await WithAsync(everythingElse);

        using var response = await visitor.IdentityAsync(new HttpMethod(method), Base + suffix, method is "POST" or "PUT" ? new { code = "x", name = "x", version = 1 } : null);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(response)).ShouldBe("auth.permission_denied");
    }

    [Fact]
    public async Task Someone_with_no_roles_at_all_is_refused()
    {
        var visitor = await Visitor.SignInAsync(platform);

        using var response = await visitor.IdentityGetAsync(Base);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // --- the list ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_has_the_platforms_paging_envelope_and_the_agreed_fields()
    {
        var admin = await AdministratorAsync();
        await CreateAsync(admin);

        using var response = await admin.IdentityGetAsync(Base + "?pageSize=5");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync();
        body.PropertyNames().ShouldBe(["items", "page", "pageSize", "totalCount", "totalPages", "hasPrevious", "hasNext"]);
        body.GetProperty("page").GetInt32().ShouldBe(1);
        body.GetProperty("pageSize").GetInt32().ShouldBe(5);
        body.GetProperty("items").EnumerateArray().First().PropertyNames().ShouldBe(["id", "code", "name", "description", "isActive", "isSystem", "isDeleted", "userCount", "version"]);
    }

    [Fact]
    public async Task The_list_pages_sorts_and_never_overlaps()
    {
        var admin = await AdministratorAsync();
        var prefix = $"page-{Guid.NewGuid():N}"[..14];
        for (var index = 0; index < 5; index++)
        {
            await CreateAsync(admin, $"{prefix}-{index}", "Same name");
        }

        var seen = new List<long>();
        for (var page = 1; page <= 3; page++)
        {
            using var response = await admin.IdentityGetAsync($"{Base}?search={prefix}&pageSize=2&page={page}&sortBy=name");
            var body = await response.ReadJsonAsync();
            body.GetProperty("totalCount").GetInt32().ShouldBe(5);
            body.GetProperty("totalPages").GetInt32().ShouldBe(3);
            body.GetProperty("hasPrevious").GetBoolean().ShouldBe(page > 1);
            body.GetProperty("hasNext").GetBoolean().ShouldBe(page < 3);
            seen.AddRange(body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt64()));
        }

        seen.Count.ShouldBe(5);
        seen.Distinct().Count().ShouldBe(5, "equal names still keep one order from page to page");
    }

    [Fact]
    public async Task The_list_sorts_by_each_column_of_the_whitelist_in_both_directions_and_an_unknown_one_is_the_default_not_an_error()
    {
        var admin = await AdministratorAsync();
        var prefix = $"sort-{Guid.NewGuid():N}"[..14];
        await CreateAsync(admin, $"{prefix}-b", "Bravo");
        await CreateAsync(admin, $"{prefix}-a", "Alpha");
        await CreateAsync(admin, $"{prefix}-c", "Charlie");

        async Task<string[]> NamesAsync(string sort)
        {
            using var response = await admin.IdentityGetAsync($"{Base}?search={prefix}&{sort}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, sort);
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.StringProperty("name")!)];
        }

        (await NamesAsync("sortBy=name&sortDirection=asc")).ShouldBe(["Alpha", "Bravo", "Charlie"]);
        (await NamesAsync("sortBy=name&sortDirection=desc")).ShouldBe(["Charlie", "Bravo", "Alpha"]);
        (await NamesAsync("sortBy=code")).ShouldBe(["Alpha", "Bravo", "Charlie"]);
        (await NamesAsync("sortBy=CODE&sortDirection=DESC")).ShouldBe(["Charlie", "Bravo", "Alpha"]);
        (await NamesAsync("sortBy=createdAt&sortDirection=desc")).ShouldBe(["Charlie", "Alpha", "Bravo"]);
        (await NamesAsync("sortBy=isActive")).Length.ShouldBe(3);
        (await NamesAsync("sortBy=userCount")).Length.ShouldBe(3);
        (await NamesAsync("sortBy=nonsense; drop table roles")).ShouldBe(["Alpha", "Bravo", "Charlie"]);
        (await NamesAsync(string.Empty)).ShouldBe(["Alpha", "Bravo", "Charlie"], "the default is the name");
        (await NamesAsync("sortDirection=sideways")).ShouldBe(["Alpha", "Bravo", "Charlie"], "an unknown direction is ascending");
    }

    [Fact]
    public async Task The_deleted_roles_can_be_read_with_the_one_deleted_last_first()
    {
        var admin = await AdministratorAsync();
        var prefix = $"del-{Guid.NewGuid():N}"[..14];
        var bravo = (await CreateAsync(admin, $"{prefix}-b", "Bravo")).GetProperty("id").GetInt64();
        var alpha = (await CreateAsync(admin, $"{prefix}-a", "Alpha")).GetProperty("id").GetInt64();
        var charlie = (await CreateAsync(admin, $"{prefix}-c", "Charlie")).GetProperty("id").GetInt64();
        foreach (var id in new[] { bravo, charlie, alpha })
        {
            (await admin.IdentityDeleteAsync(Url(id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        async Task<string[]> NamesAsync(string direction)
        {
            using var response = await admin.IdentityGetAsync($"{Base}?search={prefix}&status=deleted&sortBy=deletedAt&sortDirection={direction}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, direction);
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.StringProperty("name")!)];
        }

        (await NamesAsync("desc")).ShouldBe(["Alpha", "Charlie", "Bravo"]);
        (await NamesAsync("asc")).ShouldBe(["Bravo", "Charlie", "Alpha"]);
    }

    [Fact]
    public async Task Search_finds_the_text_in_the_code_the_name_or_the_description_in_any_case_and_treats_wildcards_as_text()
    {
        var admin = await AdministratorAsync();
        var marker = $"mk{Guid.NewGuid():N}"[..12];
        var byCode = await CreateAsync(admin, $"code-{marker}", "One");
        var byName = await CreateAsync(admin, NewCode(), $"The {marker.ToUpperInvariant()} role");
        var byDescription = await CreateAsync(admin, NewCode(), "Three", $"Handles {marker}");
        var other = await CreateAsync(admin, NewCode(), "Unrelated");

        using var response = await admin.IdentityGetAsync($"{Base}?search={marker.ToUpperInvariant()}");
        var ids = (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt64()).ToList();

        ids.ShouldContain(byCode.GetProperty("id").GetInt64());
        ids.ShouldContain(byName.GetProperty("id").GetInt64());
        ids.ShouldContain(byDescription.GetProperty("id").GetInt64());
        ids.ShouldNotContain(other.GetProperty("id").GetInt64());

        foreach (var wildcard in new[] { "%", "_", "%25%25", "a%b", "'; --" })
        {
            using var wild = await admin.IdentityGetAsync($"{Base}?search={Uri.EscapeDataString(wildcard)}");
            wild.StatusCode.ShouldBe(HttpStatusCode.OK, wildcard);
            (await wild.ReadJsonAsync()).GetProperty("items").GetArrayLength().ShouldBe(0, $"'{wildcard}' is only text: no role has it");
        }
    }

    [Fact]
    public async Task The_status_filter_shows_everything_the_live_ones_the_switched_off_ones_or_only_the_deleted()
    {
        var admin = await AdministratorAsync();
        var prefix = $"st-{Guid.NewGuid():N}"[..12];
        var on = (await CreateAsync(admin, $"{prefix}-on")).GetProperty("id").GetInt64();
        var off = (await CreateAsync(admin, $"{prefix}-off")).GetProperty("id").GetInt64();
        var gone = (await CreateAsync(admin, $"{prefix}-gone")).GetProperty("id").GetInt64();
        (await admin.IdentityPostAsync(Url(off, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityDeleteAsync(Url(gone))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        async Task<List<long>> IdsAsync(string status)
        {
            using var response = await admin.IdentityGetAsync($"{Base}?search={prefix}{status}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, status);
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt64())];
        }

        (await IdsAsync(string.Empty)).Order().ShouldBe(new[] { on, off }.Order());
        (await IdsAsync("&status=all")).Order().ShouldBe(new[] { on, off }.Order());
        (await IdsAsync("&status=ACTIVE")).ShouldBe([on]);
        (await IdsAsync("&status=inactive")).ShouldBe([off]);
        (await IdsAsync("&status=deleted")).ShouldBe([gone]);
    }

    [Fact]
    public async Task A_status_that_is_none_of_the_four_is_a_400_on_the_status_field()
    {
        var admin = await AdministratorAsync();

        using var response = await admin.IdentityGetAsync(Base + "?status=everything");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.ReadJsonAsync();
        body.StringProperty("code").ShouldBe("validation_failed");
        body.GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["status"]);
    }

    [Fact]
    public async Task The_page_and_size_are_brought_into_range_and_a_size_over_the_maximum_is_the_maximum()
    {
        var admin = await AdministratorAsync();

        using var response = await admin.IdentityGetAsync(Base + "?page=0&pageSize=100000");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync();
        body.GetProperty("page").GetInt32().ShouldBe(1);
        body.GetProperty("pageSize").GetInt32().ShouldBe(200);
    }

    [Fact]
    public async Task The_system_administrator_role_is_listed_as_a_system_role_and_counts_its_holders()
    {
        var admin = await AdministratorAsync();

        using var response = await admin.IdentityGetAsync(Base + "?search=system-administrator");
        var role = (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Single(item => item.StringProperty("code") == "system-administrator");

        role.GetProperty("isSystem").GetBoolean().ShouldBeTrue();
        role.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        role.GetProperty("userCount").GetInt32().ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task The_user_count_counts_the_people_who_hold_the_role_and_not_those_who_were_deleted()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin);
        var roleId = role.GetProperty("id").GetInt64();
        var code = role.StringProperty("code")!;
        role.GetProperty("userCount").GetInt32().ShouldBe(0);

        var first = await TestAccounts.CreateUserAsync(Identity, roleCodes: code);
        var second = await TestAccounts.CreateUserAsync(Identity, roleCodes: code);
        await TestAccounts.CreateUserAsync(Identity);

        using (var counted = await admin.IdentityGetAsync(Url(roleId)))
        {
            (await counted.ReadJsonAsync()).GetProperty("userCount").GetInt32().ShouldBe(2);
        }

        (await admin.IdentityDeleteAsync($"/api/v1/administration/users/{first.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using (var afterDelete = await admin.IdentityGetAsync(Url(roleId)))
        {
            (await afterDelete.ReadJsonAsync()).GetProperty("userCount").GetInt32().ShouldBe(1, "a deleted person no longer holds it");
        }

        using var sorted = await admin.IdentityGetAsync($"{Base}?search={code}&sortBy=userCount&sortDirection=desc");
        (await sorted.ReadJsonAsync()).GetProperty("items")[0].GetProperty("userCount").GetInt32().ShouldBe(1);
        second.Id.ShouldNotBe(first.Id);
    }

    // --- one role ----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task One_role_has_the_agreed_fields_and_a_version()
    {
        var admin = await AdministratorAsync();
        var created = await CreateAsync(admin, description: "Reads things");

        using var response = await admin.IdentityGetAsync(Url(created.GetProperty("id").GetInt64()));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var role = await response.ReadJsonAsync();
        role.PropertyNames().ShouldBe(["id", "code", "name", "description", "isActive", "isSystem", "isDeleted", "userCount", "version", "createdAt", "modifiedAt"]);
        role.StringProperty("description").ShouldBe("Reads things");
        role.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        role.GetProperty("isSystem").GetBoolean().ShouldBeFalse();
        role.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
        role.GetProperty("version").GetInt64().ShouldBeGreaterThan(0);
        DateTimeOffset.Parse(role.StringProperty("createdAt")!, CultureInfo.InvariantCulture).Offset.ShouldBe(TimeSpan.Zero);
        role.GetProperty("modifiedAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_role_that_does_not_exist_is_a_404_with_its_code()
    {
        var admin = await AdministratorAsync();

        foreach (var send in new Func<Task<HttpResponseMessage>>[]
        {
            () => admin.IdentityGetAsync(Url(long.MaxValue)),
            () => admin.IdentityPutAsync(Url(long.MaxValue), new { name = "x", version = 1 }),
            () => admin.IdentityPostAsync(Url(long.MaxValue, "activate")),
            () => admin.IdentityPostAsync(Url(long.MaxValue, "deactivate")),
            () => admin.IdentityDeleteAsync(Url(long.MaxValue)),
            () => admin.IdentityPostAsync(Url(long.MaxValue, "restore")),
        })
        {
            using var response = await send();
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await CodeAsync(response)).ShouldBe("role.not_found");
        }
    }

    // --- creating ----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Creating_answers_201_with_the_role_and_where_to_find_it_and_the_role_starts_on_and_empty()
    {
        var admin = await AdministratorAsync();
        var code = NewCode();

        using var response = await admin.IdentityPostAsync(Base, new { code, name = "  Accountant  ", description = "  Books  " });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var role = await response.ReadJsonAsync();
        response.Headers.Location!.ToString().ShouldEndWith($"/api/v1/administration/roles/{role.GetProperty("id").GetInt64()}");
        role.StringProperty("code").ShouldBe(code);
        role.StringProperty("name").ShouldBe("Accountant");
        role.StringProperty("description").ShouldBe("Books");
        role.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        role.GetProperty("userCount").GetInt32().ShouldBe(0);

        using var again = await admin.IdentityGetAsync(response.Headers.Location.ToString());
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_blank_description_is_stored_as_none()
    {
        var admin = await AdministratorAsync();

        (await CreateAsync(admin, description: "   ")).GetProperty("description").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_code_that_is_taken_is_a_409_on_the_code_field_even_for_a_role_that_is_switched_off()
    {
        var admin = await AdministratorAsync();
        var code = NewCode();
        var first = await CreateAsync(admin, code);
        (await admin.IdentityPostAsync(Url(first.GetProperty("id").GetInt64(), "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await admin.IdentityPostAsync(Base, new { code, name = "Second" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var body = await response.ReadJsonAsync();
        body.StringProperty("code").ShouldBe("role.code_taken");
        body.GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["code"]);
    }

    [Fact]
    public async Task The_code_of_a_deleted_role_is_free_again()
    {
        var admin = await AdministratorAsync();
        var code = NewCode();
        var first = await CreateAsync(admin, code);
        (await admin.IdentityDeleteAsync(Url(first.GetProperty("id").GetInt64()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await CreateAsync(admin, code)).StringProperty("code").ShouldBe(code);
    }

    [Fact]
    public async Task Every_field_rule_is_a_400_with_the_field_error_under_the_name_of_the_field()
    {
        var admin = await AdministratorAsync();

        using var response = await admin.IdentityPostAsync(Base, new { code = "Not A Code", name = "", description = new string('d', 501) });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.ReadJsonAsync();
        body.StringProperty("code").ShouldBe("validation_failed");
        body.GetProperty("errors").EnumerateObject().Select(error => error.Name).Order().ShouldBe(["code", "description", "name"]);
    }

    [Fact]
    public async Task A_body_that_is_not_a_role_at_all_is_a_400_not_a_500()
    {
        var admin = await AdministratorAsync();

        using var response = await admin.IdentityAsync(HttpMethod.Post, Base, body: "this is not an object");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeAsync(response)).ShouldBe("validation_failed");
    }

    // --- editing ------------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Saving_changes_the_name_and_description_keeps_the_code_and_moves_the_version()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin);
        var id = role.GetProperty("id").GetInt64();

        using var response = await admin.IdentityPutAsync(Url(id), new { code = "ignored-code", name = "Renamed", description = "New text", version = role.GetProperty("version").GetInt64() });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = await response.ReadJsonAsync();
        saved.StringProperty("name").ShouldBe("Renamed");
        saved.StringProperty("description").ShouldBe("New text");
        saved.StringProperty("code").ShouldBe(role.StringProperty("code"), "the code never changes");
        saved.GetProperty("version").GetInt64().ShouldNotBe(role.GetProperty("version").GetInt64());
        saved.GetProperty("modifiedAt").ValueKind.ShouldBe(JsonValueKind.String);
    }

    [Fact]
    public async Task Saving_over_a_version_that_is_not_the_current_one_is_a_409_and_changes_nothing()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin);
        var id = role.GetProperty("id").GetInt64();
        var version = role.GetProperty("version").GetInt64();

        using (var first = await admin.IdentityPutAsync(Url(id), new { name = "First", version }))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var stale = await admin.IdentityPutAsync(Url(id), new { name = "Second", version });

        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(stale)).ShouldBe("conflict.stale_record");

        using var current = await admin.IdentityGetAsync(Url(id));
        (await current.ReadJsonAsync()).StringProperty("name").ShouldBe("First");
    }

    [Fact]
    public async Task Saving_without_a_version_is_a_400_on_the_version_field_and_a_version_that_cannot_be_one_is_stale()
    {
        var admin = await AdministratorAsync();
        var id = (await CreateAsync(admin)).GetProperty("id").GetInt64();

        using var missing = await admin.IdentityPutAsync(Url(id), new { name = "x" });
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await missing.ReadJsonAsync()).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["version"]);

        foreach (var invented in new long[] { -1, 0, 1L << 40, long.MaxValue })
        {
            using var response = await admin.IdentityPutAsync(Url(id), new { name = "x", version = invented });
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict, invented.ToString(CultureInfo.InvariantCulture));
            (await CodeAsync(response)).ShouldBe("conflict.stale_record");
        }
    }

    [Fact]
    public async Task Saving_with_an_invalid_field_is_a_400_before_the_version_is_looked_at()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin);

        using var response = await admin.IdentityPutAsync(Url(role.GetProperty("id").GetInt64()), new { name = "", version = 1 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadJsonAsync()).GetProperty("errors").EnumerateObject().Select(error => error.Name).ShouldBe(["name"]);
    }

    // --- switching on and off ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Switching_a_role_off_and_on_answers_with_the_role_and_is_safe_to_repeat()
    {
        var admin = await AdministratorAsync();
        var id = (await CreateAsync(admin)).GetProperty("id").GetInt64();

        for (var repeat = 0; repeat < 2; repeat++)
        {
            using var off = await admin.IdentityPostAsync(Url(id, "deactivate"));
            off.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await off.ReadJsonAsync()).GetProperty("isActive").GetBoolean().ShouldBeFalse();
        }

        for (var repeat = 0; repeat < 2; repeat++)
        {
            using var on = await admin.IdentityPostAsync(Url(id, "activate"));
            on.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await on.ReadJsonAsync()).GetProperty("isActive").GetBoolean().ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Switching_a_role_off_takes_what_it_grants_from_everyone_who_holds_it_at_once_and_switching_it_on_gives_it_back()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin);
        var code = role.StringProperty("code")!;
        var id = role.GetProperty("id").GetInt64();
        await TestAccounts.GrantToRoleAsync(Identity, code, PermissionCodes.Administration.Basic.Companies.Company.Page, "view");
        var holder = await Visitor.SignInAsync(platform, roleCodes: code);

        async Task<bool> HasPermissionAsync()
        {
            using var response = await holder.IdentityGetAsync("/api/v1/me/permissions");
            return (await response.ReadJsonAsync()).GetProperty("permissions").EnumerateArray().Any(permission => permission.GetString() == PermissionCodes.Administration.Basic.Companies.Company.View);
        }

        (await HasPermissionAsync()).ShouldBeTrue();
        (await admin.IdentityPostAsync(Url(id, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await HasPermissionAsync()).ShouldBeFalse("a switched-off role grants nothing");
        (await admin.IdentityPostAsync(Url(id, "activate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await HasPermissionAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task Switching_a_role_off_and_on_moves_the_snapshot_version_of_everyone_who_holds_it_and_of_nobody_else()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin);
        var id = role.GetProperty("id").GetInt64();
        var holder = await TestAccounts.CreateUserAsync(Identity, roleCodes: role.StringProperty("code")!);
        var stranger = await TestAccounts.CreateUserAsync(Identity);

        async Task<long> VersionAsync(long userId) => (await TestAccounts.SnapshotOfAsync(platform, userId)).GetProperty("version").GetInt64();

        var holderBefore = await VersionAsync(holder.Id);
        var strangerBefore = await VersionAsync(stranger.Id);

        (await admin.IdentityPostAsync(Url(id, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        var holderOff = await VersionAsync(holder.Id);
        (await admin.IdentityPostAsync(Url(id, "activate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        var holderOn = await VersionAsync(holder.Id);

        holderOff.ShouldBeGreaterThan(holderBefore);
        holderOn.ShouldBeGreaterThan(holderOff);
        (await VersionAsync(stranger.Id)).ShouldBe(strangerBefore, "somebody who does not hold the role has nothing to learn");
    }

    [Fact]
    public async Task A_system_role_cannot_be_edited_switched_off_or_deleted_and_the_answer_is_the_same_409()
    {
        var admin = await AdministratorAsync();
        using var list = await admin.IdentityGetAsync(Base + "?search=system-administrator");
        var system = (await list.ReadJsonAsync()).GetProperty("items").EnumerateArray().Single(item => item.StringProperty("code") == "system-administrator");
        var id = system.GetProperty("id").GetInt64();

        foreach (var send in new Func<Task<HttpResponseMessage>>[]
        {
            () => admin.IdentityPutAsync(Url(id), new { name = "Renamed", version = system.GetProperty("version").GetInt64() }),
            () => admin.IdentityPostAsync(Url(id, "deactivate")),
            () => admin.IdentityPostAsync(Url(id, "activate")),
            () => admin.IdentityDeleteAsync(Url(id)),
        })
        {
            using var response = await send();
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeAsync(response)).ShouldBe("role.system_immutable");
        }

        using var unchanged = await admin.IdentityGetAsync(Url(id));
        var after = await unchanged.ReadJsonAsync();
        after.StringProperty("name").ShouldBe("System Administrator");
        after.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        after.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
    }

    // --- deleting and restoring ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Deleting_answers_204_hides_the_role_from_the_list_and_keeps_it_readable_as_deleted_and_safe_to_repeat_as_not_found()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin);
        var id = role.GetProperty("id").GetInt64();

        using (var deleted = await admin.IdentityDeleteAsync(Url(id)))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using (var list = await admin.IdentityGetAsync($"{Base}?search={role.StringProperty("code")}"))
        {
            (await list.ReadJsonAsync()).GetProperty("items").GetArrayLength().ShouldBe(0);
        }

        using (var read = await admin.IdentityGetAsync(Url(id)))
        {
            read.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await read.ReadJsonAsync()).GetProperty("isDeleted").GetBoolean().ShouldBeTrue();
        }

        using var again = await admin.IdentityDeleteAsync(Url(id));
        again.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_role_somebody_still_holds_cannot_be_deleted_until_it_is_taken_away()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin);
        var id = role.GetProperty("id").GetInt64();
        var holder = await TestAccounts.CreateUserAsync(Identity, roleCodes: role.StringProperty("code")!);

        using (var refused = await admin.IdentityDeleteAsync(Url(id)))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeAsync(refused)).ShouldBe("role.in_use");
        }

        await TestAccounts.RemoveRoleAsync(Identity, holder.Id, role.StringProperty("code")!);

        using var allowed = await admin.IdentityDeleteAsync(Url(id));
        allowed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Restoring_brings_the_role_back_as_it_was_and_is_safe_to_repeat()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin, name: "Before");
        var id = role.GetProperty("id").GetInt64();
        (await admin.IdentityDeleteAsync(Url(id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        for (var repeat = 0; repeat < 2; repeat++)
        {
            using var restored = await admin.IdentityPostAsync(Url(id, "restore"));
            restored.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await restored.ReadJsonAsync();
            body.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
            body.StringProperty("name").ShouldBe("Before");
        }

        using var list = await admin.IdentityGetAsync($"{Base}?search={role.StringProperty("code")}");
        (await list.ReadJsonAsync()).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task A_role_whose_code_has_been_taken_since_cannot_be_restored()
    {
        var admin = await AdministratorAsync();
        var code = NewCode();
        var first = await CreateAsync(admin, code);
        var id = first.GetProperty("id").GetInt64();
        (await admin.IdentityDeleteAsync(Url(id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await CreateAsync(admin, code);

        using var response = await admin.IdentityPostAsync(Url(id, "restore"));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("role.code_taken");
    }

    [Fact]
    public async Task A_switched_off_role_that_is_deleted_and_restored_is_still_switched_off()
    {
        var admin = await AdministratorAsync();
        var id = (await CreateAsync(admin)).GetProperty("id").GetInt64();
        (await admin.IdentityPostAsync(Url(id, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityDeleteAsync(Url(id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var restored = await admin.IdentityPostAsync(Url(id, "restore"));

        (await restored.ReadJsonAsync()).GetProperty("isActive").GetBoolean().ShouldBeFalse();
    }

    // --- the record of it -------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Each_action_is_one_entry_in_the_activity_log_and_a_status_change_is_one_entry_not_two()
    {
        var admin = await AdministratorAsync();
        var role = await CreateAsync(admin, name: "Logged");
        var id = role.GetProperty("id").GetInt64();

        (await admin.IdentityPutAsync(Url(id), new { name = "Logged again", version = role.GetProperty("version").GetInt64() })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityPostAsync(Url(id, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityPostAsync(Url(id, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityPostAsync(Url(id, "activate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityDeleteAsync(Url(id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.IdentityPostAsync(Url(id, "restore"))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var entries = await TestAccounts.ActivityOfAsync(platform, "Role", id);

        entries.Select(entry => entry.Type).ShouldBe(
        [
            ActivityTypes.Create,
            ActivityTypes.Update,
            ActivityTypes.ChangeStatus,
            ActivityTypes.ChangeStatus,
            ActivityTypes.Delete,
            ActivityTypes.Restore,
        ]);
        entries.ShouldAllBe(entry => entry.UserId == admin.User.Id, "attributed to the person who did it");

        var rename = entries[1];
        rename.Old!.Value.GetProperty("name").GetString().ShouldBe("Logged");
        rename.New!.Value.GetProperty("name").GetString().ShouldBe("Logged again");
        entries[2].New!.Value.GetProperty("isActive").GetBoolean().ShouldBeFalse();
        entries[3].New!.Value.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        entries[2].Description.ShouldContain("Deactivated role");
    }
}
