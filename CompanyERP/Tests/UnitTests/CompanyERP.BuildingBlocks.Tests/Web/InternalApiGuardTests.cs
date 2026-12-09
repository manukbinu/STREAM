using System.Globalization;
using System.Net;
using CompanyERP.BuildingBlocks.Tests.TestSupport;
using CompanyERP.Common.Web.Health;
using CompanyERP.Common.Web.Hosting;
using CompanyERP.Common.Web.Http.InternalApi;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Web;

public sealed class InternalApiGuardTests
{
    private const int InternalPort = 7201;
    private const string KeyA = "key-a-0123456789-0123456789-0123456789";
    private const string KeyB = "key-b-0123456789-0123456789-0123456789";

    private static Task<TestApp> StartAsync(params string[] keys) => TestApp.StartAsync(
        configure: app =>
        {
            // TestServer has no real socket, so the test chooses which port the request "arrived" on.
            app.Use((context, next) =>
            {
                if (context.Request.Headers.TryGetValue("X-Test-Local-Port", out var port))
                {
                    context.Connection.LocalPort = int.Parse(port.ToString(), CultureInfo.InvariantCulture);
                }

                return next(context);
            });

            app.UseMiddleware<InternalApiGuardMiddleware>();
            app.MapGet("/internal/v1/ping", () => "pong");
            app.MapGet("/api/hello", () => "hello");
            app.MapErpHealthChecks();
        },
        configureBuilder: builder => builder.Services.Configure<InternalApiOptions>(options =>
        {
            options.Port = InternalPort;
            options.ApiKeys = keys;
        }));

    private static async Task<HttpResponseMessage> GetAsync(TestApp host, string path, bool onInternalPort = false, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        if (onInternalPort)
        {
            request.Headers.Add("X-Test-Local-Port", InternalPort.ToString(CultureInfo.InvariantCulture));
        }

        if (key is not null)
        {
            request.Headers.Add("X-Internal-Api-Key", key);
        }

        return await host.Client.SendAsync(request, Ct);
    }

    [Fact]
    public async Task Public_endpoints_are_served_on_the_public_port()
    {
        await using var host = await StartAsync(KeyA);

        (await GetAsync(host, "/api/hello")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_internal_port_serves_nothing_public()
    {
        await using var host = await StartAsync(KeyA);

        (await GetAsync(host, "/api/hello", onInternalPort: true)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Internal_paths_do_not_exist_on_the_public_port_even_with_a_valid_key()
    {
        await using var host = await StartAsync(KeyA);

        (await GetAsync(host, "/internal/v1/ping", key: KeyA)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Health_probes_do_not_exist_on_the_public_port()
    {
        await using var host = await StartAsync(KeyA);

        (await GetAsync(host, "/health/ready")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GetAsync(host, "/health/live")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Health_probes_work_on_the_internal_port_without_a_key()
    {
        await using var host = await StartAsync(KeyA);

        var response = await GetAsync(host, "/health/ready", onInternalPort: true);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).StringProperty("status").ShouldBe("Healthy");
    }

    [Fact]
    public async Task Internal_endpoints_refuse_a_request_without_a_key()
    {
        await using var host = await StartAsync(KeyA);

        (await GetAsync(host, "/internal/v1/ping", onInternalPort: true)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Internal_endpoints_refuse_a_wrong_key()
    {
        await using var host = await StartAsync(KeyA);

        (await GetAsync(host, "/internal/v1/ping", onInternalPort: true, key: "wrong-key-0123456789-0123456789-0123")).StatusCode
            .ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Internal_endpoints_accept_the_configured_key()
    {
        await using var host = await StartAsync(KeyA);

        var response = await GetAsync(host, "/internal/v1/ping", onInternalPort: true, key: KeyA);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("pong");
    }

    [Theory]
    [InlineData(KeyA)]
    [InlineData(KeyB)]
    public async Task Either_of_two_active_keys_works_so_a_key_can_be_rotated_without_downtime(string key)
    {
        await using var host = await StartAsync(KeyA, KeyB);

        (await GetAsync(host, "/internal/v1/ping", onInternalPort: true, key: key)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task With_no_keys_configured_every_internal_call_is_refused()
    {
        await using var host = await StartAsync();

        (await GetAsync(host, "/internal/v1/ping", onInternalPort: true, key: KeyA)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_key_is_not_accepted_from_a_query_string()
    {
        await using var host = await StartAsync(KeyA);

        (await GetAsync(host, $"/internal/v1/ping?X-Internal-Api-Key={KeyA}", onInternalPort: true)).StatusCode
            .ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_host_refuses_to_start_with_a_key_that_is_too_short()
    {
        var failure = await Should.ThrowAsync<Exception>(() => TestApp.StartAsync(
            configure: _ => { },
            configureBuilder: builder => builder.Services.AddErpMvc(builder.Configuration, new ErpServiceInfo("test", "Test service")),
            settings: new Dictionary<string, string?> { ["Internal:Port"] = "7201", ["Internal:ApiKeys:0"] = "too-short" }));

        failure.ToString().ShouldContain("at least 32 characters");
    }

    [Fact]
    public async Task The_host_refuses_to_start_without_an_internal_port()
    {
        var failure = await Should.ThrowAsync<Exception>(() => TestApp.StartAsync(
            configure: _ => { },
            configureBuilder: builder => builder.Services.AddErpMvc(builder.Configuration, new ErpServiceInfo("test", "Test service"))));

        failure.ToString().ShouldContain("Port");
    }
}
