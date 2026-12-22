namespace CompanyERP.Identity.Application.Abstractions;

/// <summary>Encrypts the mail secrets for the database, and reads them back.</summary>
public interface IMailSecretProtector
{
    string Protect(string secret);

    /// <summary>Null when it cannot be read any more (the server's encryption keys were lost): the secret has to be entered again.</summary>
    string? Unprotect(string protectedSecret);
}

/// <summary>Everything needed to send one email, secrets in the clear. It lives only as long as the send.</summary>
/// <param name="KeepCopy">
/// For what a person sends as themselves: they keep a copy. Microsoft 365 files it in their Sent Items; SMTP files nothing, so the person is sent a blind copy.
/// </param>
/// <param name="ChosenByPerson">
/// The mail server was named by the person who sends, not by the organization (docs/adr/0054). Such a name is not trusted: it is judged again where the connection is made, and the server
/// is not connected to unless it is on the public internet.
/// </param>
public sealed record MailRoute(
    string Method,
    string SenderAddress,
    string SenderName,
    string? Host,
    int Port,
    bool UseTls,
    string? Username,
    string? Password,
    string? TenantId,
    string? ClientId,
    string? ClientSecret,
    bool KeepCopy = false,
    bool ChosenByPerson = false)
{
    /// <summary>
    /// Not a way mail leaves: on a machine that is not a production server and has no mail server, a message is written into a folder (<see cref="Host"/>, with its files beside it) so that it can be read.
    /// </summary>
    public const string PickupMethod = "pickup";

    public override string ToString() => $"{nameof(MailRoute)} ({Method})";
}

/// <summary>What the server's own configuration file names as the mail server.</summary>
public sealed record ServerMailServer(string Host, int Port, bool UseTls);

/// <summary>
/// What a person may name as their own mail server (docs/adr/0054). The server connects to whatever they name, so what they may name is kept to what a mail server is: a name on the public
/// internet and a port that mail is submitted on. Both are relaxed only on a developer's machine, so that a test mail server on the same machine can be used.
/// </summary>
public interface IOwnMailServerPolicy
{
    /// <summary>The ports a person may name: those mail servers take mail from a person on.</summary>
    IReadOnlyList<int> Ports { get; }

    /// <summary>
    /// A server on this machine or in a private network may be named, on any port, and the connection need not be secure. For a developer's machine only: never on a server that is used.
    /// </summary>
    bool AllowLocal { get; }
}

/// <summary>
/// What the server's own configuration file says about mail, for the places that send as a person: the system's mail server when the organization has not set one up on the Mail Configuration
/// screen, and the folder a developer's machine writes messages into.
/// </summary>
public interface IServerMailSettings
{
    ServerMailServer? Server { get; }

    /// <summary>The folder, as a full path, when this is not a production server and the file names one; otherwise null.</summary>
    string? PickupFolder { get; }

    /// <summary>
    /// How the organization itself sends when nothing is turned on on the Mail Configuration screen: the mail server the file names, with the account the file gives it, or the folder; null when the file says
    /// neither.
    /// </summary>
    MailRoute? Organization { get; }
}

/// <summary>Sends one email by a given route. Throws <see cref="MailDeliveryException"/> when the mail service refuses or cannot be reached.</summary>
public interface IMailDelivery
{
    Task DeliverAsync(MailRoute route, EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>Sending failed. The message is safe to show to an administrator: it holds no secret.</summary>
public sealed class MailDeliveryException : Exception
{
    public MailDeliveryException()
    {
    }

    public MailDeliveryException(string message)
        : base(message)
    {
    }

    public MailDeliveryException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
