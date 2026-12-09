using System.Net;
using CompanyERP.BuildingBlocks.Tests.TestSupport;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Web;

/// <summary>
/// The working context a request carries is checked against the person's scope in every service (docs/adr/0016): a forged, foreign, switched-off or
/// malformed company or branch is refused whatever the endpoint is, and an endpoint that needs a company or a branch says so.
/// </summary>
public sealed class OrgContextMiddlewareTests
{
    private const long Home = 10;
    private const long Other = 20;
    private const long Off = 30;
    private const long Deleted = 40;
    private const long Everything = 50;

    private const long Main = 101;
    private const long Second = 102;
    private const long Closed = 103;
    private const long ElsewhereBranch = 201;

    // The person may use company 10 (branches 101 and 102; 103 is switched off), company 50 (all its branches), and is assigned to 30 (switched off)
    // and 40 (deleted), which are in the scope but cannot be worked in. Company 20 is not theirs at all.
    private static readonly OrgScope Scope = new(
        AllCompanies: false,
        DefaultCompanyId: Home,
        DefaultBranchId: Main,
        Companies:
        [
            new CompanyScope(Home, IsUsable: true, AllBranches: false, [new BranchScope(Main, true), new BranchScope(Second, true), new BranchScope(Closed, false)]),
            new CompanyScope(Off, IsUsable: false, AllBranches: false, [new BranchScope(301, true)]),
            new CompanyScope(Deleted, IsUsable: false, AllBranches: true, [new BranchScope(401, true)]),
            new CompanyScope(Everything, IsUsable: true, AllBranches: true, [new BranchScope(501, true), new BranchScope(502, true)]),
        ]);

    private static SecuritySnapshot SnapshotFor(OrgScope scope) =>
        new(7, "ada", "Ada", IsActive: true, MustChangePassword: false, Version: 1, Permissions: [], RevokedSessionIds: []) { Scope = scope };

    private static Task<TestApp> StartAsync(OrgScope? scope = null, bool signedIn = true) => TestApp.StartAsync(
        configure: app =>
        {
            app.Use((context, next) =>
            {
                if (signedIn)
                {
                    context.Items[SecurityKeys.SnapshotItem] = SnapshotFor(scope ?? Scope);
                }

                return next(context);
            });

            app.UseMiddleware<OrgContextMiddleware>();

            app.MapGet("/open", (OrgContext org) => Show(org));
            app.MapGet("/company", (OrgContext org) => Show(org)).WithMetadata(new RequireOrgContextAttribute());
            app.MapGet("/branch", (OrgContext org) => Show(org)).WithMetadata(new RequireBranchAttribute());
            app.MapGet("/ignored", (OrgContext org) => Show(org)).WithMetadata(new IgnoreOrgContextAttribute(), new RequireBranchAttribute());
        },
        configureBuilder: builder => builder.Services.AddScoped<OrgContext>());

    private static IResult Show(OrgContext org) => Results.Json(new
    {
        kind = org.Kind.ToString(),
        companyId = org.CompanyId,
        branchId = org.BranchId,
        periodId = org.FinancialPeriodId,
        branches = org.BranchAccess is null ? null : org.BranchAccess.ToArray(),
        allBranches = org.BranchAccess?.IsAll,
    });

    private static async Task<HttpResponseMessage> GetAsync(TestApp host, string path, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return await host.Client.SendAsync(request, Ct);
    }

