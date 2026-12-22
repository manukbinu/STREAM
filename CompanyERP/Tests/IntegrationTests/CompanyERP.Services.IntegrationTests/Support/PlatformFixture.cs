using CompanyERP.TestSupport;
using CompanyERP.Identity.Application.Abstractions;
using System.Diagnostics;
using System.Globalization;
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
        MediaFolder = Path.Combine(Path.GetTempPath(), $"erp-test-media-{Guid.NewGuid():N}");

        Identity = new ServiceFactory<IdentityApi>
        {
            OutboxDestination = AuditDestination,

            // No allowance for a duplicate refresh request here, so replaying a used token is theft at once and a test need not wait ten
            // seconds to see it. The allowance itself is tested with a controllable clock, in AuthenticationLifecycleTests.
            Settings = new Dictionary<string, string> { ["Auth:RefreshReuseLeeway"] = "00:00:00" },
            ConfigureTestHost = services =>
            {
                services.AddSingleton<IEmailTransport>(Email);
                services.AddSingleton<IMailDelivery>(Delivery);
                services.AddSingleton<IMailboxReader>(Mailbox);
            },
        };

        OrgEvents = new OrgEventsDestination(() => Identity.Server.CreateHandler());

        Administration = new ServiceFactory<AdministrationApi>
        {
            OutboxDestination = AdministrationOutbox,
            IdentityDestination = IdentityDestination,

            // Administration also tells Identity about every change of a company or branch: the key it presents is Identity's internal one. The images people upload go to a folder
            // of this run alone, outside the repository, which is removed with the platform.
            Settings = new Dictionary<string, string>
            {
                ["Outbox:Destinations:identity:ApiKey"] = ServiceFactory<IdentityApi>.InternalKey,
                ["Media:StoragePath"] = MediaFolder,
                ["Files:StoragePath"] = FilesFolder,

                // A small limit, so that a list that is too long to print can be made in a test without making thousands of rows.
                ["Exports:MaxRows"] = "100",

                // The worker that has the AI reader read a file looks for one a second, so that a test need not wait.
                ["RfqAi:PollSeconds"] = "1",

                // The worker that reads what suppliers answer rests for the whole run: a test has the mailbox read when it is ready for it, as a person does with Check now.
                ["SupplierReplies:PollSeconds"] = "86400",
            },
            ConfigureTestHost = services =>
            {
                services.AddControllers().AddApplicationPart(typeof(AuthorizationProbeController).Assembly);
                People.Install(services);
                services.AddSingleton<CompanyERP.Administration.Application.Abstractions.IAiRfqReader>(AiReader);
            },
        };

        // The people of the tests (see AdministrationPeople) can open the Audit service too: the activity log is read as a person with a scope.
        Audit = new ServiceFactory<AuditApi> { IdentityDestination = IdentityDestination, ConfigureTestHost = People.Install };
    }

    /// <summary>Where the Administration service of this run keeps the images people upload: a folder of its own under the system's temporary folder, gone when the platform is.</summary>
    public string MediaFolder { get; }

    /// <summary>Where the private files of this run are kept: beside the images, and gone with them.</summary>
    public string FilesFolder => MediaFolder + "-files";

    /// <summary>What Identity would have emailed.</summary>
    public CapturedEmail Email { get; } = new();

    /// <summary>The AI service of the RFQ import, which is nowhere and not set up until a test says so.</summary>
    public FakeAiReader AiReader { get; } = new();

    /// <summary>What Identity would have handed to a mail service when sending as a person (an enquiry to a supplier, a test email from their own settings).</summary>
    public CapturedDelivery Delivery { get; } = new();

    /// <summary>The organization's mailbox, where suppliers answer. It is empty until a test puts mails into it.</summary>
    public FakeMailbox Mailbox { get; } = new();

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
        // What is cleared below may be a table a new migration has just added: the databases are brought up to date first.
        await TestDatabases.EnsureMigratedAsync();
        await OutboxResidue.ClearParkedAndMalformedAsync();
        await OutboxResidue.ClearFutureDatedAsync();
        await AdministrationResidue.ClearAsync();

        Gateway = CreateGateway();

        // The three hosts have only just started. A service that depends on Identity says it is not ready until it has heard Identity's change feed once (it will not guess who may do
        // what), and that first poll is a fraction of a second after the start: the first test of a run, if it asks for readiness at once, used to meet a 503. Waiting here, for a
        // bounded time, is what keeps a test from being the one that is asked.
        await WaitUntilReadyAsync(Administration, internalPort: 7202);
        await WaitUntilReadyAsync(Audit, internalPort: 7203);
    }

    /// <summary>Waits, for at most twenty seconds, until the service answers its readiness probe on its internal port. A service that is still not ready after that is left for the tests to report.</summary>
    private static async Task WaitUntilReadyAsync<TMarker>(ServiceFactory<TMarker> service, int internalPort)
        where TMarker : class
    {
        using var client = service.CreateClient();
        var clock = Stopwatch.StartNew();

        while (clock.Elapsed < TimeSpan.FromSeconds(20))
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/health/ready");
            request.Headers.Add(LocalPortStartupFilter.HeaderName, internalPort.ToString(CultureInfo.InvariantCulture));
            using var response = await client.SendAsync(request, Ct);

            if (response.StatusCode == HttpStatusCode.OK)
            {
                return;
            }

            await Task.Delay(50, Ct);
        }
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

        foreach (var folder in new[] { MediaFolder, FilesFolder })
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
