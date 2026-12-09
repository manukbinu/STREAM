using System.Globalization;
using CompanyERP.Gateway;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Yarp.ReverseProxy.Forwarder;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// Hosts the real gateway in memory and points its reverse proxy and health probes at in-process service hosts.
/// The gateway keeps its default destination addresses (https://localhost:7101 and so on); this only swaps how a
/// connection to such an address is made.
/// </summary>
public sealed class GatewayFactory(
    IReadOnlyDictionary<int, HttpMessageHandler> servicesByPort,
    IReadOnlyDictionary<string, string>? settings = null)
    : WebApplicationFactory<GatewayApi>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IForwarderHttpClientFactory>(new InProcessForwarderClientFactory(servicesByPort));
            services.AddHttpClient(GatewayHttpClients.DownstreamHealth)
                .ConfigurePrimaryHttpMessageHandler(() => new InProcessRoutingHandler(servicesByPort));
        });
    }
}

internal sealed class InProcessForwarderClientFactory(IReadOnlyDictionary<int, HttpMessageHandler> servicesByPort) : IForwarderHttpClientFactory
{
    public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) =>
        new(new InProcessRoutingHandler(servicesByPort), disposeHandler: true);
}

/// <summary>Delivers a request to the in-process service that owns the destination port; a port nobody owns behaves like a service that is down.</summary>
internal sealed class InProcessRoutingHandler : HttpMessageHandler
{
    private readonly Dictionary<int, HttpMessageInvoker> _servicesByPort;

    public InProcessRoutingHandler(IReadOnlyDictionary<int, HttpMessageHandler> servicesByPort)
    {
        // The invokers must not dispose the shared service handlers: they outlive any single gateway client.
        _servicesByPort = servicesByPort.ToDictionary(entry => entry.Key, entry => new HttpMessageInvoker(entry.Value, disposeHandler: false));
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri ?? throw new InvalidOperationException("The request has no absolute URI.");

        if (!_servicesByPort.TryGetValue(uri.Port, out var service))
        {
            throw new HttpRequestException($"Connection refused: nothing is listening on port {uri.Port}.");
        }

        request.Headers.Remove(LocalPortStartupFilter.HeaderName);
        request.Headers.Add(LocalPortStartupFilter.HeaderName, uri.Port.ToString(CultureInfo.InvariantCulture));

        return service.SendAsync(request, cancellationToken);
    }
}
