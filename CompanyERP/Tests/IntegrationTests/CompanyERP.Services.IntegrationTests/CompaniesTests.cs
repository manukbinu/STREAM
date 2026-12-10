using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>/api/v1/administration/companies</c> through real HTTP, with real tokens, on the real database: who may ask, what is made, what is refused and why, what is
/// kept and what is written to the activity log. The people are made by the tests (see <see cref="AdministrationPeople"/>) with exactly the permissions and scope
/// each case needs; the records they make belong to them and to nobody else, so every test finds only its own.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class CompaniesTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/administration/companies";

    private static readonly string[] SummaryFields = ["id", "code", "name", "legalName", "email", "phone", "countryCode", "timeZone", "isActive", "isDeleted", "version"];

    private static readonly string[] DetailFields =
    [
        .. SummaryFields, "registrationNumber", "taxNumber", "website", "addressLine1", "addressLine2", "city", "state", "postalCode", "branchCount", "createdAt", "modifiedAt",
    ];

    private Task<AdminPerson> ManagerAsync() => AdminPerson.ManagerAsync(platform);

    private static string CompanyUrl(long id) => $"{Url}/{id.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The form of a company that is valid, with the name and code given.</summary>
    private static Dictionary<string, object?> Form(string? code = null, string? name = null, uint? version = null) => new()
    {
        ["code"] = code ?? AdminNames.Code("C"),
        ["name"] = name ?? AdminNames.Name("Company"),
        ["isActive"] = true,
        ["version"] = version,
    };

    private static async Task<long> CountLiveAsync(string code) =>
        long.Parse((await AdminDb.RowsAsync("SELECT count(*) FROM administration.companies WHERE normalized_code = upper(@code) AND is_deleted = false", ("code", code)))[0][0], CultureInfo.InvariantCulture);

    // --- who may ask -----------------------------------------------------------------------------------------------------------------

    public static TheoryData<string, string, string> Endpoints => new()
    {
        { "GET", "", PermissionCodes.Administration.Basic.Companies.Company.View },
        { "GET", "/{id}", PermissionCodes.Administration.Basic.Companies.Company.View },
        { "POST", "", PermissionCodes.Administration.Basic.Companies.Company.Create },
        { "PUT", "/{id}", PermissionCodes.Administration.Basic.Companies.Company.Edit },
        { "POST", "/{id}/activate", PermissionCodes.Administration.Basic.Companies.Company.Edit },
        { "POST", "/{id}/deactivate", PermissionCodes.Administration.Basic.Companies.Company.Edit },
        { "DELETE", "/{id}", PermissionCodes.Administration.Basic.Companies.Company.Delete },
        { "POST", "/{id}/restore", PermissionCodes.Administration.Basic.Companies.Company.Restore },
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
        var maker = await ManagerAsync();
        var company = await maker.MakeCompanyAsync();

        // Everything a person who manages companies may do, except this one thing.
        var person = await AdminPerson.CreateAsync(platform, [.. AdminPerson.CompanyManager.Where(code => code != permission)]);
        person.UseEveryCompany();

        using var response = await person.SendAsync(new HttpMethod(method), Url + path.Replace("{id}", company.Id().ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal), method is "POST" or "PUT" ? "{}" : null);

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    [Fact]
    public async Task A_person_with_no_permission_at_all_may_do_nothing_and_changes_nothing()
    {
        var nobody = await AdminPerson.CreateAsync(platform);
        var code = AdminNames.Code("N");

        using var created = await nobody.PostAsync(Url, Form(code));
        using var listed = await nobody.GetAsync(Url);

        await created.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        await listed.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        (await CountLiveAsync(code)).ShouldBe(0);
    }

    [Fact]
    public async Task The_company_headers_are_not_needed_and_a_wrong_one_is_still_refused_before_anything_happens()
    {
        var admin = await ManagerAsync();

        // Companies are global: no header is needed to make one.
        using var plain = await admin.PostAsync(Url, Form());
        plain.StatusCode.ShouldBe(HttpStatusCode.Created);

        // A header that is sent is checked, even here: a company that is not in the person's scope is not one they can name.
        using var foreign = await admin.PostAsync(Url, Form(), company: 987_654_321);
        await foreign.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
    }

    // --- making a company ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_company_is_made_with_what_it_was_given_and_found_at_the_address_the_answer_gives()
    {
        var admin = await ManagerAsync();
        var code = AdminNames.Code("ABC");

        using var response = await admin.PostAsync(Url, new
        {
            code,
            name = "ABC Company",
            legalName = "ABC Trading LLC",
            registrationNumber = "REG-1",
            taxNumber = "TAX-1",
            email = "info@abc.example",
            phone = "+971 4 000 0000",
            website = "https://abc.example",
            addressLine1 = "Street 1",
            addressLine2 = "Floor 2",
            city = "Dubai",
            state = "Dubai",
            postalCode = "00000",
            countryCode = "ae",
            timeZone = "Asia/Dubai",
            isActive = true,
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var company = await response.ReadJsonAsync();
        company.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);

        company.Id().ShouldBeGreaterThan(999, "ids below 1000 are reserved for seeded rows");
        company.Text("code").ShouldBe(code, "the code is kept as it was typed");
        company.Text("name").ShouldBe("ABC Company");
        company.Text("legalName").ShouldBe("ABC Trading LLC");
        company.Text("registrationNumber").ShouldBe("REG-1");
        company.Text("taxNumber").ShouldBe("TAX-1");
        company.Text("email").ShouldBe("info@abc.example");
        company.Text("phone").ShouldBe("+971 4 000 0000");
        company.Text("website").ShouldBe("https://abc.example");
        company.Text("addressLine1").ShouldBe("Street 1");
        company.Text("addressLine2").ShouldBe("Floor 2");
        company.Text("city").ShouldBe("Dubai");
        company.Text("state").ShouldBe("Dubai");
        company.Text("postalCode").ShouldBe("00000");
        company.Text("countryCode").ShouldBe("AE", "a country code is kept in capitals");
        company.Text("timeZone").ShouldBe("Asia/Dubai");
        company.Flag("isActive").ShouldBeTrue();
        company.Flag("isDeleted").ShouldBeFalse();
        company.GetProperty("branchCount").GetInt32().ShouldBe(0);
        company.Version().ShouldBeGreaterThan(0u);
        company.IsNull("modifiedAt").ShouldBeTrue("nobody has changed it yet");

        var createdAt = DateTimeOffset.Parse(company.Text("createdAt")!, CultureInfo.InvariantCulture);
        createdAt.Offset.ShouldBe(TimeSpan.Zero, "times are UTC");
        createdAt.ShouldBe(TimeProvider.System.GetUtcNow(), TimeSpan.FromMinutes(2));

        response.Headers.Location!.ToString().ShouldEndWith(CompanyUrl(company.Id()));

        using var found = await admin.GetAsync(response.Headers.Location.ToString());
        found.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await found.ReadJsonAsync()).ShouldBeTheSameRecordAs(company);
    }

    [Fact]
    public async Task What_is_typed_is_tidied_and_a_blank_value_is_never_stored()
    {
        var admin = await ManagerAsync();
        var code = AdminNames.Code("Mix");

        using var response = await admin.PostAsync(Url, new
        {
            code = $"  {code}  ",
            name = "  Spaced Name  ",
            legalName = "   ",
            email = "",
            phone = "\t",
            countryCode = " gb ",
            timeZone = "  ",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var company = await response.ReadJsonAsync();
        company.Text("code").ShouldBe(code);
        company.Text("name").ShouldBe("Spaced Name");
        company.IsNull("legalName").ShouldBeTrue();
        company.IsNull("email").ShouldBeTrue();
        company.IsNull("phone").ShouldBeTrue();
        company.IsNull("timeZone").ShouldBeTrue("no time zone means UTC until one is set");
        company.Text("countryCode").ShouldBe("GB");
    }

    [Fact]
    public async Task A_company_that_does_not_say_whether_it_is_active_is_switched_on_and_one_that_says_it_is_not_is_switched_off()
    {
        var admin = await ManagerAsync();

        using var silent = await admin.PostAsync(Url, new { code = AdminNames.Code("S"), name = "Silent" });
        using var off = await admin.PostAsync(Url, new { code = AdminNames.Code("O"), name = "Off", isActive = false });

        (await silent.ReadJsonAsync()).Flag("isActive").ShouldBeTrue();
        (await off.ReadJsonAsync()).Flag("isActive").ShouldBeFalse();
    }

    [Fact]
    public async Task What_a_request_says_about_ids_audit_columns_and_version_is_ignored_when_it_makes_a_company()
    {
        var admin = await ManagerAsync();

        using var response = await admin.PostAsync(Url, """
            {"id":5,"code":"%CODE%","name":"Forger","createdBy":1,"createdAt":"2001-01-01T00:00:00Z","isDeleted":true,"version":7,"branchCount":99}
            """.Replace("%CODE%", AdminNames.Code("F"), StringComparison.Ordinal));

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var company = await response.ReadJsonAsync();
        company.Id().ShouldNotBe(5);
        company.Flag("isDeleted").ShouldBeFalse();
        company.GetProperty("branchCount").GetInt32().ShouldBe(0);
        DateTimeOffset.Parse(company.Text("createdAt")!, CultureInfo.InvariantCulture).Year.ShouldBeGreaterThan(2001);

        var row = (await AdminDb.RowsAsync("SELECT created_by FROM administration.companies WHERE id = @id", ("id", company.Id())))[0];
        row[0].ShouldBe(admin.UserId.ToString(CultureInfo.InvariantCulture), "who made it is the person the token names, never what the request says");
    }

    [Fact]
    public async Task A_code_that_a_live_company_has_is_refused_in_any_case_and_names_the_field()
    {
        var admin = await ManagerAsync();
        var code = AdminNames.Code("Dup");
        await admin.MakeCompanyAsync(code);

        foreach (var attempt in new[] { code, code.ToUpperInvariant(), code.ToLowerInvariant(), $"  {code} " })
        {
            using var response = await admin.PostAsync(Url, Form(attempt));

            var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "company.code_taken");
            problem.FieldErrors("code").ShouldBe(["Another company already has this code. Choose a different one."]);
        }

        (await CountLiveAsync(code)).ShouldBe(1);
    }

    [Fact]
    public async Task The_code_of_a_deleted_company_can_be_used_again()
    {
        var admin = await ManagerAsync();
        var code = AdminNames.Code("Reuse");
        var first = await admin.MakeCompanyAsync(code);
        (await admin.DeleteAsync(CompanyUrl(first.Id()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var again = await admin.PostAsync(Url, Form(code));

        again.StatusCode.ShouldBe(HttpStatusCode.Created, await again.Content.ReadAsStringAsync(Ct));
        (await CountLiveAsync(code)).ShouldBe(1);
    }

    public static TheoryData<string, string, string> BrokenFields => new()
    {
        { "code", "", "Enter the company code." },
        { "code", "has space", "The code can use letters, digits, hyphens and underscores only." },
        { "code", "dot.code", "The code can use letters, digits, hyphens and underscores only." },
        { "code", new string('A', 31), "The code can have at most 30 characters." },
        { "name", "", "Enter the company name." },
        { "name", new string('N', 201), "The name can have at most 200 characters." },
        { "legalName", new string('L', 201), "The legal name can have at most 200 characters." },
        { "registrationNumber", new string('R', 51), "The registration number can have at most 50 characters." },
        { "taxNumber", new string('T', 51), "The tax number can have at most 50 characters." },
        { "email", "nope", "Enter an email address such as name@example.com." },
        { "phone", new string('9', 41), "The phone number can have at most 40 characters." },
        { "website", "abc.example", "Enter a website address that starts with http:// or https://." },
        { "website", "javascript:alert(1)", "Enter a website address that starts with http:// or https://." },
        { "addressLine1", new string('A', 201), "The address line can have at most 200 characters." },
        { "addressLine2", new string('A', 201), "The address line can have at most 200 characters." },
        { "city", new string('C', 101), "The city can have at most 100 characters." },
        { "state", new string('S', 101), "The state can have at most 100 characters." },
        { "postalCode", new string('P', 21), "The postal code can have at most 20 characters." },
        { "countryCode", "ARE", "The country code is two letters, such as AE or GB." },
        { "countryCode", "A1", "The country code is two letters, such as AE or GB." },
        { "timeZone", "Mars/Base", "Choose a time zone this system knows, such as Asia/Dubai or Europe/London." },
        { "timeZone", "../../etc/passwd", "Choose a time zone this system knows, such as Asia/Dubai or Europe/London." },
    };

    [Theory]
    [MemberData(nameof(BrokenFields))]
    public async Task Each_rule_is_reported_against_the_field_it_is_about_and_nothing_is_made(string field, string value, string message)
    {
        var admin = await ManagerAsync();
        var code = AdminNames.Code("Bad");
        var form = Form(code);
        form[field] = value;
        var madeCode = field == "code" ? value : code;

        using var response = await admin.PostAsync(Url, form);

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldsOf().ShouldBe([field]);
        problem.FieldErrors(field).ShouldBe([message]);
        (await CountLiveAsync(madeCode)).ShouldBe(0);
    }

    [Fact]
    public async Task A_form_with_several_mistakes_reports_them_all_at_once()
    {
        var admin = await ManagerAsync();

        using var response = await admin.PostAsync(Url, new { code = "", name = "", email = "nope", website = "nope", countryCode = "XYZ" });

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldsOf().ShouldBe(["code", "countryCode", "email", "name", "website"]);
    }

    [Fact]
    public async Task An_empty_object_is_a_form_with_nothing_filled_in_not_a_crash()
    {
        var admin = await ManagerAsync();

        using var response = await admin.PostAsync(Url, "{}");

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldsOf().ShouldBe(["code", "name"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ this is not json")]
    [InlineData("[1,2,3]")]
    [InlineData("\"text\"")]
    [InlineData("""{"code":["a"],"name":{"x":1}}""")]
    public async Task A_body_that_is_not_a_form_is_a_400_problem_that_shows_nothing_of_how_the_service_is_made(string body)
    {
        var admin = await ManagerAsync();

        using var response = await admin.PostAsync(Url, body);

        await response.ProblemAsync(HttpStatusCode.BadRequest);
    }

    // --- one company ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_company_is_read_in_full_by_its_id()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(more: new { legalName = "Legal Name", city = "Dubai", countryCode = "AE" });

        using var response = await admin.GetAsync(CompanyUrl(made.Id()));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var company = await response.ReadJsonAsync();
        company.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        company.Id().ShouldBe(made.Id());
        company.Text("legalName").ShouldBe("Legal Name");
        company.Text("city").ShouldBe("Dubai");
        company.Version().ShouldBe(made.Version());
    }

    [Fact]
    public async Task A_company_that_does_not_exist_is_a_404_with_its_own_code()
    {
        var admin = await ManagerAsync();
        admin.UseEveryCompany();

        using var response = await admin.GetAsync(CompanyUrl(999_999_999));

        await response.ProblemAsync(HttpStatusCode.NotFound, "company.not_found");
    }

    [Fact]
    public async Task An_id_that_is_not_a_number_is_not_a_route()
    {
        var admin = await ManagerAsync();

        using var response = await admin.GetAsync($"{Url}/abc");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_number_of_branches_counts_only_those_that_are_not_deleted()
    {
        var admin = await ManagerAsync();
        var company = await admin.MakeCompanyAsync();
        admin.UseCompany(company.Id());

        var kept = await admin.MakeBranchAsync(company.Id());
        var gone = await admin.MakeBranchAsync(company.Id());
        (await admin.DeleteAsync($"/api/v1/administration/branches/{gone.Id()}", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _ = kept;

        using var response = await admin.GetAsync(CompanyUrl(company.Id()));

        (await response.ReadJsonAsync()).GetProperty("branchCount").GetInt32().ShouldBe(1);
    }

    // --- changing a company ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_save_replaces_what_the_company_says_about_itself_and_moves_its_version_on()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(more: new { legalName = "Old Legal", city = "Dubai", email = "old@abc.example" });
        var code = AdminNames.Code("New");

        using var response = await admin.PutAsync(CompanyUrl(made.Id()), new { code, name = "Renamed", legalName = "New Legal", countryCode = "ae", isActive = true, version = made.Version() });

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var saved = await response.ReadJsonAsync();
        saved.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        saved.Text("code").ShouldBe(code);
        saved.Text("name").ShouldBe("Renamed");
        saved.Text("legalName").ShouldBe("New Legal");
        saved.Text("countryCode").ShouldBe("AE");
        saved.IsNull("city").ShouldBeTrue("a save is the whole form: what it leaves out is no longer kept");
        saved.IsNull("email").ShouldBeTrue();
        saved.Version().ShouldNotBe(made.Version());
        saved.IsNull("modifiedAt").ShouldBeFalse();

        using var read = await admin.GetAsync(CompanyUrl(made.Id()));
        (await read.ReadJsonAsync()).ShouldBeTheSameRecordAs(saved);
    }

    [Fact]
    public async Task A_save_of_a_version_somebody_has_since_replaced_is_a_conflict_and_changes_nothing()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(name: "Original");
        var staleVersion = made.Version();

        using var first = await admin.PutAsync(CompanyUrl(made.Id()), Form(made.Text("code"), "By the first", staleVersion));
        first.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var second = await admin.PutAsync(CompanyUrl(made.Id()), Form(made.Text("code"), "By the second", staleVersion));

        await second.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        using var read = await admin.GetAsync(CompanyUrl(made.Id()));
        (await read.ReadJsonAsync()).Text("name").ShouldBe("By the first");
    }

    [Fact]
    public async Task A_stale_save_is_a_conflict_even_when_it_would_have_changed_nothing()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync();
        using var rename = await admin.PutAsync(CompanyUrl(made.Id()), Form(made.Text("code"), "Another", made.Version()));
        rename.StatusCode.ShouldBe(HttpStatusCode.OK);

        // The form the second person read is the form of the original; sending it unchanged is still sending a version that is no longer current.
        using var response = await admin.PutAsync(CompanyUrl(made.Id()), Form(made.Text("code"), made.Text("name"), made.Version()));

        await response.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
    }

    [Fact]
    public async Task A_change_that_lands_between_the_read_and_the_save_is_caught_by_the_database()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(more: new { phone = "111" });

        // Somebody else, in a transaction of their own, has changed the row and not yet finished: the save below reads the old row, passes the
        // version check, and then has to wait for them. When they commit, the row it meant to change is no longer the one it read.
        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                await AdminDb.ExecuteAsync(connection, transaction, "UPDATE administration.companies SET phone = '222' WHERE id = @id", ("id", made.Id()));

                var save = admin.PutAsync(CompanyUrl(made.Id()), Form(made.Text("code"), "Lost the race", made.Version()));
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await save;
                await response.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
            }
        }

        using var read = await admin.GetAsync(CompanyUrl(made.Id()));
        var company = await read.ReadJsonAsync();
        company.Text("phone").ShouldBe("222", "the other person's change stands");
        company.Text("name").ShouldNotBe("Lost the race");
    }

    [Fact]
    public async Task A_change_that_states_its_end_is_done_again_when_somebody_else_saved_the_company_a_moment_before()
    {
        var admin = await ManagerAsync();
        var switched = await admin.MakeCompanyAsync(more: new { phone = "111" });
        var deleted = await admin.MakeCompanyAsync(more: new { phone = "111" });
        var restored = await admin.MakeCompanyAsync(more: new { phone = "111" });
        (await admin.DeleteAsync(CompanyUrl(restored.Id()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Somebody has the three rows open in a transaction and has changed them; nothing they have not finished is visible. Each request reads the old row,
        // and has to wait to write it. When they finish, the row it read is not the row there is: a person's edit would be refused, but "switch it off", "delete
        // it" and "bring it back" say how things are to be, not what they were, so each is done again, to the row as it now is.
        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                foreach (var id in new[] { switched.Id(), deleted.Id(), restored.Id() })
                {
                    await AdminDb.ExecuteAsync(connection, transaction, "UPDATE administration.companies SET phone = '222' WHERE id = @id", ("id", id));
                }

                var off = admin.PostAsync($"{CompanyUrl(switched.Id())}/deactivate");
                var delete = admin.DeleteAsync(CompanyUrl(deleted.Id()));
                var restore = admin.PostAsync($"{CompanyUrl(restored.Id())}/restore");
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var offResponse = await off;
                using var deleteResponse = await delete;
                using var restoreResponse = await restore;

                offResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await offResponse.Content.ReadAsStringAsync(Ct));
                deleteResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);
                restoreResponse.StatusCode.ShouldBe(HttpStatusCode.OK, await restoreResponse.Content.ReadAsStringAsync(Ct));
                (await offResponse.ReadJsonAsync()).Flag("isActive").ShouldBeFalse();
            }
        }

        var rows = await AdminDb.RowsAsync(
            "SELECT id, is_active, is_deleted, phone FROM administration.companies WHERE id = ANY(@ids) ORDER BY id",
            ("ids", new[] { switched.Id(), deleted.Id(), restored.Id() }));
        rows.Select(row => (row[0], row[1], row[2], row[3])).ShouldBe(
        [
            (switched.Id().ToString(CultureInfo.InvariantCulture), "False", "False", "222"),
            (deleted.Id().ToString(CultureInfo.InvariantCulture), "True", "True", "222"),
            (restored.Id().ToString(CultureInfo.InvariantCulture), "True", "False", "222"),
        ]);
    }

    [Fact]
    public async Task A_save_needs_the_version_it_was_based_on()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync();

        using var response = await admin.PutAsync(CompanyUrl(made.Id()), new { code = made.Text("code"), name = "No version", isActive = true });

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("version").ShouldBe(["Send the version of the company you are changing."]);
    }

    [Theory]
    [MemberData(nameof(BrokenFields))]
    public async Task A_save_has_the_same_rules_as_making_one(string field, string value, string message)
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync();
        var form = Form(made.Text("code"), "Valid", made.Version());
        form[field] = value;

        using var response = await admin.PutAsync(CompanyUrl(made.Id()), form);

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors(field).ShouldBe([message]);
        using var read = await admin.GetAsync(CompanyUrl(made.Id()));
        (await read.ReadJsonAsync()).Version().ShouldBe(made.Version(), "a refused save changes nothing");
    }

    [Fact]
    public async Task A_save_may_keep_its_own_code_in_any_case_but_not_take_another_companys()
    {
        var admin = await ManagerAsync();
        var one = await admin.MakeCompanyAsync();
        var other = await admin.MakeCompanyAsync();

        using var sameCase = await admin.PutAsync(CompanyUrl(one.Id()), Form(one.Text("code")!.ToLowerInvariant(), "Same code", one.Version()));
        sameCase.StatusCode.ShouldBe(HttpStatusCode.OK, "its own code is not a clash, however the case changes");
        var saved = await sameCase.ReadJsonAsync();

        using var taken = await admin.PutAsync(CompanyUrl(one.Id()), Form(other.Text("code")!.ToUpperInvariant(), "Takes the code", saved.Version()));

        var problem = await taken.ProblemAsync(HttpStatusCode.Conflict, "company.code_taken");
        problem.FieldErrors("code").ShouldBe(["Another company already has this code. Choose a different one."]);
    }

    [Fact]
    public async Task A_save_of_a_company_that_does_not_exist_is_a_404()
    {
        var admin = await ManagerAsync();
        admin.UseEveryCompany();

        using var response = await admin.PutAsync(CompanyUrl(999_999_999), Form(version: 1));

        await response.ProblemAsync(HttpStatusCode.NotFound, "company.not_found");
    }

    [Fact]
    public async Task Saving_exactly_what_is_stored_changes_nothing_at_all()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(more: new { city = "Dubai" });
        await platform.FlushOutboxesAsync();

        using var response = await admin.PutAsync(CompanyUrl(made.Id()), new { code = made.Text("code"), name = made.Text("name"), city = "Dubai", isActive = true, version = made.Version() });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = await response.ReadJsonAsync();
        saved.Version().ShouldBe(made.Version(), "no row was written, so the version did not move");
        saved.IsNull("modifiedAt").ShouldBeTrue();
        (await AdminDb.OrgEventsOfAsync("company", made.Id())).Count.ShouldBe(1, "only the creation");
    }

    // --- switching on and off ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_company_is_switched_off_and_on_without_a_version_and_asking_twice_changes_nothing_more()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync();

        using var off = await admin.PostAsync($"{CompanyUrl(made.Id())}/deactivate");
        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        var deactivated = await off.ReadJsonAsync();
        deactivated.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        deactivated.Flag("isActive").ShouldBeFalse();

        using var offAgain = await admin.PostAsync($"{CompanyUrl(made.Id())}/deactivate");
        offAgain.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await offAgain.ReadJsonAsync()).Version().ShouldBe(deactivated.Version(), "asking for what already is writes nothing");

        using var on = await admin.PostAsync($"{CompanyUrl(made.Id())}/activate");
        on.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await on.ReadJsonAsync()).Flag("isActive").ShouldBeTrue();

        using var onAgain = await admin.PostAsync($"{CompanyUrl(made.Id())}/activate");
        onAgain.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Each_switch_is_one_named_entry_in_the_activity_log_and_asking_for_what_already_is_adds_none()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(name: "Switched Company");

        (await admin.PostAsync($"{CompanyUrl(made.Id())}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{CompanyUrl(made.Id())}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{CompanyUrl(made.Id())}/activate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfRecordAsync("Company", made.Id());

        entries.Select(entry => entry.Type).ShouldBe(["Create", "ChangeStatus", "ChangeStatus"]);
        var off = entries[1];
        off.Description.ShouldBe("Deactivated Company 'Switched Company'");
        off.Module.ShouldBe("Administration");
        off.Section.ShouldBe("Basic");
        off.UserId.ShouldBe(admin.UserId);
        off.Old!.Value.PropertyNames().ShouldBe(["isActive"]);
        off.Old!.Value.Flag("isActive").ShouldBeTrue();
        off.New!.Value.PropertyNames().ShouldBe(["isActive"]);
        off.New!.Value.Flag("isActive").ShouldBeFalse();
        off.Metadata!.Value.StringProperty("label").ShouldBe("Switched Company");
        entries[2].Description.ShouldBe("Activated Company 'Switched Company'");
    }

    [Fact]
    public async Task Switching_through_the_form_is_the_same_one_entry_and_a_form_that_only_switches_makes_no_update_entry()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(name: "Form Switch");

        // Only the state changes.
        using var switched = await admin.PutAsync(CompanyUrl(made.Id()), new { code = made.Text("code"), name = "Form Switch", isActive = false, version = made.Version() });
        switched.StatusCode.ShouldBe(HttpStatusCode.OK);
        var afterSwitch = await switched.ReadJsonAsync();

        // The state and a name change together.
        using var both = await admin.PutAsync(CompanyUrl(made.Id()), new { code = made.Text("code"), name = "Form Switch Renamed", isActive = true, version = afterSwitch.Version() });
        both.StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfRecordAsync("Company", made.Id());

        entries.Select(entry => entry.Type).Order(StringComparer.Ordinal).ShouldBe(["ChangeStatus", "ChangeStatus", "Create", "Update"]);
        var update = entries.Single(entry => entry.Type == "Update");
        update.Old!.Value.PropertyNames().ShouldBe(["name"], "the status is not in the generic entry: a named entry records it");
        update.Old!.Value.StringProperty("name").ShouldBe("Form Switch");
        update.New!.Value.PropertyNames().ShouldBe(["name"]);
        update.New!.Value.StringProperty("name").ShouldBe("Form Switch Renamed");
    }

    [Fact]
    public async Task Switching_a_company_that_does_not_exist_is_a_404()
    {
        var admin = await ManagerAsync();
        admin.UseEveryCompany();

        using var response = await admin.PostAsync($"{CompanyUrl(999_999_999)}/deactivate");

        await response.ProblemAsync(HttpStatusCode.NotFound, "company.not_found");
    }

    // --- deleting and restoring -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_deleted_company_disappears_and_asking_again_is_not_an_error()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync();

        using var deleted = await admin.DeleteAsync(CompanyUrl(made.Id()));
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await deleted.Content.ReadAsStringAsync(Ct)).ShouldBeEmpty();

        using var gone = await admin.GetAsync(CompanyUrl(made.Id()));
        await gone.ProblemAsync(HttpStatusCode.NotFound, "company.not_found");

        using var asked = await admin.GetAsync($"{CompanyUrl(made.Id())}?includeDeleted=true");
        asked.StatusCode.ShouldBe(HttpStatusCode.OK, "the Deleted records screen asks for it, to show it before restoring it");
        (await asked.ReadJsonAsync()).Flag("isDeleted").ShouldBeTrue();

        using var again = await admin.DeleteAsync(CompanyUrl(made.Id()));
        again.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var row = (await AdminDb.RowsAsync("SELECT is_deleted, deleted_by FROM administration.companies WHERE id = @id", ("id", made.Id())))[0];
        row[0].ShouldBe("True", "the row stays, flagged: a delete is a soft delete");
        row[1].ShouldBe(admin.UserId.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Deleting_and_restoring_are_entries_in_the_activity_log_and_a_repeat_adds_none()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(name: "Gone And Back");

        (await admin.DeleteAsync(CompanyUrl(made.Id()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.DeleteAsync(CompanyUrl(made.Id()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.PostAsync($"{CompanyUrl(made.Id())}/restore")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{CompanyUrl(made.Id())}/restore")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfRecordAsync("Company", made.Id());

        entries.Select(entry => entry.Type).ShouldBe(["Create", "Delete", "Restore"]);
        entries[1].Description.ShouldBe("Deleted Company 'Gone And Back'");
        entries[2].Description.ShouldBe("Restored Company 'Gone And Back'");
    }

    [Fact]
    public async Task A_company_that_still_has_branches_cannot_be_deleted_until_they_are_gone()
    {
        var admin = await ManagerAsync();
        var company = await admin.MakeCompanyAsync();
        admin.UseCompany(company.Id());
        var branch = await admin.MakeBranchAsync(company.Id());
        using var switchedOff = await admin.PostAsync($"/api/v1/administration/branches/{branch.Id()}/deactivate", company: company.Id());
        switchedOff.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var refused = await admin.DeleteAsync(CompanyUrl(company.Id()));

        await refused.ProblemAsync(HttpStatusCode.Conflict, "company.has_branches");
        (await admin.GetAsync(CompanyUrl(company.Id()))).StatusCode.ShouldBe(HttpStatusCode.OK);

        // A branch that is switched off still counts; one that is deleted does not.
        (await admin.DeleteAsync($"/api/v1/administration/branches/{branch.Id()}", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var allowed = await admin.DeleteAsync(CompanyUrl(company.Id()));
        allowed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_branches_of_another_company_never_stop_a_company_being_deleted()
    {
        var admin = await ManagerAsync();
        var withBranches = await admin.MakeCompanyAsync();
        var alone = await admin.MakeCompanyAsync();
        admin.UseCompany(withBranches.Id());
        await admin.MakeBranchAsync(withBranches.Id());

        // Working in the company that has a branch, delete the one that has none: the working company's branches are not the question.
        using var response = await admin.DeleteAsync(CompanyUrl(alone.Id()), company: withBranches.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_deleted_company_is_brought_back_as_it_was()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(active: false);
        (await admin.DeleteAsync(CompanyUrl(made.Id()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var restored = await admin.PostAsync($"{CompanyUrl(made.Id())}/restore");

        restored.StatusCode.ShouldBe(HttpStatusCode.OK);
        var company = await restored.ReadJsonAsync();
        company.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        company.Flag("isDeleted").ShouldBeFalse();
        company.Flag("isActive").ShouldBeFalse("restoring does not switch it on");
        company.Text("code").ShouldBe(made.Text("code"));
        (await admin.GetAsync(CompanyUrl(made.Id()))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_deleted_company_cannot_come_back_while_another_has_its_code()
    {
        var admin = await ManagerAsync();
        var code = AdminNames.Code("Taken");
        var first = await admin.MakeCompanyAsync(code);
        (await admin.DeleteAsync(CompanyUrl(first.Id()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await admin.MakeCompanyAsync(code.ToLowerInvariant());

        using var response = await admin.PostAsync($"{CompanyUrl(first.Id())}/restore");

        var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "company.code_taken");
        problem.FieldErrors("code").ShouldNotBeEmpty();
        (await CountLiveAsync(code)).ShouldBe(1);
    }

    [Fact]
    public async Task Restoring_and_deleting_a_company_that_does_not_exist_are_404s()
    {
        var admin = await ManagerAsync();
        admin.UseEveryCompany();

        await (await admin.PostAsync($"{CompanyUrl(999_999_999)}/restore")).ProblemAsync(HttpStatusCode.NotFound, "company.not_found");
        await (await admin.DeleteAsync(CompanyUrl(999_999_999))).ProblemAsync(HttpStatusCode.NotFound, "company.not_found");
    }

    // --- the activity log ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Making_and_changing_a_company_leave_entries_with_who_what_and_the_old_and_new_values()
    {
        var admin = await ManagerAsync();
        var made = await admin.MakeCompanyAsync(name: "Logged Company", more: new { city = "Dubai" });
        using var saved = await admin.PutAsync(CompanyUrl(made.Id()), new { code = made.Text("code"), name = "Logged Company", city = "Abu Dhabi", phone = "123", isActive = true, version = made.Version() });
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfRecordAsync("Company", made.Id());

        entries.Select(entry => entry.Type).ShouldBe(["Create", "Update"]);

        var create = entries[0];
        create.Description.ShouldBe("Created Company 'Logged Company'");
        create.Module.ShouldBe("Administration");
        create.Section.ShouldBe("Basic");
        create.UserId.ShouldBe(admin.UserId);
        create.FinancialPeriodId.ShouldBeNull("a company is not about a period");
        create.New!.Value.StringProperty("name").ShouldBe("Logged Company");
        create.New!.Value.StringProperty("city").ShouldBe("Dubai");
        create.New!.Value.TryGetProperty("normalizedCode", out _).ShouldBeFalse("what is derived from the code is never news");

        var update = entries[1];
        update.Description.ShouldStartWith("Updated Company 'Logged Company' (");
        update.Old!.Value.StringProperty("city").ShouldBe("Dubai");
        update.New!.Value.StringProperty("city").ShouldBe("Abu Dhabi");
        update.New!.Value.StringProperty("phone").ShouldBe("123");
        update.New!.Value.TryGetProperty("name", out _).ShouldBeFalse("only what changed is in the entry");
    }

    [Fact]
    public async Task A_refused_request_leaves_nothing_in_the_log_and_no_company()
    {
        var admin = await ManagerAsync();
        var code = AdminNames.Code("Nothing");
        await admin.MakeCompanyAsync(code);
        await platform.FlushOutboxesAsync();

        (await admin.PostAsync(Url, Form(code))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await admin.PostAsync(Url, Form("bad code"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await platform.FlushOutboxesAsync();

        (await CountLiveAsync(code)).ShouldBe(1);
        // What the one company was made with (its year and periods) is in the log too; the refused requests added nothing to it.
        (await AdminLog.OfTypeByAsync("Create", admin.UserId)).Count(entry => entry.Entity == "Company").ShouldBe(1);
    }

    // --- two requests at once ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Two_requests_for_the_same_new_code_cannot_both_win_and_the_loser_is_told_what_the_first_look_would_have_told_it()
    {
        var admin = await ManagerAsync();
        var code = AdminNames.Code("Race");

        // Somebody else is in the middle of making a company with this code: their row is not visible yet, so the request's own look finds no clash,
        // and it is the unique index that has to refuse it when they finish.
        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                await AdminDb.ExecuteAsync(
                    connection,
                    transaction,
                    """
                    INSERT INTO administration.companies (id, code, normalized_code, name, is_active, created_by, created_at, is_deleted)
                    VALUES (nextval('administration.id_hilo'), @code, upper(@code), 'Made by the other request', true, @by, now(), false)
                    """,
                    ("code", code),
                    ("by", AdministrationResidue.FirstTestPersonId));

                var request = admin.PostAsync(Url, Form(code));
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await request;
                var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "company.code_taken");
                problem.FieldErrors("code").ShouldNotBeEmpty();
            }
        }

        (await CountLiveAsync(code)).ShouldBe(1);
        (await AdminDb.RowsAsync("SELECT count(*) FROM administration.outbox_messages WHERE payload ->> 'code' = @code", ("code", code)))[0][0].ShouldBe("0", "the refused company left no event behind");
    }
}