    private static (string, string) Company(long id) => (ErpHeaders.CompanyId, id.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static (string, string) Branch(long id) => (ErpHeaders.BranchId, id.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (await response.ReadJsonAsync()).StringProperty("code").ShouldBe(code);
    }

    // --- a valid context becomes the organizational context of the request -------------------------------------------------------

    [Fact]
    public async Task With_no_headers_the_context_stays_unset_so_scoped_data_fails_loudly_instead_of_returning_nothing()
    {
        await using var host = await StartAsync();

        var response = await GetAsync(host, "/open");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync();
        body.StringProperty("kind").ShouldBe("Unset");
        body.GetProperty("companyId").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
    }

    [Fact]
    public async Task A_company_of_the_persons_scope_becomes_the_working_company_with_the_branches_they_may_use()
    {
        await using var host = await StartAsync();

        var response = await GetAsync(host, "/company", Company(Home));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync();
        body.StringProperty("kind").ShouldBe("Scoped");
        body.GetProperty("companyId").GetInt64().ShouldBe(Home);
        body.GetProperty("branchId").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        body.GetProperty("branches").EnumerateArray().Select(branch => branch.GetInt64()).ShouldBe([Main, Second], "the switched-off branch is masked");
        body.GetProperty("allBranches").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_branch_of_that_company_becomes_the_selected_branch()
    {
        await using var host = await StartAsync();

        var response = await GetAsync(host, "/branch", Company(Home), Branch(Second));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync();
        body.GetProperty("companyId").GetInt64().ShouldBe(Home);
        body.GetProperty("branchId").GetInt64().ShouldBe(Second);
    }

    [Fact]
    public async Task Someone_assigned_to_every_branch_of_a_company_may_work_in_any_branch_it_has_that_is_switched_on()
    {
        await using var host = await StartAsync();

        (await GetAsync(host, "/branch", Company(Everything), Branch(502))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeRefusedAsync(await GetAsync(host, "/branch", Company(Everything), Branch(Main)), HttpStatusCode.Forbidden, ContextCodes.BranchNotAuthorized);
    }

    [Fact]
    public async Task A_valid_period_header_is_accepted_but_not_made_part_of_the_context_until_the_service_that_holds_periods_checks_it()
    {
        await using var host = await StartAsync();

        var response = await GetAsync(host, "/company", Company(Home), (ErpHeaders.FinancialPeriodId, "9"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).GetProperty("periodId").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
    }

    // --- what is refused, on every endpoint ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("1,2")]
    [InlineData("+7")]
    [InlineData("99999999999999999999")]
    public async Task A_header_that_is_not_one_positive_whole_number_is_malformed_even_on_an_endpoint_that_needs_no_context(string value)
    {
        await using var host = await StartAsync();

        await ShouldBeRefusedAsync(await GetAsync(host, "/open", (ErpHeaders.CompanyId, value)), HttpStatusCode.BadRequest, ContextCodes.Malformed);
        await ShouldBeRefusedAsync(await GetAsync(host, "/open", Company(Home), (ErpHeaders.BranchId, value)), HttpStatusCode.BadRequest, ContextCodes.Malformed);
        await ShouldBeRefusedAsync(await GetAsync(host, "/open", (ErpHeaders.FinancialPeriodId, value)), HttpStatusCode.BadRequest, ContextCodes.Malformed);
    }

    [Fact]
    public async Task A_header_sent_twice_is_malformed()
    {
        await using var host = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/open");
        request.Headers.TryAddWithoutValidation(ErpHeaders.CompanyId, ["10", "10"]);

        await ShouldBeRefusedAsync(await host.Client.SendAsync(request, Ct), HttpStatusCode.BadRequest, ContextCodes.Malformed);
    }

    [Fact]
    public async Task A_company_outside_the_scope_is_refused_on_every_endpoint_so_a_forged_id_fails_everywhere()
    {
        await using var host = await StartAsync();

        foreach (var path in new[] { "/open", "/company", "/branch" })
        {
            await ShouldBeRefusedAsync(await GetAsync(host, path, Company(Other)), HttpStatusCode.Forbidden, ContextCodes.CompanyNotAuthorized);
        }
    }

    [Fact]
    public async Task A_company_that_is_switched_off_or_deleted_is_refused_like_one_that_is_not_the_persons_so_the_answer_tells_nothing()
    {
        await using var host = await StartAsync();

        await ShouldBeRefusedAsync(await GetAsync(host, "/open", Company(Off)), HttpStatusCode.Forbidden, ContextCodes.CompanyNotAuthorized);
        await ShouldBeRefusedAsync(await GetAsync(host, "/open", Company(Deleted)), HttpStatusCode.Forbidden, ContextCodes.CompanyNotAuthorized);
        await ShouldBeRefusedAsync(await GetAsync(host, "/open", Company(Other)), HttpStatusCode.Forbidden, ContextCodes.CompanyNotAuthorized);
    }

    [Fact]
    public async Task A_branch_that_is_not_the_companys_or_not_the_persons_or_switched_off_is_refused()
    {
        await using var host = await StartAsync();

        // Another company's branch, an unknown branch, and the switched-off branch of the right company.
        foreach (var branch in new[] { ElsewhereBranch, 999, Closed, 501 })
        {
            await ShouldBeRefusedAsync(await GetAsync(host, "/open", Company(Home), Branch(branch)), HttpStatusCode.Forbidden, ContextCodes.BranchNotAuthorized);
        }
    }

    [Fact]
    public async Task A_branch_of_a_company_that_is_switched_off_cannot_be_reached_by_naming_the_company_first()
    {
        await using var host = await StartAsync();

        await ShouldBeRefusedAsync(await GetAsync(host, "/open", Company(Off), Branch(301)), HttpStatusCode.Forbidden, ContextCodes.CompanyNotAuthorized);
    }

    [Fact]
    public async Task A_branch_without_a_company_is_a_missing_company_not_a_guess()
    {
        await using var host = await StartAsync();

        await ShouldBeRefusedAsync(await GetAsync(host, "/open", Branch(Main)), HttpStatusCode.BadRequest, ContextCodes.CompanyRequired);
    }

    [Fact]
    public async Task Someone_with_no_company_at_all_cannot_name_one()
    {
        await using var host = await StartAsync(OrgScope.None);

        await ShouldBeRefusedAsync(await GetAsync(host, "/open", Company(Home)), HttpStatusCode.Forbidden, ContextCodes.CompanyNotAuthorized);
        (await GetAsync(host, "/open")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // --- what an endpoint asks for ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_endpoint_that_needs_a_company_refuses_a_request_without_one()
    {
        await using var host = await StartAsync();

        await ShouldBeRefusedAsync(await GetAsync(host, "/company"), HttpStatusCode.BadRequest, ContextCodes.CompanyRequired);
    }

    [Fact]
    public async Task An_endpoint_that_needs_a_branch_refuses_a_request_without_one_and_one_without_a_company_says_so_first()
    {
        await using var host = await StartAsync();

        await ShouldBeRefusedAsync(await GetAsync(host, "/branch", Company(Home)), HttpStatusCode.BadRequest, ContextCodes.BranchRequired);
        await ShouldBeRefusedAsync(await GetAsync(host, "/branch"), HttpStatusCode.BadRequest, ContextCodes.CompanyRequired);
    }

    [Fact]
    public async Task An_endpoint_that_needs_no_context_works_with_or_without_one()
    {
        await using var host = await StartAsync();

        (await GetAsync(host, "/open")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(host, "/open", Company(Home), Branch(Main))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_endpoint_about_the_person_ignores_the_headers_so_a_stale_context_can_be_repaired()
    {
        await using var host = await StartAsync();

        // A forged company, a malformed branch and a switched-off company: none is read, and the endpoint's own requirement does not apply either.
        var response = await GetAsync(host, "/ignored", Company(Other), (ErpHeaders.BranchId, "oops"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).StringProperty("kind").ShouldBe("Unset");
    }

    [Fact]
    public async Task A_request_with_no_signed_in_person_is_not_touched()
    {
        await using var host = await StartAsync(signedIn: false);

        // Authentication decides about it, not this middleware: no snapshot means nothing here to check against.
        var response = await GetAsync(host, "/company", Company(Other));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).StringProperty("kind").ShouldBe("Unset");
    }
}
