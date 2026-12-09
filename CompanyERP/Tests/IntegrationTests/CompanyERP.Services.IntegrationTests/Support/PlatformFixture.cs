namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// The whole backend in one process: Identity, Administration and Audit as real hosts, plus a gateway whose proxy and health
/// probes reach them. Public ports are 7101 to 7103 and internal ports 7201 to 7203, exactly as in the default configuration.
/// </summary>
public sealed class PlatformFixture : IAsyncLifetime
{
    public ServiceFactory<IdentityApi> Identity { get; } = new();

    public ServiceFactory<AdministrationApi> Administration { get; } = new();

    public ServiceFactory<AuditApi> Audit { get; } = new();

    public GatewayFactory Gateway { get; private set; } = null!;

    public ValueTask InitializeAsync()
    {
        Gateway = CreateGateway();
        return ValueTask.CompletedTask;
    }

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
