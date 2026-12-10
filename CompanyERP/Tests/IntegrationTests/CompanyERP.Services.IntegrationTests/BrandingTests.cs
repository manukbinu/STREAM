using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>GET /api/v1/public/branding</c>: what the login page shows before anyone has signed in. Anonymous, a little cacheable, and the same
/// through the gateway as it is at the service.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class BrandingTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/public/branding";

    [Fact]
    public async Task Anyone_can_ask_and_gets_the_application_name_and_what_the_organization_chose_for_the_sign_in_page()
    {
        using var response = await platform.Administration.CreateClient().GetAsync(Url, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");

        var body = await response.ReadJsonAsync();
        body.PropertyNames().ShouldBe(["applicationName", "companyName", "logoUrl", "backgroundUrl", "loginPage"]);
        body.StringProperty("applicationName").ShouldBe("Company ERP");
        JsonValueKind[] companyNameKinds = [JsonValueKind.Null, JsonValueKind.String];
        companyNameKinds.ShouldContain(body.GetProperty("companyName").ValueKind, "the first company still in use, once there is one, and null before that");

        // What the organization chose for the sign-in page. Its two pictures are said twice: as they always were, beside the application name, and as part of the page. Each is an address
        // or nothing, and the two places agree. (What the page holds is shared by every test of the database, so only its shape is asserted here; its content has tests of its own.)
        var loginPage = body.GetProperty("loginPage");
        loginPage.PropertyNames().ShouldBe(["headline", "message", "accentColor", "backgroundColor", "logoUrl", "backgroundUrl"]);
        body.GetProperty("logoUrl").GetRawText().ShouldBe(loginPage.GetProperty("logoUrl").GetRawText());
        body.GetProperty("backgroundUrl").GetRawText().ShouldBe(loginPage.GetProperty("backgroundUrl").GetRawText());
    }

    [Fact]
    public async Task The_company_name_is_the_first_company_that_was_added_and_is_still_switched_on()
    {
        var manager = await AdminPerson.ManagerAsync(platform);
        await manager.MakeCompanyAsync();   // there is at least one, whatever the other tests have left behind

        var expected = (await AdminDb.RowsAsync("SELECT name FROM administration.companies WHERE is_active AND NOT is_deleted ORDER BY created_at, id LIMIT 1"))[0][0];
        using var response = await platform.Administration.CreateClient().GetAsync(Url, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).StringProperty("companyName").ShouldBe(expected);
    }

    [Fact]
    public async Task It_may_be_kept_for_a_minute_exactly_that_and_not_for_longer_or_not_at_all()
    {
        using var response = await platform.Administration.CreateClient().GetAsync(Url, Ct);

        response.Headers.GetValues("Cache-Control").ShouldBe(["public, max-age=60"], "the shared headers add no-store only when nobody has said otherwise");
        response.Headers.CacheControl!.Public.ShouldBeTrue();
        response.Headers.CacheControl.MaxAge.ShouldBe(TimeSpan.FromSeconds(60));
        response.Headers.CacheControl.NoStore.ShouldBeFalse();
    }

    [Fact]
    public async Task Through_the_gateway_it_is_the_same_answer_with_the_same_cache_header()
    {
        using var client = platform.Gateway.CreateClient();

        using var response = await client.GetAsync(Url, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Cache-Control").ShouldBe(["public, max-age=60"], "the gateway adds its own no-store only when the service said nothing");
        var body = await response.ReadJsonAsync();
        body.StringProperty("applicationName").ShouldBe("Company ERP");
        body.PropertyNames().ShouldBe(["applicationName", "companyName", "logoUrl", "backgroundUrl", "loginPage"]);
    }

    [Fact]
    public async Task A_stale_or_invalid_token_does_not_stop_the_login_page_from_getting_its_branding()
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Url) { Headers = { Authorization = new AuthenticationHeaderValue("Bearer", "an.expired.token") } };

        using var response = await client.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Cache-Control").ShouldBe(["public, max-age=60"]);
    }

    [Fact]
    public async Task Other_endpoints_of_the_service_keep_the_no_store_default()
    {
        using var response = await platform.Administration.CreateClient().GetAsync("/api/v1/system/administration/info", Ct);

        response.Headers.CacheControl!.NoStore.ShouldBeTrue("only branding is cacheable");
    }

    [Fact]
    public async Task A_failure_is_never_cacheable()
    {
        using var response = await platform.Administration.CreateClient().GetAsync("/api/v1/public/does-not-exist", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task The_application_name_comes_from_configuration()
    {
        await using var factory = ConfiguredFactory("Acme Ledger");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Url, Ct);

        (await response.ReadJsonAsync()).StringProperty("applicationName").ShouldBe("Acme Ledger");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_name_in_configuration_falls_back_to_the_default(string configured)
    {
        await using var factory = ConfiguredFactory(configured);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Url, Ct);

        (await response.ReadJsonAsync()).StringProperty("applicationName").ShouldBe("Company ERP");
    }

    [Fact]
    public async Task The_name_is_trimmed()
    {
        await using var factory = ConfiguredFactory("  Acme  ");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Url, Ct);

        (await response.ReadJsonAsync()).StringProperty("applicationName").ShouldBe("Acme");
    }

    private static ServiceFactory<AdministrationApi> ConfiguredFactory(string applicationName) => new()
    {
        Settings = new Dictionary<string, string> { ["Branding:ApplicationName"] = applicationName },
    };
}
