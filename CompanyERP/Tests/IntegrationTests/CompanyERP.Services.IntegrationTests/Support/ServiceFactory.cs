using System.Globalization;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.TestSupport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// Hosts one real service (its real <c>Program</c>, configuration and pipeline) in memory in the <c>Testing</c> environment, connected
/// to the real PostgreSQL test databases as its own least-privilege role. The background outbox dispatcher is off: tests drive it by
/// hand so they are deterministic.
/// </summary>
public sealed class ServiceFactory<TMarker> : WebApplicationFactory<TMarker>
    where TMarker : class
{
    /// <summary>A throw-away key that exists only in the test hosts' memory; it is not a real credential.</summary>
    public const string InternalKey = "integration-test-internal-key-0123456789";

    /// <summary>When set, the service's outbox is delivered to this handler instead of a real network address.</summary>
    public Func<HttpMessageHandler>? OutboxDestination { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Brings mainDB_test and activitylog_test up to date once per test run (and explains what to do if they do not exist).
        TestDatabases.EnsureMigratedAsync().GetAwaiter().GetResult();

        builder.UseEnvironment("Testing");
        builder.UseSetting("Internal:ApiKeys:0", InternalKey);

        // Each service reads only its own connection string; they connect as the application roles, never as owners.
        builder.UseSetting("ConnectionStrings:Identity", TestDatabases.IdentityApp);
        builder.UseSetting("ConnectionStrings:Administration", TestDatabases.AdministrationApp);
        builder.UseSetting("ConnectionStrings:Audit", TestDatabases.ActivityApp);

        builder.UseSetting("Outbox:Enabled", "false");
        builder.UseSetting("Outbox:Destinations:audit:ApiKey", InternalKey);
        builder.UseSetting("Outbox:LagWarningThreshold", "365.00:00:00"); // a queue nobody drains in a test is not a lag worth reporting

        builder.ConfigureTestServices(services =>
        {
            services.AddTransient<IStartupFilter, LocalPortStartupFilter>();

            if (OutboxDestination is { } destination)
            {
                services.AddHttpClient(HttpOutboxTransport.ClientName).ConfigurePrimaryHttpMessageHandler(destination);
            }
        });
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
