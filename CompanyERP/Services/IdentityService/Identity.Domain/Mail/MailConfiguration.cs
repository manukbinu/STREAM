using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Identity.Domain.Mail;

/// <summary>The ways the system can send email.</summary>
public static class MailMethods
{
    public const string Smtp = "smtp";
    public const string Microsoft365 = "microsoft365";

    public static IReadOnlyList<string> All { get; } = [Smtp, Microsoft365];
}

/// <summary>What is to be kept, as one value. The secrets arrive already encrypted.</summary>
public sealed record MailSettings(
    bool IsEnabled,
    string Method,
    string? SenderAddress,
    string? SenderName,
    string? Host,
    int Port,
    bool UseTls,
    string? Username,
    string? ProtectedPassword,
    string? TenantId,
    string? ClientId,
    string? ProtectedClientSecret,
    string ResetSubject,
    string ResetBody);

/// <summary>
/// How the organization's automated email is sent, and what the password-reset message says. There is one row. The mail password and the client secret are
/// stored encrypted and never leave the server. Not audited column by column: a change is recorded as one activity that carries no secret.
/// </summary>
[NotAudited]
public sealed class MailConfiguration : AuditableEntity
{
    public const string SingletonKey = "default";

    private MailConfiguration()
    {
    }

    /// <summary>Always <see cref="SingletonKey"/>; unique, so there can be only one row.</summary>
    public string Key { get; private set; } = SingletonKey;

    /// <summary>Off: the server's own configuration file decides, as before this screen existed.</summary>
    public bool IsEnabled { get; private set; }

    public string Method { get; private set; } = MailMethods.Smtp;

    public string? SenderAddress { get; private set; }

    public string? SenderName { get; private set; }

    public string? Host { get; private set; }

    public int Port { get; private set; }

    public bool UseTls { get; private set; }

    public string? Username { get; private set; }

    [SensitiveData]
    public string? ProtectedPassword { get; private set; }

    public string? TenantId { get; private set; }

    public string? ClientId { get; private set; }

    [SensitiveData]
    public string? ProtectedClientSecret { get; private set; }

    public string ResetSubject { get; private set; } = string.Empty;

    public string ResetBody { get; private set; } = string.Empty;

    public static MailConfiguration Create(MailSettings settings)
    {
        var configuration = new MailConfiguration();
        configuration.Apply(settings);
        return configuration;
    }

    public void Apply(MailSettings settings)
    {
        IsEnabled = settings.IsEnabled;
        Method = settings.Method;
        SenderAddress = settings.SenderAddress;
        SenderName = settings.SenderName;
        Host = settings.Host;
        Port = settings.Port;
        UseTls = settings.UseTls;
        Username = settings.Username;
        ProtectedPassword = settings.ProtectedPassword;
        TenantId = settings.TenantId;
        ClientId = settings.ClientId;
        ProtectedClientSecret = settings.ProtectedClientSecret;
        ResetSubject = settings.ResetSubject;
        ResetBody = settings.ResetBody;
    }
}
