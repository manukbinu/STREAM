namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>Lets a test make the Audit service "unreachable" for the services' outboxes, and bring it back.</summary>
public sealed class OutageSwitch
{
    private volatile bool _down;

    public bool Down
    {
        get => _down;
        set => _down = value;
    }
}

/// <summary>Behaves like a refused connection while the switch is down; otherwise passes the request on.</summary>
internal sealed class SwitchedHandler(OutageSwitch outage) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        outage.Down
            ? throw new HttpRequestException("Connection refused (simulated outage).")
            : base.SendAsync(request, cancellationToken);
}
