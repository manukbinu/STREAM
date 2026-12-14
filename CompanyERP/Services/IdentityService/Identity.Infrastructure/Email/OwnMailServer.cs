using System.Net;
using System.Net.Sockets;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Mail;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>
/// What a person may name as their own mail server (<c>Email:OwnServer</c>, docs/adr/0054). Left alone, it is what a mail server is: a name on the public internet and one of the ports that mail is
/// submitted on. <see cref="AllowLocal"/> is for a developer's machine that tests with a mail server of its own, and has no effect on a production server whatever the file says.
/// </summary>
public sealed class OwnServerOptions
{
    /// <summary>A server on this machine or in a private network may be named, on any port, without a secure connection.</summary>
    public bool AllowLocal { get; set; }

    /// <summary>The ports a person may name. Left out: 25, 587 and 2525.</summary>
    public int[]? Ports { get; set; }
}

internal sealed class OwnMailServerPolicy(IOptions<EmailOptions> options, IHostEnvironment environment) : IOwnMailServerPolicy
{
    public IReadOnlyList<int> Ports => options.Value.OwnServer.Ports is { Length: > 0 } ports ? ports : OwnMailServerRules.DefaultPorts;

    public bool AllowLocal => options.Value.OwnServer.AllowLocal && !environment.IsProduction();
}

/// <summary>
/// Looks at the mail server a person named just before it is connected to. The name is looked up here, and the server is connected to only if every address it has is one of the public internet's:
/// otherwise this server could be made to knock on doors inside the network it runs in. The same rules that judged the name when it was saved judge it again, because a saved name is only a name.
/// The name is looked up again by the connection itself, so a name whose answer changes between the two is not caught: what it could then reach is limited to the ports mail is submitted on.
/// </summary>
internal sealed class OwnMailServerGuard(IOwnMailServerPolicy policy, Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null)
{
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve = resolve ?? ((name, cancellationToken) => Dns.GetHostAddressesAsync(name, cancellationToken));

    public async Task EnsureAsync(string? host, int port, CancellationToken cancellationToken)
    {
        if (OwnMailServerRules.HostProblem(host, policy) is { } hostProblem)
        {
            throw new MailDeliveryException(hostProblem);
        }

        if (OwnMailServerRules.PortProblem(port, policy) is { } portProblem)
        {
            throw new MailDeliveryException(portProblem);
        }

        if (policy.AllowLocal)
        {
            return;
        }

        var name = host!.Trim();
        IPAddress[] addresses;
        try
        {
            addresses = IPAddress.TryParse(name, out var literal) ? [literal] : await _resolve(name, cancellationToken);
        }
        catch (SocketException)
        {
            throw new MailDeliveryException("The name of your mail server could not be found. Check that it is spelled right.");
        }

        if (addresses.Length == 0)
        {
            throw new MailDeliveryException("The name of your mail server could not be found. Check that it is spelled right.");
        }

        if (addresses.Any(address => !PublicAddress.IsPublic(address)))
        {
            throw new MailDeliveryException("The name of your mail server points to a machine that is not on the public internet, so it was not connected to.");
        }
    }
}
