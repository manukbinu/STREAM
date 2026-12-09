using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The list of branches (<c>GET /api/v1/administration/branches</c>): always the branches of the one company the person is working in, whatever they are
/// assigned to elsewhere, then paging, sort, search and the state filter, and which of those branches the person is shown (every one, or only the ones they were
/// assigned). Two companies are in play throughout, to prove that one can never be seen from the other.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class BranchesListTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/administration/branches";

    private async Task<(AdminPerson Admin, JsonElement Company)> WorkingAsync()
    {
        var admin = await AdminPerson.ManagerAsync(platform);
        var company = await admin.MakeCompanyAsync();
        admin.UseCompany(company.Id());
        return (admin, company);
    }

    private static string Token() => Guid.NewGuid().ToString("N")[..10];

    private static string BranchUrl(JsonElement branch) => $"{Url}/{branch.Id().ToString(CultureInfo.InvariantCulture)}";

    private static async Task<JsonElement> ListAsync(AdminPerson person, long company, string query)
    {
        using var response = await person.GetAsync($"{Url}?{query}", company);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static long[] Ids(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(item => item.Id())];

    private static string[] Names(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(item => item.Text("name")!)];

    private static string[] Codes(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(item => item.Text("code")!)];

    // --- the shape and the company ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_list_is_a_page_with_the_platforms_paging_fields_and_each_row_has_the_summary_fields_only()
    {
        var (admin, company) = await WorkingAsync();
        await admin.MakeBranchAsync(company.Id());

        var page = await ListAsync(admin, company.Id(), string.Empty);

        page.PropertyNames().ShouldBe(["items", "page", "pageSize", "totalCount", "totalPages", "hasPrevious", "hasNext"], ignoreOrder: true);
        page.GetProperty("totalCount").GetInt64().ShouldBe(1);
        page.GetProperty("page").GetInt32().ShouldBe(1);
        page.GetProperty("pageSize").GetInt32().ShouldBe(25);
        page.GetProperty("items")[0].PropertyNames().ShouldBe(
            ["id", "companyId", "code", "name", "email", "phone", "city", "countryCode", "isActive", "isDeleted", "version"],
            ignoreOrder: true);
        page.GetProperty("items")[0].GetProperty("companyId").GetInt64().ShouldBe(company.Id());
    }

    [Fact]
    public async Task Each_row_carries_the_values_of_its_own_branch_in_the_right_fields()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeBranchAsync(
            company.Id(),
            more: new { email = "row@abc.example", phone = "+971 4 111", city = "City", countryCode = "AE", addressLine1 = "One", addressLine2 = "Two", state = "State", postalCode = "12345" });

        var row = (await ListAsync(admin, company.Id(), $"search={made.Text("code")}")).GetProperty("items")[0];

        row.Text("email").ShouldBe("row@abc.example");
        row.Text("phone").ShouldBe("+971 4 111");
        row.Text("city").ShouldBe("City");
        row.Text("countryCode").ShouldBe("AE");
        row.Text("code").ShouldBe(made.Text("code"));
        row.Text("name").ShouldBe(made.Text("name"));
        row.GetProperty("companyId").GetInt64().ShouldBe(company.Id());
        row.Version().ShouldBe(made.Version());

        using var detail = await admin.GetAsync(BranchUrl(made), company.Id());
        var full = await detail.ReadJsonAsync();
        foreach (var field in row.PropertyNames())
        {
            row.GetProperty(field).GetRawText().ShouldBe(full.GetProperty(field).GetRawText(), $"the list and the record agree about {field}");
        }
    }

    [Fact]
    public async Task A_company_with_no_branches_has_an_empty_list_not_an_error()
    {
        var (admin, company) = await WorkingAsync();

        var page = await ListAsync(admin, company.Id(), string.Empty);

        page.GetProperty("items").GetArrayLength().ShouldBe(0);
        page.GetProperty("totalCount").GetInt64().ShouldBe(0);
    }

    [Fact]
    public async Task The_list_holds_the_branches_of_the_company_being_worked_in_and_of_no_other_whatever_the_person_may_use()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var token = Token();
        var here = await admin.MakeBranchAsync(company.Id(), name: $"{token} here");
        var there = await admin.MakeBranchAsync(other.Id(), name: $"{token} there");

        Ids(await ListAsync(admin, company.Id(), $"search={token}")).ShouldBe([here.Id()]);
        Ids(await ListAsync(admin, other.Id(), $"search={token}")).ShouldBe([there.Id()]);

        // Even a person who may use every company sees one company's branches at a time.
        var everyone = await AdminPerson.ManagerAsync(platform);
        everyone.UseEveryCompany().UseCompany(company.Id()).UseCompany(other.Id());
        Ids(await ListAsync(everyone, company.Id(), $"search={token}&status=all")).ShouldBe([here.Id()]);
    }

    // --- paging ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pages_follow_one_another_without_overlap_or_gap_even_when_the_rows_are_equal_on_the_sort_column()
    {
        var (admin, company) = await WorkingAsync();
        var made = new List<long>();
        for (var index = 0; index < 5; index++)
        {
            made.Add((await admin.MakeBranchAsync(company.Id(), name: "Same Name")).Id());
        }

        var first = await ListAsync(admin, company.Id(), "pageSize=2&page=1");
        var second = await ListAsync(admin, company.Id(), "pageSize=2&page=2");
        var third = await ListAsync(admin, company.Id(), "pageSize=2&page=3");
        var fourth = await ListAsync(admin, company.Id(), "pageSize=2&page=4");

        first.GetProperty("totalCount").GetInt64().ShouldBe(5);
        first.GetProperty("totalPages").GetInt32().ShouldBe(3);
        first.Flag("hasPrevious").ShouldBeFalse();
        first.Flag("hasNext").ShouldBeTrue();
        third.Flag("hasPrevious").ShouldBeTrue();
        third.Flag("hasNext").ShouldBeFalse();
        fourth.GetProperty("items").GetArrayLength().ShouldBe(0);

        Ids(first).Concat(Ids(second)).Concat(Ids(third)).ToList().ShouldBe(made);
    }

    [Theory]
    [InlineData("page=0", 1, 25)]
    [InlineData("page=-7", 1, 25)]
    [InlineData("pageSize=0", 1, 25)]
    [InlineData("pageSize=1000", 1, 200)]
    [InlineData("pageSize=7&page=3", 3, 7)]
    public async Task A_page_or_size_out_of_range_is_brought_into_range_not_refused(string query, int page, int pageSize)
    {
        var (admin, company) = await WorkingAsync();

        var result = await ListAsync(admin, company.Id(), query);

        result.GetProperty("page").GetInt32().ShouldBe(page);
        result.GetProperty("pageSize").GetInt32().ShouldBe(pageSize);
    }

    // --- sorting ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_default_sort_is_by_name_in_any_case_and_each_column_the_list_offers_sorts()
    {
        var (admin, company) = await WorkingAsync();
        var token = Token();
        var one = await admin.MakeBranchAsync(company.Id(), code: $"{token}c", name: $"{token} bravo", active: true, more: new { city = "Zurich" });
        var two = await admin.MakeBranchAsync(company.Id(), code: $"{token}A", name: $"{token} Alpha", active: false, more: new { city = "amsterdam" });
        var three = await admin.MakeBranchAsync(company.Id(), code: $"{token}b", name: $"{token} charlie", active: true);

        Names(await ListAsync(admin, company.Id(), $"search={token}")).ShouldBe([$"{token} Alpha", $"{token} bravo", $"{token} charlie"]);
        Names(await ListAsync(admin, company.Id(), $"search={token}&sortBy=name&sortDirection=desc")).ShouldBe([$"{token} charlie", $"{token} bravo", $"{token} Alpha"]);
        Codes(await ListAsync(admin, company.Id(), $"search={token}&sortBy=code")).ShouldBe([$"{token}A", $"{token}b", $"{token}c"]);
        Codes(await ListAsync(admin, company.Id(), $"search={token}&sortBy=CODE&sortDirection=DESC")).ShouldBe([$"{token}c", $"{token}b", $"{token}A"]);
        Ids(await ListAsync(admin, company.Id(), $"search={token}&sortBy=city")).ShouldBe([three.Id(), two.Id(), one.Id()], "no city first, then in any case");
        Ids(await ListAsync(admin, company.Id(), $"search={token}&sortBy=isActive")).ShouldBe([two.Id(), one.Id(), three.Id()], "switched off first, then by id");
        Ids(await ListAsync(admin, company.Id(), $"search={token}&sortBy=createdAt")).ShouldBe([one.Id(), two.Id(), three.Id()]);
        Ids(await ListAsync(admin, company.Id(), $"search={token}&sortBy=createdAt&sortDirection=desc")).ShouldBe([three.Id(), two.Id(), one.Id()]);
    }

    [Theory]
    [InlineData("bogus", null)]
    [InlineData("legalName", null)]
    [InlineData("name;drop table branches", null)]
    [InlineData("", null)]
    [InlineData("NAME", "ASC")]
    [InlineData("bogus", "sideways")]
    public async Task A_column_the_list_does_not_offer_is_the_default_sort_never_an_error_and_never_part_of_a_query(string sortBy, string? direction)
    {
        var (admin, company) = await WorkingAsync();
        var token = Token();
        await admin.MakeBranchAsync(company.Id(), name: $"{token} b");
        await admin.MakeBranchAsync(company.Id(), name: $"{token} a");

        var query = $"search={token}&sortBy={Uri.EscapeDataString(sortBy)}" + (direction is null ? string.Empty : $"&sortDirection={direction}");

        Names(await ListAsync(admin, company.Id(), query)).ShouldBe([$"{token} a", $"{token} b"]);
    }

    // --- searching -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_search_finds_a_branch_by_a_part_of_its_code_name_email_or_city_in_any_case_and_by_nothing_else()
    {
        var (admin, company) = await WorkingAsync();
        var token = Token();
        var byCode = await admin.MakeBranchAsync(company.Id(), code: $"K{token}", name: "Found by code");
        var byName = await admin.MakeBranchAsync(company.Id(), name: $"The {token} Branch");
        var byEmail = await admin.MakeBranchAsync(company.Id(), name: "Found by email", more: new { email = $"hello@{token}.example" });
        var byCity = await admin.MakeBranchAsync(company.Id(), name: "Found by city", more: new { city = $"Port {token.ToUpperInvariant()}" });
        await admin.MakeBranchAsync(company.Id(), name: "Not found at all", more: new { phone = token, addressLine1 = token, state = token, postalCode = token[..8] });

        Ids(await ListAsync(admin, company.Id(), $"search={token.ToUpperInvariant()}&sortBy=createdAt")).ShouldBe([byCode.Id(), byName.Id(), byEmail.Id(), byCity.Id()]);
        Ids(await ListAsync(admin, company.Id(), $"search={token[2..8]}&sortBy=createdAt")).Length.ShouldBe(4, "a part of the word is enough");
    }

    [Fact]
    public async Task What_is_typed_in_the_search_box_is_text_and_never_a_pattern()
    {
        var (admin, company) = await WorkingAsync();
        var token = Token();
        var percent = await admin.MakeBranchAsync(company.Id(), name: $"{token} 100% done");
        await admin.MakeBranchAsync(company.Id(), name: $"{token} 1000 done");
        var underscore = await admin.MakeBranchAsync(company.Id(), name: $"{token} a_b");
        await admin.MakeBranchAsync(company.Id(), name: $"{token} axb");

        Ids(await ListAsync(admin, company.Id(), $"search={Uri.EscapeDataString($"{token} 100%")}")).ShouldBe([percent.Id()]);
        Ids(await ListAsync(admin, company.Id(), $"search={Uri.EscapeDataString($"{token} a_b")}")).ShouldBe([underscore.Id()]);
        Ids(await ListAsync(admin, company.Id(), $"search={Uri.EscapeDataString("'; DROP TABLE administration.branches; --")}")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_blank_search_is_no_search_and_a_search_is_counted_before_it_is_paged()
    {
        var (admin, company) = await WorkingAsync();
        var token = Token();
        for (var index = 0; index < 4; index++)
        {
            await admin.MakeBranchAsync(company.Id(), name: $"{token} match {index}");
        }

        await admin.MakeBranchAsync(company.Id(), name: "Something else entirely");

        (await ListAsync(admin, company.Id(), "search=%20%20")).GetProperty("totalCount").GetInt64().ShouldBe(5);

        var page = await ListAsync(admin, company.Id(), $"search={token}&pageSize=3");
        page.GetProperty("totalCount").GetInt64().ShouldBe(4);
        page.GetProperty("totalPages").GetInt32().ShouldBe(2);
        page.GetProperty("items").GetArrayLength().ShouldBe(3);
    }

    // --- the state filter -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_state_filter_shows_everything_not_deleted_by_default_and_each_state_on_request()
    {
        var (admin, company) = await WorkingAsync();
        var token = Token();
        var active = await admin.MakeBranchAsync(company.Id(), name: $"{token} active");
        var inactive = await admin.MakeBranchAsync(company.Id(), name: $"{token} inactive", active: false);
        var deleted = await admin.MakeBranchAsync(company.Id(), name: $"{token} deleted");
        (await admin.DeleteAsync(BranchUrl(deleted), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        Ids(await ListAsync(admin, company.Id(), $"search={token}&sortBy=createdAt")).ShouldBe([active.Id(), inactive.Id()]);
        Ids(await ListAsync(admin, company.Id(), $"search={token}&sortBy=createdAt&status=all")).ShouldBe([active.Id(), inactive.Id()]);
        Ids(await ListAsync(admin, company.Id(), $"search={token}&status=active")).ShouldBe([active.Id()]);
        Ids(await ListAsync(admin, company.Id(), $"search={token}&status=inactive")).ShouldBe([inactive.Id()]);
        Ids(await ListAsync(admin, company.Id(), $"search={token}&status=Deleted")).ShouldBe([deleted.Id()]);

        var bin = await ListAsync(admin, company.Id(), $"search={token}&status=deleted");
        bin.GetProperty("items")[0].Flag("isDeleted").ShouldBeTrue();
    }

    [Fact]
    public async Task The_deleted_branches_of_another_company_are_not_in_this_companys_bin()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var token = Token();
        var gone = await admin.MakeBranchAsync(other.Id(), name: $"{token} gone");
        (await admin.DeleteAsync(BranchUrl(gone), other.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        Ids(await ListAsync(admin, company.Id(), $"search={token}&status=deleted")).ShouldBeEmpty();
        Ids(await ListAsync(admin, other.Id(), $"search={token}&status=deleted")).ShouldBe([gone.Id()]);
    }

    [Fact]
    public async Task A_state_that_is_not_one_of_the_four_is_a_400_on_the_field()
    {
        var (admin, company) = await WorkingAsync();

        using var response = await admin.GetAsync($"{Url}?status=everything", company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("status").ShouldBe(["The status is all, active, inactive or deleted."]);
    }

    // --- which branches a person is shown ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_assigned_to_every_branch_sees_every_branch_of_the_company_including_ones_added_later()
    {
        var (admin, company) = await WorkingAsync();
        var token = Token();
        var first = await admin.MakeBranchAsync(company.Id(), name: $"{token} first");

        var everyBranch = await AdminPerson.ManagerAsync(platform);
        everyBranch.UseCompany(company.Id());
        Ids(await ListAsync(everyBranch, company.Id(), $"search={token}")).ShouldBe([first.Id()]);

        // A branch made after their snapshot was taken: "every branch" includes it with no change to the person (the platform answers by company, not by list).
        var later = await admin.MakeBranchAsync(company.Id(), name: $"{token} later");
        Ids(await ListAsync(everyBranch, company.Id(), $"search={token}&sortBy=createdAt")).ShouldBe([first.Id(), later.Id()]);
    }

    [Fact]
    public async Task A_person_assigned_to_some_branches_sees_those_in_whatever_state_and_no_others()
    {
        var (admin, company) = await WorkingAsync();
        var token = Token();
        var mine = await admin.MakeBranchAsync(company.Id(), name: $"{token} mine");
        var off = await admin.MakeBranchAsync(company.Id(), name: $"{token} off", active: false);
        var gone = await admin.MakeBranchAsync(company.Id(), name: $"{token} gone");
        var notMine = await admin.MakeBranchAsync(company.Id(), name: $"{token} not mine");
        (await admin.DeleteAsync(BranchUrl(gone), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var restricted = await AdminPerson.ManagerAsync(platform);
        restricted.UseCompany(company.Id(), allBranches: false, mine.Id(), off.Id(), gone.Id());
        restricted.AddBranch(company.Id(), off.Id(), usable: false);

        Ids(await ListAsync(restricted, company.Id(), $"search={token}&sortBy=createdAt")).ShouldBe([mine.Id(), off.Id()]);
        Ids(await ListAsync(restricted, company.Id(), $"search={token}&status=inactive")).ShouldBe([off.Id()], "switched off and still theirs: shown, so it can be switched on");
        Ids(await ListAsync(restricted, company.Id(), $"search={token}&status=deleted")).ShouldBe([gone.Id()], "deleted and still theirs: shown, so it can be restored");
        Ids(await ListAsync(restricted, company.Id(), $"search={token}&status=all")).ShouldNotContain(notMine.Id());

        // The person with every branch sees them all.
        Ids(await ListAsync(admin, company.Id(), $"search={token}&sortBy=createdAt")).ShouldBe([mine.Id(), off.Id(), notMine.Id()]);
    }

    [Fact]
    public async Task A_person_with_a_list_in_one_company_and_all_branches_in_another_is_shown_each_by_its_own_rule()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var token = Token();
        var a1 = await admin.MakeBranchAsync(company.Id(), name: $"{token} a1");
        await admin.MakeBranchAsync(company.Id(), name: $"{token} a2");
        var b1 = await admin.MakeBranchAsync(other.Id(), name: $"{token} b1");
        var b2 = await admin.MakeBranchAsync(other.Id(), name: $"{token} b2");

        var mixed = await AdminPerson.ManagerAsync(platform);
        mixed.UseCompany(company.Id(), allBranches: false, a1.Id());
        mixed.UseCompany(other.Id());

        Ids(await ListAsync(mixed, company.Id(), $"search={token}")).ShouldBe([a1.Id()]);
        Ids(await ListAsync(mixed, other.Id(), $"search={token}&sortBy=createdAt")).ShouldBe([b1.Id(), b2.Id()]);
    }

    [Fact]
    public async Task A_branch_a_person_is_not_assigned_to_is_a_404_for_every_way_of_reaching_it_and_nothing_changes()
    {
        var (admin, company) = await WorkingAsync();
        var mine = await admin.MakeBranchAsync(company.Id());
        var notMine = await admin.MakeBranchAsync(company.Id(), name: "Not for them");

        var restricted = await AdminPerson.ManagerAsync(platform);
        restricted.UseCompany(company.Id(), allBranches: false, mine.Id());
        var path = BranchUrl(notMine);

        using var read = await restricted.GetAsync(path, company.Id());
        using var save = await restricted.PutAsync(path, new { code = notMine.Text("code"), name = "Defaced", isActive = true, version = notMine.Version() }, company.Id());
        using var off = await restricted.PostAsync($"{path}/deactivate", company: company.Id());
        using var on = await restricted.PostAsync($"{path}/activate", company: company.Id());
        using var delete = await restricted.DeleteAsync(path, company.Id());
        using var restore = await restricted.PostAsync($"{path}/restore", company: company.Id());

        foreach (var response in new[] { read, save, off, on, delete, restore })
        {
            await response.ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");
        }

        using var untouched = await admin.GetAsync(path, company.Id());
        var after = await untouched.ReadJsonAsync();
        after.Text("name").ShouldBe("Not for them");
        after.Flag("isActive").ShouldBeTrue();
        after.Flag("isDeleted").ShouldBeFalse();
        after.Version().ShouldBe(notMine.Version());
    }

    [Fact]
    public async Task A_branch_a_person_is_assigned_to_can_be_changed_by_them()
    {
        var (admin, company) = await WorkingAsync();
        var mine = await admin.MakeBranchAsync(company.Id(), name: "Theirs");
        var restricted = await AdminPerson.ManagerAsync(platform);
        restricted.UseCompany(company.Id(), allBranches: false, mine.Id());

        using var response = await restricted.PutAsync(BranchUrl(mine), new { code = mine.Text("code"), name = "Theirs, renamed", isActive = true, version = mine.Version() }, company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        (await response.ReadJsonAsync()).Text("name").ShouldBe("Theirs, renamed");
    }
}
