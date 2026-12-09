using CompanyERP.Common.Web.Http.InternalApi;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What every backend service must do from its very first commit, run against the real <c>Program</c> of each one:
/// the standard error contract, versioned routes, OpenAPI, correlation, security headers and the public/internal split.
/// </summary>
public abstract class ServiceSmokeTests<TMarker>(ServiceFactory<TMarker> factory, string service)
    where TMarker : class
{
    private int InternalPort => factory.Services.GetRequiredService<IOptions<InternalApiOptions>>().Value.Port;

    private async Task<HttpResponseMessage> GetAsync(string path, bool onInternalPort = false, string? internalKey = null)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        if (onInternalPort)
        {
            request.Headers.Add(LocalPortHeader, InternalPort.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (internalKey is not null)
        {
            request.Headers.Add("X-Internal-Api-Key", internalKey);
        }

        return await client.SendAsync(request, Ct);
    }

    private const string LocalPortHeader = "X-Test-Local-Port";

    [Fact]
    public async Task The_info_endpoint_identifies_the_service()
    {
        var response = await GetAsync($"/api/v1/system/{service}/info");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.ReadJsonAsync();
        json.StringProperty("service").ShouldBe(service);
        json.StringProperty("environment").ShouldBe("Testing");
    }

    [Fact]
    public async Task An_unknown_route_answers_with_the_standard_problem_document()
    {
        var response = await GetAsync("/api/v1/does/not/exist");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var json = await response.ReadJsonAsync();
        json.StringProperty("code").ShouldBe("not_found");
        json.StringProperty("correlationId").ShouldNotBeNullOrEmpty();
        json.StringProperty("traceId").ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task A_route_without_an_api_version_does_not_exist()
    {
        (await GetAsync($"/api/system/{service}/info")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_openapi_document_describes_the_versioned_endpoints()
    {
        var response = await GetAsync("/openapi/v1.json");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(Ct);
        body.ShouldContain($"/api/v1/system/{service}/info");
        body.ShouldContain("\"title\"");
    }

    [Fact]
    public async Task Swagger_ui_is_available_outside_production()
    {
        var response = await GetAsync("/swagger/index.html");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
    }

    [Fact]
    public async Task Health_probes_are_not_reachable_on_the_public_port()
    {
        (await GetAsync("/health/live")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GetAsync("/health/ready")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Health_probes_report_healthy_on_the_internal_port()
    {
        var response = await GetAsync("/health/ready", onInternalPort: true);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).StringProperty("status").ShouldBe("Healthy");
    }

    [Fact]
    public async Task The_internal_port_does_not_serve_public_endpoints()
    {
        (await GetAsync($"/api/v1/system/{service}/info", onInternalPort: true)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Internal_endpoints_need_the_api_key()
    {
        (await GetAsync("/internal/v1/anything", onInternalPort: true)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await GetAsync("/internal/v1/anything", onInternalPort: true, internalKey: "wrong-key-0123456789-0123456789-01")).StatusCode
            .ShouldBe(HttpStatusCode.Unauthorized);

        // With the right key the guard lets the request through; the route itself does not exist yet.
        (await GetAsync("/internal/v1/anything", onInternalPort: true, internalKey: ServiceFactory<TMarker>.InternalKey)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Internal_endpoints_do_not_exist_on_the_public_port_even_with_the_key()
    {
        (await GetAsync("/internal/v1/anything", internalKey: ServiceFactory<TMarker>.InternalKey)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_correlation_id_is_generated_and_a_supplied_one_is_kept()
    {
        var generated = await GetAsync($"/api/v1/system/{service}/info");
        generated.Headers.GetValues("X-Correlation-Id").Single().ShouldNotBeNullOrEmpty();

        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/system/{service}/info");
        request.Headers.Add("X-Correlation-Id", "from-the-gateway-42");

        var echoed = await client.SendAsync(request, Ct);

        echoed.Headers.GetValues("X-Correlation-Id").ShouldBe(["from-the-gateway-42"]);
    }

    [Fact]
    public async Task Security_headers_are_present_and_api_responses_are_not_cacheable()
    {
        var response = await GetAsync($"/api/v1/system/{service}/info");

        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("X-Frame-Options").ShouldBe(["DENY"]);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task The_supported_api_versions_are_advertised()
    {
        var response = await GetAsync($"/api/v1/system/{service}/info");

        response.Headers.GetValues("api-supported-versions").Single().ShouldContain("1.0");
    }
}

// The services are hosted together so that each can reach Identity (its keys, snapshots and change feed), as it does in a real deployment.
[Collection(SharedPlatform.Name)]
public sealed class IdentityServiceTests(PlatformFixture platform)
    : ServiceSmokeTests<IdentityApi>(platform.Identity, "identity");

[Collection(SharedPlatform.Name)]
public sealed class AdministrationServiceTests(PlatformFixture platform)
    : ServiceSmokeTests<AdministrationApi>(platform.Administration, "administration");

[Collection(SharedPlatform.Name)]
public sealed class AuditServiceTests(PlatformFixture platform)
    : ServiceSmokeTests<AuditApi>(platform.Audit, "audit");
