using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// Hosts one real service (its real <c>Program</c>, configuration and pipeline) in memory in the <c>Testing</c> environment.
/// </summary>
public sealed class ServiceFactory<TMarker> : WebApplicationFactory<TMarker>
    where TMarker : class
{
    /// <summary>A throw-away key that exists only in the test host's memory; it is not a real credential.</summary>
    public const string InternalKey = "integration-test-internal-key-0123456789";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Internal:ApiKeys:0", InternalKey);
        builder.ConfigureTestServices(services => services.AddTransient<IStartupFilter, LocalPortStartupFilter>());
    }
}

/// <summary>
/// TestServer has no sockets, so a test says which of the service's two ports a request "arrived" on through the
/// <c>X-Test-Local-Port</c> header. The service's internal-surface guard then behaves exactly as it does on Kestrel.
/// </summary>
internal sealed class LocalPortStartupFilter : IStartupFilter
{
    public const string HeaderName = "X-Test-Local-Port";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextMiddleware) =>
        {
            if (context.Request.Headers.TryGetValue(HeaderName, out var port))
            {
                context.Connection.LocalPort = int.Parse(port.ToString(), CultureInfo.InvariantCulture);
            }

            return nextMiddleware(context);
        });

        next(app);
    };
}
