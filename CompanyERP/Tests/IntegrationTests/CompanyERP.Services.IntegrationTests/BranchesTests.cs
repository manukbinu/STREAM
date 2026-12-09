using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>/api/v1/administration/branches</c> through real HTTP, with real tokens, on the real database. A branch belongs to the company the person is working in,
/// which arrives in <c>X-Company-Id</c> and is checked against their scope before anything else; these tests use two companies throughout, because the point
/// of the endpoints is that nothing of one company can be seen or reached while working in the other.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class BranchesTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/administration/branches";

    private static readonly string[] SummaryFields = ["id", "companyId", "code", "name", "email", "phone", "city", "countryCode", "isActive", "isDeleted", "version"];

    private static readonly string[] DetailFields = [.. SummaryFields, "addressLine1", "addressLine2", "state", "postalCode", "createdAt", "modifiedAt"];

    /// <summary>A person who manages companies and branches and works, in every branch, in a company of their own.</summary>
    private async Task<(AdminPerson Admin, JsonElement Company)> WorkingAsync()
    {
        var admin = await AdminPerson.ManagerAsync(platform);
        var company = await admin.MakeCompanyAsync();
        admin.UseCompany(company.Id());
        return (admin, company);
    }

    private static string BranchUrl(long id) => $"{Url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static Dictionary<string, object?> Form(string? code = null, string? name = null, uint? version = null) => new()
    {
        ["code"] = code ?? AdminNames.Code("B"),
        ["name"] = name ?? AdminNames.Name("Branch"),
        ["isActive"] = true,
        ["version"] = version,
    };

    private static async Task<long> CountLiveAsync(long companyId, string code) =>
        long.Parse(
            (await AdminDb.RowsAsync(
                "SELECT count(*) FROM administration.branches WHERE company_id = @company AND normalized_code = upper(@code) AND is_deleted = false",
                ("company", companyId),
                ("code", code)))[0][0],
            CultureInfo.InvariantCulture);

    // --- who may ask -----------------------------------------------------------------------------------------------------------------

    public static TheoryData<string, string, string> Endpoints => new()
    {
        { "GET", "", PermissionCodes.Administration.Basic.Branches.Branch.View },
        { "GET", "/{id}", PermissionCodes.Administration.Basic.Branches.Branch.View },
        { "POST", "", PermissionCodes.Administration.Basic.Branches.Branch.Create },
        { "PUT", "/{id}", PermissionCodes.Administration.Basic.Branches.Branch.Edit },
        { "POST", "/{id}/activate", PermissionCodes.Administration.Basic.Branches.Branch.Edit },
        { "POST", "/{id}/deactivate", PermissionCodes.Administration.Basic.Branches.Branch.Edit },
        { "DELETE", "/{id}", PermissionCodes.Administration.Basic.Branches.Branch.Delete },
        { "POST", "/{id}/restore", PermissionCodes.Administration.Basic.Branches.Branch.Restore },
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Without_signing_in_every_endpoint_is_a_401_the_application_can_recognise(string method, string path, string permission)
    {
        _ = permission;
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), Url + path.Replace("{id}", "1", StringComparison.Ordinal));

        using var response = await client.SendAsync(request, Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Without_the_permission_each_endpoint_is_a_403_with_the_code_the_application_switches_on(string method, string path, string permission)
    {
        var (admin, company) = await WorkingAsync();
        var branch = await admin.MakeBranchAsync(company.Id());

        var person = await AdminPerson.CreateAsync(platform, [.. AdminPerson.BranchManager.Where(code => code != permission)]);
        person.UseCompany(company.Id());

        using var response = await person.SendAsync(
            new HttpMethod(method),
            Url + path.Replace("{id}", branch.Id().ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal),
            method is "POST" or "PUT" ? "{}" : null,
            company: company.Id());

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    [Fact]
    public async Task The_company_permission_gives_nothing_here_and_the_branch_permission_gives_nothing_there()
    {
        var (admin, company) = await WorkingAsync();
        var companiesOnly = await AdminPerson.CreateAsync(platform, AdminPerson.CompanyManager);
        companiesOnly.UseCompany(company.Id());
        var branchesOnly = await AdminPerson.CreateAsync(platform, AdminPerson.BranchManager);
        branchesOnly.UseCompany(company.Id());
        _ = admin;

        using var branches = await companiesOnly.GetAsync(Url, company.Id());
        using var companies = await branchesOnly.GetAsync("/api/v1/administration/companies", company.Id());

        await branches.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        await companies.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    // --- where the person works ---------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Every_endpoint_needs_the_company_the_person_is_working_in_and_a_missing_one_is_a_400_never_a_default(string method, string path, string permission)
    {
        _ = permission;
        var (admin, company) = await WorkingAsync();
        var branch = await admin.MakeBranchAsync(company.Id());

        using var response = await admin.SendAsync(
            new HttpMethod(method),
            Url + path.Replace("{id}", branch.Id().ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal),
            method is "POST" or "PUT" ? "{}" : null);

        await response.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
    }

    [Fact]
    public async Task A_company_the_person_may_not_use_is_a_403_and_looks_the_same_whether_or_not_it_exists()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        var stranger = await AdminPerson.ManagerAsync(platform);
        stranger.UseCompany(company.Id());

        using var existing = await stranger.GetAsync(Url, company: other.Id());
        using var missing = await stranger.GetAsync(Url, company: 987_654_321);

        var first = await existing.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        var second = await missing.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        first.Text("title").ShouldBe(second.Text("title"));
    }

    [Fact]
    public async Task A_company_that_is_switched_off_or_deleted_in_the_persons_scope_cannot_be_worked_in()
    {
        var (admin, company) = await WorkingAsync();
        admin.SwitchCompanyOff(company.Id());

        using var response = await admin.GetAsync(Url, company.Id());

        await response.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("1,2")]
    [InlineData("+7")]
    [InlineData("99999999999999999999")]
    public async Task A_company_header_that_is_not_one_positive_whole_number_is_a_400(string value)
    {
        var (admin, _) = await WorkingAsync();

        using var response = await admin.SendAsync(HttpMethod.Get, Url, headers: new Dictionary<string, string> { ["X-Company-Id"] = value });

        await response.ProblemAsync(HttpStatusCode.BadRequest, "context.malformed");
    }

    [Fact]
    public async Task A_branch_header_names_a_branch_the_person_may_use_in_that_company_or_is_a_403()
    {
        var (admin, company) = await WorkingAsync();
        var mine = await admin.MakeBranchAsync(company.Id());
        var notMine = await admin.MakeBranchAsync(company.Id());

        var restricted = await AdminPerson.ManagerAsync(platform);
        restricted.UseCompany(company.Id(), allBranches: false, mine.Id());

        using var allowed = await restricted.GetAsync(Url, company.Id(), mine.Id());
        using var refused = await restricted.GetAsync(Url, company.Id(), notMine.Id());
        using var noCompany = await restricted.SendAsync(HttpMethod.Get, Url, headers: new Dictionary<string, string> { ["X-Branch-Id"] = mine.Id().ToString(CultureInfo.InvariantCulture) });

        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        await refused.ProblemAsync(HttpStatusCode.Forbidden, "context.branch_not_authorized");
        await noCompany.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
    }

    [Fact]
    public async Task A_branch_of_another_company_is_not_a_branch_of_this_one_even_if_the_person_may_use_both_companies()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var foreign = await admin.MakeBranchAsync(other.Id());

        using var response = await admin.GetAsync(Url, company.Id(), foreign.Id());

        await response.ProblemAsync(HttpStatusCode.Forbidden, "context.branch_not_authorized");
    }

    // --- making a branch --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_branch_is_made_in_the_company_the_person_is_working_in_and_found_at_the_address_the_answer_gives()
    {
        var (admin, company) = await WorkingAsync();
        var code = AdminNames.Code("DXB");

        using var response = await admin.PostAsync(
            Url,
            new
            {
                code,
                name = "Dubai Branch",
                email = "dxb@abc.example",
                phone = "+971 4 000 0000",
                addressLine1 = "Street 1",
                addressLine2 = "Floor 2",
                city = "Dubai",
                state = "Dubai",
                postalCode = "00000",
                countryCode = "ae",
                isActive = true,
            },
            company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var branch = await response.ReadJsonAsync();
        branch.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);

        branch.Id().ShouldBeGreaterThan(999);
        branch.GetProperty("companyId").GetInt64().ShouldBe(company.Id(), "the company is the one being worked in");
        branch.Text("code").ShouldBe(code);
        branch.Text("name").ShouldBe("Dubai Branch");
        branch.Text("email").ShouldBe("dxb@abc.example");
        branch.Text("phone").ShouldBe("+971 4 000 0000");
        branch.Text("addressLine1").ShouldBe("Street 1");
        branch.Text("addressLine2").ShouldBe("Floor 2");
        branch.Text("city").ShouldBe("Dubai");
        branch.Text("state").ShouldBe("Dubai");
        branch.Text("postalCode").ShouldBe("00000");
        branch.Text("countryCode").ShouldBe("AE");
        branch.Flag("isActive").ShouldBeTrue();
        branch.Flag("isDeleted").ShouldBeFalse();
        branch.Version().ShouldBeGreaterThan(0u);
        branch.IsNull("modifiedAt").ShouldBeTrue();
        DateTimeOffset.Parse(branch.Text("createdAt")!, CultureInfo.InvariantCulture).ShouldBe(TimeProvider.System.GetUtcNow(), TimeSpan.FromMinutes(2));

        response.Headers.Location!.ToString().ShouldEndWith(BranchUrl(branch.Id()));
        using var found = await admin.GetAsync(response.Headers.Location.ToString(), company.Id());
        found.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await found.ReadJsonAsync()).ShouldBeTheSameRecordAs(branch);
    }

    [Fact]
    public async Task Nothing_a_request_says_can_name_the_company_of_a_new_branch()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());

        using var response = await admin.PostAsync(Url, $$"""{"code":"{{AdminNames.Code("F")}}","name":"Forged","companyId":{{other.Id()}},"company_id":{{other.Id()}},"id":5}""", company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var branch = await response.ReadJsonAsync();
        branch.GetProperty("companyId").GetInt64().ShouldBe(company.Id());
        branch.Id().ShouldNotBe(5);
        (await AdminDb.RowsAsync("SELECT company_id FROM administration.branches WHERE id = @id", ("id", branch.Id())))[0][0].ShouldBe(company.Id().ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task What_is_typed_is_tidied_and_a_branch_that_does_not_say_whether_it_is_active_is_switched_on()
    {
        var (admin, company) = await WorkingAsync();
        var code = AdminNames.Code("Mix");

        using var response = await admin.PostAsync(Url, new { code = $" {code} ", name = "  Spaced  ", email = "", phone = " ", countryCode = " gb " }, company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var branch = await response.ReadJsonAsync();
        branch.Text("code").ShouldBe(code);
        branch.Text("name").ShouldBe("Spaced");
        branch.IsNull("email").ShouldBeTrue();
        branch.IsNull("phone").ShouldBeTrue();
        branch.Text("countryCode").ShouldBe("GB");
        branch.Flag("isActive").ShouldBeTrue();

        using var off = await admin.PostAsync(Url, new { code = AdminNames.Code("Off"), name = "Off", isActive = false }, company.Id());
        (await off.ReadJsonAsync()).Flag("isActive").ShouldBeFalse();
    }

    [Fact]
    public async Task A_code_that_a_live_branch_of_the_company_has_is_refused_in_any_case_and_names_the_field()
    {
        var (admin, company) = await WorkingAsync();
        var code = AdminNames.Code("Dup");
        await admin.MakeBranchAsync(company.Id(), code);

        foreach (var attempt in new[] { code, code.ToUpperInvariant(), code.ToLowerInvariant(), $"  {code} " })
        {
            using var response = await admin.PostAsync(Url, Form(attempt), company.Id());

            var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "branch.code_taken");
            problem.FieldErrors("code").ShouldBe(["Another branch of this company already has this code. Choose a different one."]);
        }

        (await CountLiveAsync(company.Id(), code)).ShouldBe(1);
    }

    [Fact]
    public async Task The_same_code_is_fine_in_another_company_and_again_once_the_branch_that_had_it_is_deleted()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var code = AdminNames.Code("Same");
        var first = await admin.MakeBranchAsync(company.Id(), code);

        using var inOther = await admin.PostAsync(Url, Form(code), other.Id());
        inOther.StatusCode.ShouldBe(HttpStatusCode.Created, "codes are unique within a company, not across them");

        (await admin.DeleteAsync(BranchUrl(first.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var again = await admin.PostAsync(Url, Form(code), company.Id());
        again.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    public static TheoryData<string, string, string> BrokenFields => new()
    {
        { "code", "", "Enter the branch code." },
        { "code", "has space", "The code can use letters, digits, hyphens and underscores only." },
        { "code", new string('A', 31), "The code can have at most 30 characters." },
        { "name", "", "Enter the branch name." },
        { "name", new string('N', 201), "The name can have at most 200 characters." },
        { "email", "nope", "Enter an email address such as name@example.com." },
        { "phone", new string('9', 41), "The phone number can have at most 40 characters." },
        { "addressLine1", new string('A', 201), "The address line can have at most 200 characters." },
        { "addressLine2", new string('A', 201), "The address line can have at most 200 characters." },
        { "city", new string('C', 101), "The city can have at most 100 characters." },
        { "state", new string('S', 101), "The state can have at most 100 characters." },
        { "postalCode", new string('P', 21), "The postal code can have at most 20 characters." },
        { "countryCode", "ARE", "The country code is two letters, such as AE or GB." },
    };

    [Theory]
    [MemberData(nameof(BrokenFields))]
    public async Task Each_rule_is_reported_against_the_field_it_is_about_and_nothing_is_made(string field, string value, string message)
    {
        var (admin, company) = await WorkingAsync();
        var code = AdminNames.Code("Bad");
        var form = Form(code);
        form[field] = value;

        using var response = await admin.PostAsync(Url, form, company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldsOf().ShouldBe([field]);
        problem.FieldErrors(field).ShouldBe([message]);
        (await CountLiveAsync(company.Id(), field == "code" ? value : code)).ShouldBe(0);
    }

    [Fact]
    public async Task A_branch_cannot_be_made_in_a_company_that_is_switched_off_or_deleted_even_if_identity_has_not_heard_yet()
    {
        var (admin, company) = await WorkingAsync();
        var gone = await admin.MakeCompanyAsync();
        admin.UseCompany(gone.Id());
        (await admin.PostAsync($"/api/v1/administration/companies/{company.Id()}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.DeleteAsync($"/api/v1/administration/companies/{gone.Id()}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The person's scope still says both are usable (Identity's copy is a moment behind); the companies' own rows say otherwise.
        using var off = await admin.PostAsync(Url, Form(), company.Id());
        using var deleted = await admin.PostAsync(Url, Form(), gone.Id());

        await off.ProblemAsync(HttpStatusCode.Conflict, "branch.company_unavailable");
        await deleted.ProblemAsync(HttpStatusCode.Conflict, "branch.company_unavailable");
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("[]")]
    public async Task A_body_that_is_not_a_form_is_a_400_problem(string body)
    {
        var (admin, company) = await WorkingAsync();

        using var response = await admin.PostAsync(Url, body, company.Id());

        await response.ProblemAsync(HttpStatusCode.BadRequest);
    }

    // --- one branch --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_branch_is_read_in_full_by_its_id_and_only_while_working_in_its_own_company()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var made = await admin.MakeBranchAsync(company.Id(), more: new { city = "Dubai", addressLine1 = "Street 1" });

        using var here = await admin.GetAsync(BranchUrl(made.Id()), company.Id());
        using var there = await admin.GetAsync(BranchUrl(made.Id()), other.Id());

        here.StatusCode.ShouldBe(HttpStatusCode.OK);
        var branch = await here.ReadJsonAsync();
        branch.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        branch.Text("city").ShouldBe("Dubai");
        branch.Text("addressLine1").ShouldBe("Street 1");

        await there.ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");
    }

    [Fact]
    public async Task A_branch_that_does_not_exist_is_a_404_with_its_own_code()
    {
        var (admin, company) = await WorkingAsync();

        using var response = await admin.GetAsync(BranchUrl(999_999_999), company.Id());

        await response.ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");
    }

    // --- changing a branch -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_save_replaces_what_the_branch_says_about_itself_and_never_moves_it_to_another_company()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var made = await admin.MakeBranchAsync(company.Id(), more: new { city = "Dubai", email = "old@abc.example" });
        var code = AdminNames.Code("New");

        using var response = await admin.PutAsync(
            BranchUrl(made.Id()),
            $$"""{"code":"{{code}}","name":"Renamed","countryCode":"ae","isActive":true,"version":{{made.Version()}},"companyId":{{other.Id()}}}""",
            company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var saved = await response.ReadJsonAsync();
        saved.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        saved.GetProperty("companyId").GetInt64().ShouldBe(company.Id(), "a branch never moves");
        saved.Text("code").ShouldBe(code);
        saved.Text("name").ShouldBe("Renamed");
        saved.Text("countryCode").ShouldBe("AE");
        saved.IsNull("city").ShouldBeTrue("a save is the whole form");
        saved.IsNull("email").ShouldBeTrue();
        saved.Version().ShouldNotBe(made.Version());
        saved.IsNull("modifiedAt").ShouldBeFalse();

        using var read = await admin.GetAsync(BranchUrl(made.Id()), company.Id());
        (await read.ReadJsonAsync()).ShouldBeTheSameRecordAs(saved);
    }

    [Fact]
    public async Task A_save_of_a_version_somebody_has_since_replaced_is_a_conflict_and_changes_nothing()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeBranchAsync(company.Id(), name: "Original");

        (await admin.PutAsync(BranchUrl(made.Id()), Form(made.Text("code"), "By the first", made.Version()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var second = await admin.PutAsync(BranchUrl(made.Id()), Form(made.Text("code"), "By the second", made.Version()), company.Id());

        await second.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        using var read = await admin.GetAsync(BranchUrl(made.Id()), company.Id());
        (await read.ReadJsonAsync()).Text("name").ShouldBe("By the first");
    }

    [Fact]
    public async Task A_change_that_lands_between_the_read_and_the_save_is_caught_by_the_database()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeBranchAsync(company.Id(), more: new { phone = "111" });

        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                await AdminDb.ExecuteAsync(connection, transaction, "UPDATE administration.branches SET phone = '222' WHERE id = @id", ("id", made.Id()));

                var save = admin.PutAsync(BranchUrl(made.Id()), Form(made.Text("code"), "Lost the race", made.Version()), company.Id());
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await save;
                await response.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
            }
        }

        (await AdminDb.RowsAsync("SELECT phone FROM administration.branches WHERE id = @id", ("id", made.Id())))[0][0].ShouldBe("222");
    }

    [Fact]
    public async Task A_change_that_states_its_end_is_done_again_when_somebody_else_saved_the_branch_a_moment_before()
    {
        var (admin, company) = await WorkingAsync();
        var switched = await admin.MakeBranchAsync(company.Id(), more: new { phone = "111" });
        var deleted = await admin.MakeBranchAsync(company.Id(), more: new { phone = "111" });

        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                foreach (var id in new[] { switched.Id(), deleted.Id() })
                {
                    await AdminDb.ExecuteAsync(connection, transaction, "UPDATE administration.branches SET phone = '222' WHERE id = @id", ("id", id));
                }

                var off = admin.PostAsync($"{BranchUrl(switched.Id())}/deactivate", company: company.Id());
                var delete = admin.DeleteAsync(BranchUrl(deleted.Id()), company.Id());
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var offResponse = await off;
                using var deleteResponse = await delete;

                offResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await offResponse.Content.ReadAsStringAsync(Ct));
                deleteResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            }
        }

        var rows = await AdminDb.RowsAsync("SELECT is_active, is_deleted, phone FROM administration.branches WHERE id = ANY(@ids) ORDER BY id", ("ids", new[] { switched.Id(), deleted.Id() }));
        rows.Select(row => (row[0], row[1], row[2])).ShouldBe([("False", "False", "222"), ("True", "True", "222")]);
    }

    [Fact]
    public async Task A_save_needs_the_version_it_was_based_on()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeBranchAsync(company.Id());

        using var response = await admin.PutAsync(BranchUrl(made.Id()), new { code = made.Text("code"), name = "No version", isActive = true }, company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("version").ShouldBe(["Send the version of the branch you are changing."]);
    }

    [Theory]
    [MemberData(nameof(BrokenFields))]
    public async Task A_save_has_the_same_rules_as_making_one(string field, string value, string message)
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeBranchAsync(company.Id());
        var form = Form(made.Text("code"), "Valid", made.Version());
        form[field] = value;

        using var response = await admin.PutAsync(BranchUrl(made.Id()), form, company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors(field).ShouldBe([message]);
    }

    [Fact]
    public async Task A_save_may_keep_its_own_code_in_any_case_but_not_take_another_branchs()
    {
        var (admin, company) = await WorkingAsync();
        var one = await admin.MakeBranchAsync(company.Id());
        var other = await admin.MakeBranchAsync(company.Id());

        using var sameCase = await admin.PutAsync(BranchUrl(one.Id()), Form(one.Text("code")!.ToLowerInvariant(), "Same code", one.Version()), company.Id());
        sameCase.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = await sameCase.ReadJsonAsync();

        using var taken = await admin.PutAsync(BranchUrl(one.Id()), Form(other.Text("code")!.ToUpperInvariant(), "Takes the code", saved.Version()), company.Id());

        var problem = await taken.ProblemAsync(HttpStatusCode.Conflict, "branch.code_taken");
        problem.FieldErrors("code").ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_save_of_a_branch_that_does_not_exist_or_belongs_to_another_company_is_a_404()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var foreign = await admin.MakeBranchAsync(other.Id());

        using var missing = await admin.PutAsync(BranchUrl(999_999_999), Form(version: 1), company.Id());
        using var elsewhere = await admin.PutAsync(BranchUrl(foreign.Id()), Form(foreign.Text("code"), "Hijacked", foreign.Version()), company.Id());

        await missing.ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");
        await elsewhere.ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");
        using var untouched = await admin.GetAsync(BranchUrl(foreign.Id()), other.Id());
        (await untouched.ReadJsonAsync()).Text("name").ShouldBe(foreign.Text("name"));
    }

    // --- switching, deleting, restoring ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_branch_is_switched_off_and_on_without_a_version_and_each_switch_is_one_named_entry_in_the_log()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeBranchAsync(company.Id(), name: "Switched Branch");

        using var off = await admin.PostAsync($"{BranchUrl(made.Id())}/deactivate", company: company.Id());
        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        var deactivated = await off.ReadJsonAsync();
        deactivated.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        deactivated.Flag("isActive").ShouldBeFalse();

        using var offAgain = await admin.PostAsync($"{BranchUrl(made.Id())}/deactivate", company: company.Id());
        (await offAgain.ReadJsonAsync()).Version().ShouldBe(deactivated.Version(), "asking for what already is writes nothing");

        (await admin.PostAsync($"{BranchUrl(made.Id())}/activate", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{BranchUrl(made.Id())}/activate", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfRecordAsync("Branch", made.Id());
        entries.Select(entry => entry.Type).ShouldBe(["Create", "ChangeStatus", "ChangeStatus"]);
        entries[1].Description.ShouldBe("Deactivated Branch 'Switched Branch'");
        entries[1].Old!.Value.Flag("isActive").ShouldBeTrue();
        entries[1].New!.Value.Flag("isActive").ShouldBeFalse();
        entries[2].Description.ShouldBe("Activated Branch 'Switched Branch'");
    }

    [Fact]
    public async Task Switching_a_branch_of_another_company_or_one_that_does_not_exist_is_a_404()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var foreign = await admin.MakeBranchAsync(other.Id());

        await (await admin.PostAsync($"{BranchUrl(foreign.Id())}/deactivate", company: company.Id())).ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");
        await (await admin.PostAsync($"{BranchUrl(999_999_999)}/activate", company: company.Id())).ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");

        using var untouched = await admin.GetAsync(BranchUrl(foreign.Id()), other.Id());
        (await untouched.ReadJsonAsync()).Flag("isActive").ShouldBeTrue();
    }

    [Fact]
    public async Task A_deleted_branch_disappears_comes_back_as_it_was_and_asking_twice_is_not_an_error()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeBranchAsync(company.Id(), name: "Gone And Back", active: false);

        using var deleted = await admin.DeleteAsync(BranchUrl(made.Id()), company.Id());
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await deleted.Content.ReadAsStringAsync(Ct)).ShouldBeEmpty();
        await (await admin.GetAsync(BranchUrl(made.Id()), company.Id())).ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");
        (await admin.DeleteAsync(BranchUrl(made.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var restored = await admin.PostAsync($"{BranchUrl(made.Id())}/restore", company: company.Id());
        restored.StatusCode.ShouldBe(HttpStatusCode.OK);
        var branch = await restored.ReadJsonAsync();
        branch.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        branch.Flag("isDeleted").ShouldBeFalse();
        branch.Flag("isActive").ShouldBeFalse("restoring does not switch it on");
        (await admin.PostAsync($"{BranchUrl(made.Id())}/restore", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        (await AdminLog.OfRecordAsync("Branch", made.Id())).Select(entry => entry.Type).ShouldBe(["Create", "Delete", "Restore"]);
    }

    [Fact]
    public async Task A_deleted_branch_cannot_come_back_while_another_has_its_code_or_while_its_company_is_unavailable()
    {
        var (admin, company) = await WorkingAsync();
        var code = AdminNames.Code("Taken");
        var first = await admin.MakeBranchAsync(company.Id(), code);
        (await admin.DeleteAsync(BranchUrl(first.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await admin.MakeBranchAsync(company.Id(), code.ToLowerInvariant());

        using var clash = await admin.PostAsync($"{BranchUrl(first.Id())}/restore", company: company.Id());
        (await clash.ProblemAsync(HttpStatusCode.Conflict, "branch.code_taken")).FieldErrors("code").ShouldNotBeEmpty();

        var lonely = await admin.MakeBranchAsync(company.Id());
        (await admin.DeleteAsync(BranchUrl(lonely.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.PostAsync($"/api/v1/administration/companies/{company.Id()}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var unavailable = await admin.PostAsync($"{BranchUrl(lonely.Id())}/restore", company: company.Id());
        await unavailable.ProblemAsync(HttpStatusCode.Conflict, "branch.company_unavailable");
    }

    [Fact]
    public async Task Deleting_and_restoring_a_branch_that_does_not_exist_or_belongs_to_another_company_are_404s()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var foreign = await admin.MakeBranchAsync(other.Id());

        await (await admin.DeleteAsync(BranchUrl(999_999_999), company.Id())).ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");
        await (await admin.DeleteAsync(BranchUrl(foreign.Id()), company.Id())).ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");
        await (await admin.PostAsync($"{BranchUrl(foreign.Id())}/restore", company: company.Id())).ProblemAsync(HttpStatusCode.NotFound, "branch.not_found");

        (await admin.GetAsync(BranchUrl(foreign.Id()), other.Id())).StatusCode.ShouldBe(HttpStatusCode.OK, "the other company's branch is untouched");
    }

    // --- the activity log ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Making_and_changing_a_branch_leave_entries_filed_under_its_company_with_the_old_and_new_values()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeBranchAsync(company.Id(), name: "Logged Branch", more: new { city = "Dubai" });
        using var saved = await admin.PutAsync(BranchUrl(made.Id()), new { code = made.Text("code"), name = "Logged Branch", city = "Abu Dhabi", isActive = true, version = made.Version() }, company.Id());
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfRecordAsync("Branch", made.Id());

        entries.Select(entry => entry.Type).ShouldBe(["Create", "Update"]);
        entries[0].Description.ShouldBe("Created Branch 'Logged Branch'");
        entries[0].Module.ShouldBe("Administration");
        entries[0].Section.ShouldBe("Basic");
        entries[0].UserId.ShouldBe(admin.UserId);
        entries[0].CompanyId.ShouldBe(company.Id(), "the entry is about a branch of this company");
        entries[0].New!.Value.TryGetProperty("normalizedCode", out _).ShouldBeFalse();
        entries[1].Old!.Value.StringProperty("city").ShouldBe("Dubai");
        entries[1].New!.Value.StringProperty("city").ShouldBe("Abu Dhabi");
    }

    // --- two requests at once ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Two_requests_for_the_same_new_code_in_one_company_cannot_both_win()
    {
        var (admin, company) = await WorkingAsync();
        var code = AdminNames.Code("Race");

        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                await AdminDb.ExecuteAsync(
                    connection,
                    transaction,
                    """
                    INSERT INTO administration.branches (id, company_id, code, normalized_code, name, is_active, created_by, created_at, is_deleted)
                    VALUES (nextval('administration.id_hilo'), @company, @code, upper(@code), 'Made by the other request', true, @by, now(), false)
                    """,
                    ("company", company.Id()),
                    ("code", code),
                    ("by", AdministrationResidue.FirstTestPersonId));

                var request = admin.PostAsync(Url, Form(code), company.Id());
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await request;
                var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "branch.code_taken");
                problem.FieldErrors("code").ShouldNotBeEmpty();
            }
        }

        (await CountLiveAsync(company.Id(), code)).ShouldBe(1);
    }
}
