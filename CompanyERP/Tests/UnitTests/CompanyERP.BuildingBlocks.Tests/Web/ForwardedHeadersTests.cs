using System.Net;
using CompanyERP.BuildingBlocks.Tests.TestSupport;
using CompanyERP.Common.Web.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Web;

public sealed class ForwardedHeadersTests
{
    private static readonly Dictionary<string, string?> TrustedGateway = new() { ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.5" };

    private static void Pipeline(WebApplication app)
    {
        // TestServer has no real socket, so the test chooses the connecting address.
        app.Use((context, next) =>
        {
            if (context.Request.Headers.TryGetValue("X-Test-Remote-Ip", out var address))
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(address.ToString());
            }

            return next(context);
        });

        app.UseForwardedHeaders();
        app.MapGet("/ip", (HttpContext context) => context.Connection.RemoteIpAddress?.ToString());
    }

    private static async Task<string> ClientIpSeenByTheServiceAsync(TestApp host, string connectingFrom)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ip");
        request.Headers.Add("X-Test-Remote-Ip", connectingFrom);
        request.Headers.Add("X-Forwarded-For", "203.0.113.9");

        return await (await host.Client.SendAsync(request, Ct)).Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task The_real_client_ip_is_taken_from_a_configured_proxy()
    {
        await using var host = await TestApp.StartAsync(Pipeline, settings: TrustedGateway);

        (await ClientIpSeenByTheServiceAsync(host, "10.0.0.5")).ShouldBe("203.0.113.9");
    }

    [Fact]
    public async Task Loopback_is_trusted_by_default_for_a_gateway_on_the_same_machine()
    {
        await using var host = await TestApp.StartAsync(Pipeline);

        (await ClientIpSeenByTheServiceAsync(host, "127.0.0.1")).ShouldBe("203.0.113.9");
    }

    [Fact]
    public async Task A_forged_header_from_an_unknown_sender_is_ignored()
    {
        await using var host = await TestApp.StartAsync(Pipeline, settings: TrustedGateway);

        (await ClientIpSeenByTheServiceAsync(host, "198.51.100.7")).ShouldBe("198.51.100.7");
    }

    [Fact]
    public void An_invalid_proxy_address_fails_fast_at_startup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ForwardedHeaders:KnownProxies:0"] = "not-an-ip" })
            .Build();

        var failure = Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddErpForwardedHeaders(configuration));

        failure.Message.ShouldContain("not-an-ip");
    }
}
