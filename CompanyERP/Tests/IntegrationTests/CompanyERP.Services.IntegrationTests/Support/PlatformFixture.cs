using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// The whole backend in one process: Identity, Administration and Audit as real hosts on the real test databases, a gateway whose
/// proxy and health probes reach them, and the services' outboxes wired to the Audit service's internal endpoint, and the other services
/// wired to Identity for its keys, snapshots and change feed. Public ports are 7101 to 7103 and internal ports 7201 to 7203, exactly as
/// in the default configuration.
/// </summary>
public sealed class PlatformFixture : IAsyncLifetime
{
    public PlatformFixture()
    {
        Identity = new ServiceFactory<IdentityApi>
        {
            OutboxDestination = AuditDestination,

            // No allowance for a duplicate refresh request here, so replaying a used token is theft at once and a test need not wait ten
            // seconds to see it. The allowance itself is tested with a controllable clock, in AuthenticationLifecycleTests.
            Settings = new Dictionary<string, string> { ["Auth:RefreshReuseLeeway"] = "00:00:00" },
        };

        OrgEvents = new OrgEventsDestination(() => Identity.Server.CreateHandler());

        Administration = new ServiceFactory<AdministrationApi>
        {
            OutboxDestination = AdministrationOutbox,
            IdentityDestination = IdentityDestination,

            // Administration also tells Identity about every change of a company or branch: the key it presents is Identity's internal one.
            Settings = new Dictionary<string, string> { ["Outbox:Destinations:identity:ApiKey"] = ServiceFactory<IdentityApi>.InternalKey },
            ConfigureTestHost = services =>
            {
                services.AddControllers().AddApplicationPart(typeof(AuthorizationProbeController).Assembly);
                People.Install(services);
            },
        };

        // The people of the tests (see AdministrationPeople) can open the Audit service too: the activity log is read as a person with a scope.
        Audit = new ServiceFactory<AuditApi> { IdentityDestination = IdentityDestination, ConfigureTestHost = People.Install };
    }

    /// <summary>The people who exist only in the tests of the Administration service, with the permissions and scope a test gives them.</summary>
    public AdministrationPeople People { get; } = new();

    /// <summary>Where Administration's outbox delivers the changes of companies and branches: a stand-in for Identity that records them, or the real Identity.</summary>
    public OrgEventsDestination OrgEvents { get; }

    /// <summary>Flip it to simulate the Audit service being down.</summary>
    public OutageSwitch AuditOutage { get; } = new();

    /// <summary>Flip it to simulate Identity being unreachable for the services that depend on it.</summary>
    public OutageSwitch IdentityOutage { get; } = new();

    public ServiceFactory<IdentityApi> Identity { get; }

    public ServiceFactory<AdministrationApi> Administration { get; }

    public ServiceFactory<AuditApi> Audit { get; }

    public GatewayFactory Gateway { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await OutboxResidue.ClearParkedAndMalformedAsync();
        await OutboxResidue.ClearFutureDatedAsync();
        await AdministrationResidue.ClearAsync();

        Gateway = CreateGateway();
    }

    /// <summary>
    /// Delivers everything due in the services' outboxes to the Audit service, so a test that counts what a dispatcher does is not counting
    /// what an earlier test left behind. (A dispatcher takes a batch at a time, and a batch is not guaranteed to reach a test's own events.)
    /// </summary>
    public async Task FlushOutboxesAsync()
    {
        var identity = ActivatorUtilities.CreateInstance<OutboxDispatcher<IdentityDbContext>>(Identity.Services);
        var administration = ActivatorUtilities.CreateInstance<OutboxDispatcher<AdministrationDbContext>>(Administration.Services);

        // A round delivers one batch per service, and the test databases keep what every earlier run made (a republish alone sends one event for each of
        // the companies and branches ever made there), so the number of rounds is only a limit against a loop that never ends.
        for (var round = 0; round < 5_000; round++)
        {
            var delivered = (await identity.DispatchOnceAsync(Ct)).Delivered + (await administration.DispatchOnceAsync(Ct)).Delivered;
            if (delivered == 0)
            {
                return;
            }
        }
    }

    private SwitchedHandler AuditDestination() => new(AuditOutage)
    {
        InnerHandler = new InProcessRoutingHandler(new Dictionary<int, HttpMessageHandler> { [7203] = Audit.Server.CreateHandler() }),
    };

    /// <summary>
    /// Administration has two destinations: the Audit service, which the Audit switch takes away, and Identity, which answers as <see cref="OrgEvents"/> says.
    /// Telling them apart is by the port of the address, as everywhere in the tests.
    /// </summary>
    private InProcessRoutingHandler AdministrationOutbox() => new(new Dictionary<int, HttpMessageHandler>
    {
        [7203] = new SwitchedHandler(AuditOutage) { InnerHandler = Audit.Server.CreateHandler() },
        [7201] = OrgEvents,
    });

    private SwitchedHandler IdentityDestination() => new(IdentityOutage)
    {
        InnerHandler = new InProcessRoutingHandler(new Dictionary<int, HttpMessageHandler> { [7201] = Identity.Server.CreateHandler() }),
    };

    /// <summary>A gateway wired to the running services, optionally leaving some services out to simulate them being down.</summary>
    public GatewayFactory CreateGateway(IReadOnlyDictionary<string, string>? settings = null, params string[] servicesDown)
    {
        var routes = new Dictionary<int, HttpMessageHandler>();

        Add("identity", 7101, 7201, Identity.Server.CreateHandler());
        Add("administration", 7102, 7202, Administration.Server.CreateHandler());
        Add("audit", 7103, 7203, Audit.Server.CreateHandler());

        return new GatewayFactory(routes, settings);

        void Add(string name, int publicPort, int internalPort, HttpMessageHandler handler)
        {
            if (servicesDown.Contains(name))
            {
                return;
            }

            routes[publicPort] = handler;
            routes[internalPort] = handler;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Gateway.DisposeAsync();
        await Identity.DisposeAsync();
        await Administration.DisposeAsync();
        await Audit.DisposeAsync();
    }
}
