using CompanyERP.Common.Infrastructure.DependencyInjection;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Infrastructure.Email;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Identity.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CompanyERP.Identity.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Identity's persistence: its DbContext (connection string <c>ConnectionStrings:Identity</c>), the outbox dispatcher that
    /// delivers its activity events, and the database and outbox health checks.
    /// </summary>
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddErpPersistence<IdentityDbContext>(ServiceNames.Identity, DatabaseSchemas.Identity, "Identity");
        services.AddScoped<IIdentityDb>(provider => provider.GetRequiredService<IdentityDbContext>());
        services.AddErpOutbox<IdentityDbContext>(configuration);

        services.AddSingleton(configuration.GetSection(AuthSettings.SectionName).Get<AuthSettings>() ?? new AuthSettings());
        services.AddSingleton<IPasswordService, PasswordService>();

        services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.SectionName));
        services.AddSingleton<IEmailTransport, EmailTransport>();
        services.AddSingleton<IOwnMailServerPolicy, OwnMailServerPolicy>();
        services.AddSingleton<OwnMailServerGuard>(provider => new OwnMailServerGuard(provider.GetRequiredService<IOwnMailServerPolicy>()));
        services.AddSingleton<IMailDelivery, MailDelivery>();
        services.AddSingleton<IServerMailSettings, ServerMailSettings>();
        services.AddSingleton<IMailboxReader, GraphMailboxReader>();
        services.AddHttpClient(MicrosoftGraph.HttpClientName);

        // The keys that encrypt the saved mail password. By default they are kept in the profile of the account the service runs as; a server names a folder.
        var protection = services.AddDataProtection().SetApplicationName("CompanyERP.Identity");
        if (configuration["DataProtection:KeysPath"] is { Length: > 0 } keys)
        {
            protection.PersistKeysToFileSystem(new DirectoryInfo(keys));
        }

        services.AddSingleton<IMailSecretProtector, MailSecretProtector>();
        services.AddSingleton<EmailDispatcher>();
        services.AddSingleton<IEmailSender>(provider => provider.GetRequiredService<EmailDispatcher>());
        services.AddHostedService(provider => provider.GetRequiredService<EmailDispatcher>());

        services.AddOptions<JwtSigningOptions>().Bind(configuration.GetSection(JwtSigningOptions.SectionName));
        services.AddSingleton<JwtKeyRing>();
        services.AddSingleton<IJwksProvider>(provider => provider.GetRequiredService<JwtKeyRing>());
        services.AddSingleton<IAccessTokenIssuer, AccessTokenIssuer>();
        services.AddSingleton<IHostedService, SigningKeyCheck>();

        services.AddScoped<IAuthzChangeFeed, AuthzChangeFeed>();
        services.AddOptions<MaintenanceOptions>().Bind(configuration.GetSection(MaintenanceOptions.SectionName));
        services.AddHostedService<IdentityMaintenanceService>();

        return services;
    }

    /// <summary>Loads the signing keys at startup, so a missing or malformed key stops the host with a clear message instead of failing the first login.</summary>
    private sealed class SigningKeyCheck(JwtKeyRing keys) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            _ = keys.PublicKeys;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
