using CompanyERP.BuildingBlocks.Tests.TestSupport;
using CompanyERP.Common.Web.Http;
using Microsoft.AspNetCore.Builder;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Web;

public sealed class SecurityHeadersTests
{
    private static void Pipeline(WebApplication app)
    {
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseStatusCodePages();
        app.MapGet("/api/v1/data", () => "data");
        app.MapGet("/swagger/index.html", () => "ui");
        app.MapGet("/plain", () => "plain");
    }

    [Fact]
    public async Task Baseline_hardening_headers_are_added_to_every_response()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var response = await host.Client.GetAsync("/plain", Ct);

        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("X-Frame-Options").ShouldBe(["DENY"]);
        response.Headers.GetValues("Referrer-Policy").ShouldBe(["no-referrer"]);
        response.Headers.Contains("Permissions-Policy").ShouldBeTrue();
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("default-src 'none'");
    }

    [Fact]
    public async Task Api_responses_are_never_cached()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var api = await host.Client.GetAsync("/api/v1/data", Ct);
        var other = await host.Client.GetAsync("/plain", Ct);

        api.Headers.CacheControl!.NoStore.ShouldBeTrue();
        other.Headers.CacheControl.ShouldBeNull();
    }

    [Fact]
    public async Task Error_responses_carry_the_headers_as_well()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var response = await host.Client.GetAsync("/does/not/exist", Ct);

        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.NotFound);
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
    }

    [Fact]
    public async Task Swagger_ui_is_exempt_from_the_content_security_policy()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        var response = await host.Client.GetAsync("/swagger/index.html", Ct);

        response.Headers.Contains("Content-Security-Policy").ShouldBeFalse();
        response.Headers.Contains("X-Content-Type-Options").ShouldBeTrue();
    }

    [Fact]
    public async Task The_policy_comes_from_configuration()
    {
        await using var host = await TestApp.StartAsync(
            Pipeline,
            settings: new Dictionary<string, string?> { ["SecurityHeaders:ContentSecurityPolicy"] = "default-src 'self'" });

        var response = await host.Client.GetAsync("/plain", Ct);

        response.Headers.GetValues("Content-Security-Policy").ShouldBe(["default-src 'self'"]);
    }
}
