using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Mail;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>
/// How email leaves, under <c>Email</c>. With a <see cref="Host"/> it is sent by SMTP (the user name and password are secrets: user-secrets or
/// environment variables). Without one, a developer's machine writes each message to <see cref="PickupDirectory"/>; with neither, nothing can be sent
/// and the log says so.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string? Host { get; set; }

    /// <summary>587 with STARTTLS is what mail providers offer for applications.</summary>
    public int Port { get; set; } = 587;

    public bool EnableSsl { get; set; } = true;

    public string? Username { get; set; }

    public string? Password { get; set; }

    public string? FromAddress { get; set; }

    public string FromName { get; set; } = "Company ERP";

    /// <summary>A folder to write messages into instead of sending them. For development: a reset link in a file is as good as the account.</summary>
    public string? PickupDirectory { get; set; }

    /// <summary>What a person may name as a mail server of their own (docs/adr/0054).</summary>
    public OwnServerOptions OwnServer { get; set; } = new();

    /// <summary>Who a message is from: the address the file gives, else the account it signs in with. One that is left empty, as the committed file has it, is one that is not given.</summary>
    internal string? Sender => new[] { FromAddress, Username }.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))?.Trim();

    /// <summary>The way to the mail server the file names, with the account it gives; null when it names none.</summary>
    internal MailRoute? ServerRoute() => string.IsNullOrWhiteSpace(Host)
        ? null
        : new MailRoute(
            MailMethods.Smtp,
            Sender ?? string.Empty,
            FromName,
            Host.Trim(),
            Port,
            EnableSsl,
            Username,
            Password,
            TenantId: null,
            ClientId: null,
            ClientSecret: null);
}
