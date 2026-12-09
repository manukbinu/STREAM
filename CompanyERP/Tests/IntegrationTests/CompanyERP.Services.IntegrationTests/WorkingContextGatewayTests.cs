using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The gateway sends the working context to Administration, though the rest of <c>/api/v1/me</c> belongs to Identity: the more specific route wins. Real
/// people, signed in at the real Identity, ask through the real gateway, as the application does.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class WorkingContextGatewayTests(PlatformFixture platform)
{
    [Fact]
    public async Task The_working_context_is_answered_by_Administration_not_by_Identity()
    {
        var visitor = await Visitor.SignInAsync(platform);

        using var response = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, "/api/v1/me/working-context");

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var context = await response.ReadJsonAsync();
        context.PropertyNames().ShouldBe(["current", "missing", "companies"], ignoreOrder: true);
        context.GetProperty("current").PropertyNames().ShouldBe(["company", "branch", "financialYear", "financialPeriod"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("GET", "/api/v1/me/working-context/options?companyId=987654321")]
    [InlineData("PUT", "/api/v1/me/working-context")]
    public async Task Every_endpoint_of_the_working_context_is_routed_to_Administration(string method, string path)
    {
        var visitor = await Visitor.SignInAsync(platform);

        // A person with no company is refused by Administration's own rule, which Identity has no way of saying.
        using var response = await visitor.ThroughTheGatewayAsync(new HttpMethod(method), path, method == "PUT" ? """{"companyId":987654321}""" : null);

        await response.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
    }

    [Fact]
    public async Task Without_a_token_the_answer_is_Administrations_401()
    {
        using var client = platform.Gateway.CreateClient();

        using var response = await client.GetAsync("/api/v1/me/working-context", Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [InlineData("/api/v1/me")]
    [InlineData("/api/v1/me/permissions")]
    [InlineData("/api/v1/me/navigation")]
    public async Task The_rest_of_me_still_goes_to_Identity(string path)
    {
        var visitor = await Visitor.SignInAsync(platform);

        using var response = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, path);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task The_companies_and_branches_are_routed_to_Administration()
    {
        var visitor = await Visitor.SignInAsync(platform, mustChangePassword: false, "system-administrator");

        using var companies = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, "/api/v1/administration/companies");
        using var branches = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, "/api/v1/administration/branches");

        companies.StatusCode.ShouldBe(HttpStatusCode.OK, await companies.Content.ReadAsStringAsync(Ct));
        (await companies.ReadJsonAsync()).PropertyNames().ShouldBe(["items", "page", "pageSize", "totalCount", "totalPages", "hasPrevious", "hasNext"], ignoreOrder: true);

        // The branches need the company the person works in: Administration says so, which proves it is Administration that answered.
        await branches.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
    }

    [Theory]
    [InlineData("POST", "/internal/v1/org/republish")]
    [InlineData("POST", "/internal/v1/org-events")]
    public async Task What_services_say_to_each_other_is_never_routed(string method, string path)
    {
        using var client = platform.Gateway.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Add("X-Internal-Api-Key", ServiceFactory<AdministrationApi>.InternalKey);

        using var response = await client.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
