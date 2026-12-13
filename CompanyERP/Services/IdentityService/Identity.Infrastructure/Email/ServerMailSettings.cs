using CompanyERP.Identity.Application.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>What the server's configuration file (<see cref="EmailOptions"/>) says about mail, for what is sent as a person.</summary>
internal sealed class ServerMailSettings(IOptions<EmailOptions> options, IHostEnvironment environment) : IServerMailSettings
{
    public ServerMailServer? Server =>
        string.IsNullOrWhiteSpace(options.Value.Host) ? null : new ServerMailServer(options.Value.Host.Trim(), options.Value.Port, options.Value.EnableSsl);

    public string? PickupFolder =>
        !string.IsNullOrWhiteSpace(options.Value.PickupDirectory) && !environment.IsProduction()
            ? Path.GetFullPath(options.Value.PickupDirectory, environment.ContentRootPath)
            : null;
}
