using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The list of companies (<c>GET /api/v1/administration/companies</c>): paging, the sort columns it offers, the search, the state filter and, above all, which
/// companies a person is shown. A person who is not assigned every company is shown the ones in their scope, whatever state they are in, and the ones they made
/// themselves, and no others; the tests use several people and several companies to prove it.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class CompaniesListTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/administration/companies";

    private Task<AdminPerson> ManagerAsync() => AdminPerson.ManagerAsync(platform);

    private static string Token() => Guid.NewGuid().ToString("N")[..10];

    private static string CompanyUrl(JsonElement company) => $"{Url}/{company.Id().ToString(CultureInfo.InvariantCulture)}";

    private static async Task<JsonElement> ListAsync(AdminPerson person, string query)
    {
        using var response = await person.GetAsync($"{Url}?{query}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static long[] Ids(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(item => item.Id())];

    private static string[] Names(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(item => item.Text("name")!)];

    private static string[] Codes(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(item => item.Text("code")!)];

    // --- the shape -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_list_is_a_page_with_the_platforms_paging_fields_and_each_row_has_the_summary_fields_only()
    {
        var admin = await ManagerAsync();
        await admin.MakeCompanyAsync();

        var page = await ListAsync(admin, string.Empty);

        page.PropertyNames().ShouldBe(["items", "page", "pageSize", "totalCount", "totalPages", "hasPrevious", "hasNext"], ignoreOrder: true);
        page.GetProperty("page").GetInt32().ShouldBe(1);
        page.GetProperty("pageSize").GetInt32().ShouldBe(25);
        page.GetProperty("totalCount").GetInt64().ShouldBe(1);
        page.GetProperty("totalPages").GetInt32().ShouldBe(1);
        page.Flag("hasPrevious").ShouldBeFalse();
        page.Flag("hasNext").ShouldBeFalse();

        page.GetProperty("items")[0].PropertyNames().ShouldBe(
            ["id", "code", "name", "legalName", "email", "phone", "countryCode", "timeZone", "isActive", "isDeleted", "version"],
            ignoreOrder: true);
    }

    [Fact]
    public async Task Each_row_carries_the_values_of_its_own_company_in_the_right_fields()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(
            more: new
            {
                legalName = "Legal Name Ltd",
                email = "row@abc.example",
                phone = "+971 4 111",
                countryCode = "AE",
                timeZone = "Asia/Dubai",
                registrationNumber = "REG",
                taxNumber = "TAX",
                website = "https://abc.example",
                addressLine1 = "Address one",
                addressLine2 = "Address two",
                city = "City",
                state = "State",
                postalCode = "12345",
            });

        var row = (await ListAsync(admin, $"search={made.Text("code")}")).GetProperty("items")[0];

        row.Text("legalName").ShouldBe("Legal Name Ltd");
        row.Text("email").ShouldBe("row@abc.example");
        row.Text("phone").ShouldBe("+971 4 111");
        row.Text("countryCode").ShouldBe("AE");
        row.Text("timeZone").ShouldBe("Asia/Dubai");
        row.Text("code").ShouldBe(made.Text("code"));
        row.Text("name").ShouldBe(made.Text("name"));
        row.Flag("isActive").ShouldBeTrue();
        row.Flag("isDeleted").ShouldBeFalse();
        row.Version().ShouldBe(made.Version());

        using var detail = await admin.GetAsync(CompanyUrl(made));
        var full = await detail.ReadJsonAsync();
        foreach (var field in row.PropertyNames())
        {
            row.GetProperty(field).GetRawText().ShouldBe(full.GetProperty(field).GetRawText(), $"the list and the record agree about {field}");
        }
    }

    [Fact]
    public async Task A_person_who_has_made_nothing_and_has_no_company_sees_an_empty_list_not_an_error()
    {
        var admin = await ManagerAsync();

        var page = await ListAsync(admin, string.Empty);

        page.GetProperty("items").GetArrayLength().ShouldBe(0);
        page.GetProperty("totalCount").GetInt64().ShouldBe(0);
        page.GetProperty("totalPages").GetInt32().ShouldBe(0);
    }

    // --- paging ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pages_follow_one_another_without_overlap_or_gap()
    {
        var admin = await ManagerAsync();
        var token = Token();
        var made = new List<long>();
        foreach (var letter in "ABCDE")
        {
            made.Add((await admin.MakeCompanyAsync(name: $"{token} {letter}")).Id());
        }

        var first = await ListAsync(admin, $"search={token}&pageSize=2&page=1");
        var second = await ListAsync(admin, $"search={token}&pageSize=2&page=2");
        var third = await ListAsync(admin, $"search={token}&pageSize=2&page=3");
        var fourth = await ListAsync(admin, $"search={token}&pageSize=2&page=4");

        first.GetProperty("totalCount").GetInt64().ShouldBe(5);
        first.GetProperty("totalPages").GetInt32().ShouldBe(3);
        first.Flag("hasPrevious").ShouldBeFalse();
        first.Flag("hasNext").ShouldBeTrue();
        second.Flag("hasPrevious").ShouldBeTrue();
        second.Flag("hasNext").ShouldBeTrue();
        third.Flag("hasPrevious").ShouldBeTrue();
        third.Flag("hasNext").ShouldBeFalse();
        third.GetProperty("items").GetArrayLength().ShouldBe(1);
        fourth.GetProperty("items").GetArrayLength().ShouldBe(0, "a page past the end is empty, not an error");
        fourth.GetProperty("totalCount").GetInt64().ShouldBe(5);

        var seen = Ids(first).Concat(Ids(second)).Concat(Ids(third)).ToList();
        seen.ShouldBe(made, "by name, which is how they were made: A to E, each exactly once");
    }

    [Fact]
    public async Task Pages_of_rows_that_are_equal_on_the_sort_column_still_keep_one_order()
    {
        var admin = await ManagerAsync();
        var token = Token();
        var made = new List<long>();
        for (var index = 0; index < 5; index++)
        {
            made.Add((await admin.MakeCompanyAsync(name: $"{token} same")).Id());
        }

        var all = new List<long>();
        for (var page = 1; page <= 3; page++)
        {
            all.AddRange(Ids(await ListAsync(admin, $"search={token}&pageSize=2&page={page}")));
        }

        all.ShouldBe(made, "the id is the last thing sorted by, so equal names never swap places between pages");
    }

    [Theory]
    [InlineData("page=0", 1, 25)]
    [InlineData("page=-7", 1, 25)]
    [InlineData("pageSize=0", 1, 25)]
    [InlineData("pageSize=-3", 1, 25)]
    [InlineData("pageSize=1000", 1, 200)]
    [InlineData("pageSize=200", 1, 200)]
    [InlineData("pageSize=7&page=2", 2, 7)]
    public async Task A_page_or_size_out_of_range_is_brought_into_range_not_refused(string query, int page, int pageSize)
    {
        var admin = await ManagerAsync();

        var result = await ListAsync(admin, query);

        result.GetProperty("page").GetInt32().ShouldBe(page);
        result.GetProperty("pageSize").GetInt32().ShouldBe(pageSize);
    }

    // --- sorting ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_default_sort_is_by_name_in_any_case_ascending_and_descending_reverses_it()
    {
        var admin = await ManagerAsync();
        var token = Token();
        await admin.MakeCompanyAsync(name: $"{token} bravo");
        await admin.MakeCompanyAsync(name: $"{token} Alpha");
        await admin.MakeCompanyAsync(name: $"{token} charlie");

        Names(await ListAsync(admin, $"search={token}")).ShouldBe([$"{token} Alpha", $"{token} bravo", $"{token} charlie"]);
        Names(await ListAsync(admin, $"search={token}&sortBy=name&sortDirection=asc")).ShouldBe([$"{token} Alpha", $"{token} bravo", $"{token} charlie"]);
        Names(await ListAsync(admin, $"search={token}&sortBy=name&sortDirection=desc")).ShouldBe([$"{token} charlie", $"{token} bravo", $"{token} Alpha"]);
    }

    [Fact]
    public async Task A_list_is_sorted_by_code_whatever_case_the_codes_were_typed_in()
    {
        var admin = await ManagerAsync();
        var token = Token();
        await admin.MakeCompanyAsync(code: $"{token}c", name: $"{token} one");
        await admin.MakeCompanyAsync(code: $"{token}A", name: $"{token} two");
        await admin.MakeCompanyAsync(code: $"{token}b", name: $"{token} three");

        Codes(await ListAsync(admin, $"search={token}&sortBy=code")).ShouldBe([$"{token}A", $"{token}b", $"{token}c"]);
        Codes(await ListAsync(admin, $"search={token}&sortBy=code&sortDirection=desc")).ShouldBe([$"{token}c", $"{token}b", $"{token}A"]);
    }

    [Fact]
    public async Task A_list_is_sorted_by_legal_name_and_by_country_with_what_is_missing_first()
    {
        var admin = await ManagerAsync();
        var token = Token();
        await admin.MakeCompanyAsync(name: $"{token} one", more: new { legalName = "Zeta Trading", countryCode = "GB" });
        await admin.MakeCompanyAsync(name: $"{token} two", more: new { legalName = "alpha Trading", countryCode = "AE" });
        await admin.MakeCompanyAsync(name: $"{token} three");

        Names(await ListAsync(admin, $"search={token}&sortBy=legalName")).ShouldBe([$"{token} three", $"{token} two", $"{token} one"]);
        Names(await ListAsync(admin, $"search={token}&sortBy=countryCode")).ShouldBe([$"{token} three", $"{token} two", $"{token} one"]);
        Names(await ListAsync(admin, $"search={token}&sortBy=countryCode&sortDirection=desc")).ShouldBe([$"{token} one", $"{token} two", $"{token} three"]);
    }

    [Fact]
    public async Task A_list_is_sorted_by_state_and_by_when_the_company_was_made()
    {
        var admin = await ManagerAsync();
        var token = Token();
        var first = await admin.MakeCompanyAsync(name: $"{token} first", active: true);
        var second = await admin.MakeCompanyAsync(name: $"{token} second", active: false);
        var third = await admin.MakeCompanyAsync(name: $"{token} third", active: true);

        Ids(await ListAsync(admin, $"search={token}&sortBy=createdAt")).ShouldBe([first.Id(), second.Id(), third.Id()]);
        Ids(await ListAsync(admin, $"search={token}&sortBy=createdAt&sortDirection=desc")).ShouldBe([third.Id(), second.Id(), first.Id()]);
        Ids(await ListAsync(admin, $"search={token}&sortBy=isActive")).ShouldBe([second.Id(), first.Id(), third.Id()], "switched off first, then by id");
        Ids(await ListAsync(admin, $"search={token}&sortBy=isActive&sortDirection=desc")).ShouldBe([third.Id(), first.Id(), second.Id()]);
    }

    [Theory]
    [InlineData("bogus", null)]
    [InlineData("password", null)]
    [InlineData("name;drop table companies", null)]
    [InlineData("name desc, id", null)]
    [InlineData("", null)]
    [InlineData("NAME", "ASC")]
    [InlineData("bogus", "sideways")]
    public async Task A_column_the_list_does_not_offer_is_the_default_sort_never_an_error_and_never_part_of_a_query(string sortBy, string? direction)
    {
        var admin = await ManagerAsync();
        var token = Token();
        await admin.MakeCompanyAsync(name: $"{token} b");
        await admin.MakeCompanyAsync(name: $"{token} a");

        var query = $"search={token}&sortBy={Uri.EscapeDataString(sortBy)}" + (direction is null ? string.Empty : $"&sortDirection={direction}");

        Names(await ListAsync(admin, query)).ShouldBe([$"{token} a", $"{token} b"]);
    }

    [Fact]
    public async Task The_word_for_a_direction_and_for_a_column_is_not_case_sensitive()
    {
        var admin = await ManagerAsync();
        var token = Token();
        await admin.MakeCompanyAsync(code: $"{token}A", name: $"{token} one");
        await admin.MakeCompanyAsync(code: $"{token}B", name: $"{token} two");

        Codes(await ListAsync(admin, $"search={token}&sortBy=CODE&sortDirection=DESC")).ShouldBe([$"{token}B", $"{token}A"]);
        Codes(await ListAsync(admin, $"search={token}&sortBy=Code&sortDirection=Desc")).ShouldBe([$"{token}B", $"{token}A"]);
    }

    // --- searching -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_search_finds_a_company_by_a_part_of_its_code_name_legal_name_or_email_in_any_case()
    {
        var admin = await ManagerAsync();
        var token = Token();
        var byCode = await admin.MakeCompanyAsync(code: $"K{token}", name: "Found by code");
        var byName = await admin.MakeCompanyAsync(name: $"The {token} Company");
        var byLegal = await admin.MakeCompanyAsync(name: "Found by legal name", more: new { legalName = $"Legal {token.ToUpperInvariant()} Ltd" });
        var byEmail = await admin.MakeCompanyAsync(name: "Found by email", more: new { email = $"hello@{token}.example" });
        await admin.MakeCompanyAsync(name: "Not found at all", more: new { city = token, phone = token });

        var found = Ids(await ListAsync(admin, $"search={token.ToUpperInvariant()}&sortBy=createdAt"));

        found.ShouldBe([byCode.Id(), byName.Id(), byLegal.Id(), byEmail.Id()], "code, name, legal name and email are searched; nothing else is");
        Ids(await ListAsync(admin, $"search={token[2..8]}&sortBy=createdAt")).Length.ShouldBe(4, "a part of the word is enough");
    }

    [Fact]
    public async Task What_is_typed_in_the_search_box_is_text_and_never_a_pattern()
    {
        var admin = await ManagerAsync();
        var token = Token();
        var percent = await admin.MakeCompanyAsync(name: $"{token} 100% done");
        await admin.MakeCompanyAsync(name: $"{token} 1000 done");
        var underscore = await admin.MakeCompanyAsync(name: $"{token} a_b");
        await admin.MakeCompanyAsync(name: $"{token} axb");
        var slash = await admin.MakeCompanyAsync(name: $"{token} back\\slash");

        Ids(await ListAsync(admin, $"search={Uri.EscapeDataString($"{token} 100%")}")).ShouldBe([percent.Id()]);
        Ids(await ListAsync(admin, $"search={Uri.EscapeDataString($"{token} a_b")}")).ShouldBe([underscore.Id()]);
        Ids(await ListAsync(admin, $"search={Uri.EscapeDataString("back\\slash")}")).ShouldBe([slash.Id()]);
        Ids(await ListAsync(admin, $"search={Uri.EscapeDataString("'; DROP TABLE administration.companies; --")}")).ShouldBeEmpty();
        Ids(await ListAsync(admin, $"search={Uri.EscapeDataString("%")}&pageSize=200")).Length.ShouldBe(1, "a lone percent sign finds only the name that has one, not everything");
    }

    [Theory]
    [InlineData("")]
    [InlineData("search=")]
    [InlineData("search=%20%20")]
    public async Task A_blank_search_is_no_search(string query)
    {
        var admin = await ManagerAsync();
        await admin.MakeCompanyAsync();
        await admin.MakeCompanyAsync();

        (await ListAsync(admin, query)).GetProperty("totalCount").GetInt64().ShouldBe(2);
    }

    [Fact]
    public async Task A_search_that_matches_nothing_is_an_empty_page()
    {
        var admin = await ManagerAsync();
        await admin.MakeCompanyAsync();

        var page = await ListAsync(admin, $"search={Token()}");

        page.GetProperty("items").GetArrayLength().ShouldBe(0);
        page.GetProperty("totalCount").GetInt64().ShouldBe(0);
    }

    [Fact]
    public async Task A_search_is_counted_before_it_is_paged()
    {
        var admin = await ManagerAsync();
        var token = Token();
        for (var index = 0; index < 4; index++)
        {
            await admin.MakeCompanyAsync(name: $"{token} match {index}");
        }

        await admin.MakeCompanyAsync(name: "Something else entirely");

        var page = await ListAsync(admin, $"search={token}&pageSize=3");

        page.GetProperty("totalCount").GetInt64().ShouldBe(4);
        page.GetProperty("totalPages").GetInt32().ShouldBe(2);
        page.GetProperty("items").GetArrayLength().ShouldBe(3);
    }

    // --- the state filter -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_state_filter_shows_everything_not_deleted_by_default_and_each_state_on_request()
    {
        var admin = await ManagerAsync();
        var token = Token();
        var active = await admin.MakeCompanyAsync(name: $"{token} active");
        var inactive = await admin.MakeCompanyAsync(name: $"{token} inactive", active: false);
        var deleted = await admin.MakeCompanyAsync(name: $"{token} deleted");
        (await admin.DeleteAsync(CompanyUrl(deleted))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        Ids(await ListAsync(admin, $"search={token}&sortBy=createdAt")).ShouldBe([active.Id(), inactive.Id()]);
        Ids(await ListAsync(admin, $"search={token}&sortBy=createdAt&status=all")).ShouldBe([active.Id(), inactive.Id()]);
        Ids(await ListAsync(admin, $"search={token}&status=active")).ShouldBe([active.Id()]);
        Ids(await ListAsync(admin, $"search={token}&status=inactive")).ShouldBe([inactive.Id()]);
        Ids(await ListAsync(admin, $"search={token}&status=deleted")).ShouldBe([deleted.Id()]);
        Ids(await ListAsync(admin, $"search={token}&status=DELETED")).ShouldBe([deleted.Id()], "the word is not case-sensitive");
    }

    [Fact]
    public async Task A_deleted_company_is_listed_as_deleted_and_comes_back_into_the_default_list_when_restored()
    {
        var admin = await ManagerAsync();
        var token = Token();
        var company = await admin.MakeCompanyAsync(name: $"{token} bin");
        (await admin.DeleteAsync(CompanyUrl(company))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var bin = await ListAsync(admin, $"search={token}&status=deleted");
        bin.GetProperty("items")[0].Flag("isDeleted").ShouldBeTrue();

        (await admin.PostAsync($"{CompanyUrl(company)}/restore")).StatusCode.ShouldBe(HttpStatusCode.OK);

        Ids(await ListAsync(admin, $"search={token}")).ShouldBe([company.Id()]);
        Ids(await ListAsync(admin, $"search={token}&status=deleted")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_state_that_is_not_one_of_the_four_is_a_400_on_the_field()
    {
        var admin = await ManagerAsync();

        using var response = await admin.GetAsync($"{Url}?status=everything");

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("status").ShouldBe(["The status is all, active, inactive or deleted."]);
    }

    // --- who sees which company ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_sees_the_companies_in_their_scope_and_the_ones_they_made_and_no_others()
    {
        var maker = await ManagerAsync();
        var token = Token();
        var inScope = await maker.MakeCompanyAsync(name: $"{token} in scope");
        var outside = await maker.MakeCompanyAsync(name: $"{token} outside");

        var reader = await ManagerAsync();
        Ids(await ListAsync(reader, $"search={token}")).ShouldBeEmpty("nothing is theirs yet");

        reader.UseCompany(inScope.Id());
        Ids(await ListAsync(reader, $"search={token}")).ShouldBe([inScope.Id()]);

        var own = await reader.MakeCompanyAsync(name: $"{token} own");
        Ids(await ListAsync(reader, $"search={token}&sortBy=createdAt")).ShouldBe([inScope.Id(), own.Id()], "what they made is theirs to see before Identity has put it in their scope");
        Ids(await ListAsync(reader, $"search={token}")).ShouldNotContain(outside.Id());

        // The person who made the other two is not shown what the reader made.
        Ids(await ListAsync(maker, $"search={token}&sortBy=createdAt")).ShouldBe([inScope.Id(), outside.Id()]);
    }

    [Fact]
    public async Task A_person_who_may_use_every_company_sees_every_company()
    {
        var maker = await ManagerAsync();
        var token = Token();
        var one = await maker.MakeCompanyAsync(name: $"{token} one");
        var two = await maker.MakeCompanyAsync(name: $"{token} two");

        var everyone = await ManagerAsync();
        everyone.UseEveryCompany();

        Ids(await ListAsync(everyone, $"search={token}&sortBy=createdAt")).ShouldBe([one.Id(), two.Id()]);
    }

    [Fact]
    public async Task A_company_in_the_scope_is_shown_in_every_state_it_can_be_in()
    {
        var maker = await ManagerAsync();
        var token = Token();
        var off = await maker.MakeCompanyAsync(name: $"{token} off", active: false);
        var gone = await maker.MakeCompanyAsync(name: $"{token} gone");
        (await maker.DeleteAsync(CompanyUrl(gone))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var reader = await ManagerAsync();
        reader.UseCompany(off.Id()).UseCompany(gone.Id());
        reader.SwitchCompanyOff(off.Id());

        Ids(await ListAsync(reader, $"search={token}&status=inactive")).ShouldBe([off.Id()], "switched off in the person's scope: still shown, so it can be switched on");
        Ids(await ListAsync(reader, $"search={token}&status=deleted")).ShouldBe([gone.Id()], "deleted in the person's scope: still shown, so it can be restored");

        var stranger = await ManagerAsync();
        Ids(await ListAsync(stranger, $"search={token}&status=deleted")).ShouldBeEmpty();
        Ids(await ListAsync(stranger, $"search={token}&status=inactive")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_company_a_person_may_not_see_is_a_404_for_every_way_of_reaching_it_and_nothing_changes()
    {
        var owner = await ManagerAsync();
        var company = await owner.MakeCompanyAsync(name: "Not for strangers");
        var stranger = await ManagerAsync();
        var path = CompanyUrl(company);

        using var read = await stranger.GetAsync(path);
        using var save = await stranger.PutAsync(path, new { code = company.Text("code"), name = "Defaced", isActive = true, version = company.Version() });
        using var off = await stranger.PostAsync($"{path}/deactivate");
        using var on = await stranger.PostAsync($"{path}/activate");
        using var delete = await stranger.DeleteAsync(path);
        using var restore = await stranger.PostAsync($"{path}/restore");

        foreach (var response in new[] { read, save, off, on, delete, restore })
        {
            await response.ProblemAsync(HttpStatusCode.NotFound, "company.not_found");
        }

        using var untouched = await owner.GetAsync(path);
        var after = await untouched.ReadJsonAsync();
        after.Text("name").ShouldBe("Not for strangers");
        after.Flag("isActive").ShouldBeTrue();
        after.Flag("isDeleted").ShouldBeFalse();
        after.Version().ShouldBe(company.Version());
    }

    [Fact]
    public async Task What_a_person_may_see_is_what_they_may_also_change_so_a_company_in_their_scope_can_be_edited()
    {
        var owner = await ManagerAsync();
        var company = await owner.MakeCompanyAsync(name: "Shared");
        var colleague = await ManagerAsync();
        colleague.UseCompany(company.Id());

        using var response = await colleague.PutAsync(CompanyUrl(company), new { code = company.Text("code"), name = "Shared, renamed", isActive = true, version = company.Version() });

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        (await response.ReadJsonAsync()).Text("name").ShouldBe("Shared, renamed");
    }
}
