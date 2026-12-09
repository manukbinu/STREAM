using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>The real gateway in front of the three real services, all in one process.</summary>
[Collection(SharedPlatform.Name)]
public sealed class GatewayTests(PlatformFixture platform)
{
    [Theory]
    [InlineData("identity")]
    [InlineData("administration")]
    [InlineData("audit")]
    public async Task A_request_is_routed_to_the_service_that_owns_it(string service)
    {
        using var client = platform.Gateway.CreateClient();

        var response = await client.GetAsync($"/api/v1/system/{service}/info", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).StringProperty("service").ShouldBe(service);
    }

    [Fact]
    public async Task The_live_probe_is_healthy()
    {
        using var client = platform.Gateway.CreateClient();

        var response = await client.GetAsync("/health/live", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).StringProperty("status").ShouldBe("Healthy");
    }

    [Fact]
    public async Task The_ready_probe_reports_every_service_through_its_internal_port()
    {
        using var client = platform.Gateway.CreateClient();

        var response = await client.GetAsync("/health/ready", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.ReadJsonAsync();
        json.StringProperty("status").ShouldBe("Healthy");
        json.GetProperty("checks").EnumerateArray().Select(check => check.StringProperty("name"))
            .ShouldBe(["self", "identity", "administration", "audit"], ignoreOrder: true);
    }

    [Fact]
    public async Task The_status_endpoint_lists_the_gateway_and_all_services()
    {
        using var client = platform.Gateway.CreateClient();

        var response = await client.GetAsync("/api/v1/system/status", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.ReadJsonAsync();
        json.StringProperty("status").ShouldBe("Healthy");

        var services = json.GetProperty("services").EnumerateArray().ToList();
        services.Select(service => service.StringProperty("name")).ShouldBe(["gateway", "identity", "administration", "audit"], ignoreOrder: true);
        services.ShouldAllBe(service => service.StringProperty("status") == "Healthy");
    }

    [Fact]
    public async Task A_service_that_is_down_makes_the_platform_unready_and_names_the_culprit()
    {
        await using var gateway = platform.CreateGateway(servicesDown: "audit");
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/v1/system/status", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.ReadJsonAsync();
        json.StringProperty("status").ShouldBe("Unhealthy");

        var byName = json.GetProperty("services").EnumerateArray().ToDictionary(s => s.StringProperty("name")!, s => s.StringProperty("status"));
        byName["audit"].ShouldBe("Unhealthy");
        byName["identity"].ShouldBe("Healthy");

        (await client.GetAsync("/health/ready", Ct)).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await client.GetAsync("/health/live", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_request_for_a_service_that_is_down_is_a_502_problem_not_a_hang_or_a_stack_trace()
    {
        await using var gateway = platform.CreateGateway(servicesDown: "identity");
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/v1/system/identity/info", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("bad_gateway");
    }

    [Theory]
    [InlineData("/internal/v1/anything")]
    [InlineData("/internal/v1/activity-events")]
    public async Task Internal_paths_are_never_routed(string path)
    {
        using var client = platform.Gateway.CreateClient();

        (await client.GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_unknown_path_is_a_404_problem()
    {
        using var client = platform.Gateway.CreateClient();

        var response = await client.GetAsync("/api/v1/nothing/here", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("not_found");
    }

    [Fact]
    public async Task Security_headers_and_a_correlation_id_are_added_at_the_edge()
    {
        using var client = platform.Gateway.CreateClient();

        var response = await client.GetAsync("/api/v1/system/identity/info", Ct);

        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("X-Correlation-Id").Single().ShouldNotBeNullOrEmpty();
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task A_client_that_exceeds_the_limit_gets_429_with_retry_after_while_probes_keep_working()
    {
        await using var gateway = platform.CreateGateway(new Dictionary<string, string>
        {
            ["RateLimiting:Global:PermitLimit"] = "3",
            ["RateLimiting:Global:WindowSeconds"] = "60",
        });
        using var client = gateway.CreateClient();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            (await client.GetAsync("/api/v1/system/identity/info", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var limited = await client.GetAsync("/api/v1/system/identity/info", Ct);

        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        limited.Headers.Contains("Retry-After").ShouldBeTrue();
        (await limited.ReadJsonAsync()).StringProperty("code").ShouldBe("rate_limited");

        (await client.GetAsync("/health/live", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
