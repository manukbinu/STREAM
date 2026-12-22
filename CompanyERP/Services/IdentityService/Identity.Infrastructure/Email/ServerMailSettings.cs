using CompanyERP.Identity.Application.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>What the server's configuration file (<see cref="EmailOptions"/>) says about mail, for what is sent as a person and what the organization sends to its suppliers.</summary>
internal sealed class ServerMailSettings(IOptions<EmailOptions> options, IHostEnvironment environment) : IServerMailSettings
{
    public ServerMailServer? Server =>
        string.IsNullOrWhiteSpace(options.Value.Host) ? null : new ServerMailServer(options.Value.Host.Trim(), options.Value.Port, options.Value.EnableSsl);

    public string? PickupFolder =>
        !string.IsNullOrWhiteSpace(options.Value.PickupDirectory) && !environment.IsProduction()
            ? Path.GetFullPath(options.Value.PickupDirectory, environment.ContentRootPath)
            : null;

    public MailRoute? Organization =>
        options.Value.ServerRoute()
        ?? (PickupFolder is { } folder
            ? new MailRoute(MailRoute.PickupMethod, options.Value.Sender ?? DevelopmentAddress, options.Value.FromName, folder, Port: 0, UseTls: false, Username: null, Password: null, TenantId: null, ClientId: null, ClientSecret: null)
            : null);

    /// <summary>Who a message that is only written into a folder says it is from, when the file names nobody. The name is reserved, so it is nobody's address.</summary>
    private const string DevelopmentAddress = "purchasing@company.example";
}
