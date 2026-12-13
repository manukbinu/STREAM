using System.Text.RegularExpressions;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The one generic test of Stage 5's gate: every endpoint of the Administration service that works inside a company is found from the routing table (so a new
/// one cannot be forgotten), and each is called with a company or branch the person was not given, with none at all, and refused every time, whatever the
/// route or the body: the person holds every permission of the modules the service answers for, so it is the working context, and nothing else, that says no.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed partial class ScopedEndpointsTests(PlatformFixture platform)
{
    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();

    /// <summary>Every method and path of the service that asks for a company, with each route parameter filled in with 1.</summary>
    private IReadOnlyList<(string Method, string Path)> ScopedRoutes() =>
    [
        .. platform.Administration.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<RequireOrgContextAttribute>() is not null)
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Select(method => (method, "/" + RouteParameter().Replace(endpoint.RoutePattern.RawText!.TrimStart('/'), "1")))),
    ];

    private static string? BodyFor(string method) => method is "POST" or "PUT" ? "{}" : null;

    /// <summary>Somebody with every permission of Administration, Operations and Procurement, and one company of their own with every branch of it.</summary>
    private async Task<(AdminPerson Person, long OwnCompany, long OwnBranch)> PersonWithACompanyAsync()
    {
        var person = await AdminPerson.CreateAsync(platform, [.. PermissionManifests.Administration.PermissionCodes(), .. PermissionManifests.Operations.PermissionCodes(), .. PermissionManifests.Procurement.PermissionCodes()]);
        var own = await person.MakeCompanyAsync();
        person.UseCompany(own.Id());
        var branch = await person.MakeBranchAsync(own.Id());
        return (person, own.Id(), branch.Id());
    }

    [Fact]
    public void The_routing_table_has_the_endpoints_that_work_inside_a_company()
    {
        var routes = ScopedRoutes();

        routes.Count.ShouldBeGreaterThanOrEqualTo(8, "the branches: list, get, create, update, activate, deactivate, delete and restore");
        routes.ShouldContain(("GET", "/api/v1/administration/branches"));
        routes.ShouldContain(("POST", "/api/v1/administration/branches/1/restore"));
        routes.ShouldAllBe(route => route.Path.StartsWith("/api/v1/", StringComparison.Ordinal) && !route.Path.Contains('{'));
    }

    [Fact]
    public async Task The_endpoints_about_the_person_and_not_a_company_do_not_look_at_the_working_context_at_all()
    {
        // A tab that still holds a company that has gone must be able to repair itself and keep the person's own settings.
        var person = await AdminPerson.CreateAsync(platform);

        using var preferences = await person.GetAsync("/api/v1/settings/preferences", company: 999_999_999_999);
        using var context = await person.GetAsync("/api/v1/me/working-context", company: 999_999_999_999, branch: 999_999_999_998);

        preferences.StatusCode.ShouldBe(HttpStatusCode.OK, await preferences.Content.ReadAsStringAsync(Ct));
        context.StatusCode.ShouldBe(HttpStatusCode.OK, await context.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Every_endpoint_that_needs_a_company_refuses_one_that_exists_and_is_not_the_persons()
    {
        var (person, _, _) = await PersonWithACompanyAsync();
        var other = await (await AdminPerson.ManagerAsync(platform)).MakeCompanyAsync();

        foreach (var (method, path) in ScopedRoutes())
        {
            using var response = await person.SendAsync(new HttpMethod(method), path, BodyFor(method), company: other.Id());

            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{method} {path}");
            (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("context.company_not_authorized", $"{method} {path}");
        }
    }

    [Fact]
    public async Task Every_endpoint_that_needs_a_company_refuses_one_that_does_not_exist_in_the_same_words()
    {
        var (person, _, _) = await PersonWithACompanyAsync();

        foreach (var (method, path) in ScopedRoutes())
        {
            using var response = await person.SendAsync(new HttpMethod(method), path, BodyFor(method), company: 999_999_999_999);

            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{method} {path}");
            (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("context.company_not_authorized", $"{method} {path}");
        }
    }

    [Fact]
    public async Task Every_endpoint_that_needs_a_company_refuses_a_branch_that_belongs_to_another_company()
    {
        var (person, own, _) = await PersonWithACompanyAsync();
        var manager = await AdminPerson.ManagerAsync(platform);
        var foreignCompany = await manager.MakeCompanyAsync();
        manager.UseCompany(foreignCompany.Id());
        var foreignBranch = await manager.MakeBranchAsync(foreignCompany.Id());

        foreach (var (method, path) in ScopedRoutes())
        {
            using var response = await person.SendAsync(new HttpMethod(method), path, BodyFor(method), company: own, branch: foreignBranch.Id());

            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{method} {path}");
            (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("context.branch_not_authorized", $"{method} {path}");
        }
    }

    [Fact]
    public async Task Every_endpoint_that_needs_a_company_asks_for_one_when_none_is_sent()
    {
        var (person, _, _) = await PersonWithACompanyAsync();

        foreach (var (method, path) in ScopedRoutes())
        {
            using var response = await person.SendAsync(new HttpMethod(method), path, BodyFor(method));

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{method} {path}");
            (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("context.company_required", $"{method} {path}");
        }
    }

    [Fact]
    public async Task Every_endpoint_that_needs_a_company_refuses_a_header_that_is_not_a_number()
    {
        var (person, own, _) = await PersonWithACompanyAsync();

        foreach (var (method, path) in ScopedRoutes())
        {
            using var response = await person.SendAsync(method: new HttpMethod(method), path: path, body: BodyFor(method), company: own, headers: new Dictionary<string, string> { ["X-Branch-Id"] = "not-a-number" });

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{method} {path}");
            (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("context.malformed", $"{method} {path}");
        }
    }
}
