using System.Globalization;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Web.Security;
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

    /// <summary>When set, the service reaches Identity (its keys, its snapshots, its change feed) through this handler.</summary>
    public Func<HttpMessageHandler>? IdentityDestination { get; init; }

    /// <summary>Settings that replace the test defaults, for a test about one of them.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

    /// <summary>A clock the test controls, to make tokens expire and windows pass without waiting.</summary>
    public TimeProvider? Time { get; init; }

    /// <summary>More services for the test host, for example a controller that exists only to be protected.</summary>
    public Action<IServiceCollection>? ConfigureTestHost { get; init; }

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
        builder.UseSetting("Maintenance:Enabled", "false"); // a test that moves the clock must not purge data other tests are using
        builder.UseSetting("Outbox:LagWarningThreshold", "365.00:00:00"); // a queue nobody drains in a test is not a lag worth reporting

        // Authentication. Identity signs with a key made for this run; the others read its public keys over the in-memory "network".
        builder.UseSetting("Jwt:SigningKeys:0:PrivateKeyPem", TestSigningKey.Pem);
        builder.UseSetting("Identity:InternalApiKey", InternalKey);
        builder.UseSetting("Identity:ChangePollInterval", "00:00:00.200");
        builder.UseSetting("Identity:FailClosedAfter", "00:00:06");
        builder.UseSetting("Auth:PasswordHashIterations", "1000"); // fast; the strength of the real setting is not what these tests are about
        builder.UseSetting("Auth:Cookie:Secure", "false");
        builder.UseSetting("Auth:RateLimits:Login:PermitLimit", "100000");
        builder.UseSetting("Auth:RateLimits:Refresh:PermitLimit", "100000");
        builder.UseSetting("Auth:RateLimits:PasswordReset:PermitLimit", "100000");

        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddTransient<IStartupFilter, LocalPortStartupFilter>();

            if (Time is not null)
            {
                services.AddSingleton(Time);
            }

            // No test goes out to the internet for exchange rates.
            services.AddHttpClient("exchange-rates").ConfigurePrimaryHttpMessageHandler(() => new FixedExchangeRates());

            ConfigureTestHost?.Invoke(services);

            if (OutboxDestination is { } outbox)
            {
                services.AddHttpClient(HttpOutboxTransport.ClientName).ConfigurePrimaryHttpMessageHandler(outbox);
            }

            if (IdentityDestination is { } identity)
            {
                services.AddHttpClient(IdentityClients.Name).ConfigurePrimaryHttpMessageHandler(identity);
            }
        });
    }
}

/// <summary>Stands in for the public rate service: one dirham buys 0.25 of the currency <c>USD</c>, so a dollar is worth 4 AED.</summary>
internal sealed class FixedExchangeRates : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"result":"success","time_last_update_unix":1700000000,"rates":{"AED":1,"USD":0.25}}""",
                System.Text.Encoding.UTF8,
                "application/json"),
        });
}

/// <summary>The name of the HTTP client every service uses to reach Identity.</summary>
internal static class IdentityClients
{
    public const string Name = "identity-internal";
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
