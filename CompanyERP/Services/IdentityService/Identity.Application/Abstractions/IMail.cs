namespace CompanyERP.Identity.Application.Abstractions;

/// <summary>Encrypts the mail secrets for the database, and reads them back.</summary>
public interface IMailSecretProtector
{
    string Protect(string secret);

    /// <summary>Null when it cannot be read any more (the server's encryption keys were lost): the secret has to be entered again.</summary>
    string? Unprotect(string protectedSecret);
}

/// <summary>Everything needed to send one email, secrets in the clear. It lives only as long as the send.</summary>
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
    string? ClientSecret)
{
    public override string ToString() => $"{nameof(MailRoute)} ({Method})";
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
