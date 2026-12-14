using System.Net;
using System.Net.Sockets;
using CompanyERP.Identity.Application.Abstractions;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>
/// Whether an address belongs to the public internet. A mail server a person names is only connected to if it does: the server must not be made to knock on doors inside the network it runs in
/// (this machine, a private network, the address a cloud host keeps its secrets at). Judged from the address alone, with no network.
/// </summary>
public static class PublicAddress
{
    public static bool IsPublic(IPAddress address)
    {
        // ::ffff:10.0.0.1 is 10.0.0.1 however it is written.
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsPublicV4(address.GetAddressBytes()),
            AddressFamily.InterNetworkV6 => IsPublicV6(address.GetAddressBytes()),
            _ => false,
        };
    }

    private static bool IsPublicV4(byte[] a) => !(
        a[0] == 0                                                 // "this network"
        || a[0] == 10                                             // private
        || a[0] == 127                                            // loopback
        || (a[0] == 100 && a[1] is >= 64 and <= 127)              // shared address space (carrier-grade NAT)
        || (a[0] == 169 && a[1] == 254)                           // link-local: where a cloud host keeps its metadata
        || (a[0] == 172 && a[1] is >= 16 and <= 31)               // private
        || (a[0] == 192 && a[1] == 0 && a[2] is 0 or 2)           // protocol assignments, documentation
        || (a[0] == 192 && a[1] == 88 && a[2] == 99)              // 6to4 relays
        || (a[0] == 192 && a[1] == 168)                           // private
        || (a[0] == 198 && a[1] is 18 or 19)                      // benchmarking
        || (a[0] == 198 && a[1] == 51 && a[2] == 100)             // documentation
        || (a[0] == 203 && a[1] == 0 && a[2] == 113)              // documentation
        || a[0] >= 224);                                          // multicast, reserved, broadcast

    private static bool IsPublicV6(byte[] a)
    {
        // Only global unicast (2000::/3) is public: that leaves out loopback, unspecified, unique-local, link-local, site-local, multicast and the mapped and translated ranges.
        if ((a[0] & 0xE0) != 0x20)
        {
            return false;
        }

        // 6to4 carries an IPv4 address in it: it is public only if that one is.
        if (a[0] == 0x20 && a[1] == 0x02)
        {
            return IsPublicV4([a[2], a[3], a[4], a[5]]);
        }

        return !(
            (a[0] == 0x20 && a[1] == 0x01 && a[2] <= 0x01)                       // 2001::/23: protocol assignments, Teredo
            || (a[0] == 0x20 && a[1] == 0x01 && a[2] == 0x0d && a[3] == 0xb8)    // 2001:db8::/32: documentation
            || (a[0] == 0x3f && a[1] == 0xff && (a[2] & 0xF0) == 0));            // 3fff::/20: documentation
    }
}

/// <summary>
/// What a person may name as their own mail server, judged without touching the network (docs/adr/0054). It is a first line, so that a refusal is said beside the field: the name they typed
/// is looked up and its addresses judged again where the connection is made, which is what decides.
/// </summary>
public static class OwnMailServerRules
{
    /// <summary>The ports mail servers take mail from a person on: 587 (with STARTTLS), 25 (the old one) and 2525 (what providers offer where the others are blocked).</summary>
    public static readonly IReadOnlyList<int> DefaultPorts = [25, 587, 2525];

    public const string HostNotPublic = "That is not a mail server on the public internet, so it cannot be used. Use your mail provider's server, such as smtp.gmail.com.";

    private static readonly string[] LocalSuffixes = [".local", ".localhost", ".internal", ".lan", ".intranet", ".corp", ".home", ".private", ".home.arpa"];

    /// <summary>Null when the name may be connected to; otherwise what is wrong with it, in words to act on.</summary>
    public static string? HostProblem(string? host, IOwnMailServerPolicy policy)
    {
        var name = host?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return "Enter the mail server.";
        }

        if (name.Length > 253 || Uri.CheckHostName(name) == UriHostNameType.Unknown)
        {
            return "Enter a server name, such as smtp.gmail.com.";
        }

        // Numbers in any of the ways a resolver reads them ("127.1", "2130706433") are an address, and are judged as one.
        if (IPAddress.TryParse(name, out var address))
        {
            return policy.AllowLocal || PublicAddress.IsPublic(address) ? null : HostNotPublic;
        }

        if (policy.AllowLocal)
        {
            return null;
        }

        var bare = name.TrimEnd('.');
        return !bare.Contains('.', StringComparison.Ordinal)
            || bare.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || LocalSuffixes.Any(suffix => bare.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            ? HostNotPublic
            : null;
    }

    public static string? PortProblem(int port, IOwnMailServerPolicy policy)
    {
        if (port is < 1 or > 65535)
        {
            return "The port is a number from 1 to 65535.";
        }

        return policy.AllowLocal || policy.Ports.Contains(port)
            ? null
            : $"Mail servers take mail from a person on port {string.Join(", ", policy.Ports)}. Use one of them (usually {policy.Ports.Where(candidate => candidate == 587).DefaultIfEmpty(policy.Ports[0]).First()}).";
    }

    /// <summary>A password and a person's mail cross the internet to their server: the connection has to be secure.</summary>
    public static string? SecurityProblem(bool useTls, IOwnMailServerPolicy policy) =>
        useTls || policy.AllowLocal ? null : "A mail server of your own must use a secure connection.";
}
