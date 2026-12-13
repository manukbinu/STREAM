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
    bool KeepCopy = false)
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
/// What the server's own configuration file says about mail, for the places that send as a person: the system's mail server when the organization has not set one up on the Mail Configuration
/// screen, and the folder a developer's machine writes messages into.
/// </summary>
public interface IServerMailSettings
{
    ServerMailServer? Server { get; }

    /// <summary>The folder, as a full path, when this is not a production server and the file names one; otherwise null.</summary>
    string? PickupFolder { get; }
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
