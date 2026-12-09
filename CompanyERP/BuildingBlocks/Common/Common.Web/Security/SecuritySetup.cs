using CompanyERP.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Web.Security;

public static class SecuritySetup
{
    /// <summary>
    /// Security for a service that is not Identity: access tokens are checked against the keys Identity publishes, and permissions come from
    /// Identity's security snapshots, cached here and kept fresh by its change feed. The service refuses requests it cannot check.
    /// Needs <c>Identity:InternalApiKey</c> (a secret).
    /// </summary>
    public static IServiceCollection AddErpRemoteSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        AddCore(services, configuration);

        services.AddOptions<IdentityClientOptions>()
            .Bind(configuration.GetSection(IdentityClientOptions.SectionName))
            .Validate(
                options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out _) && options.InternalApiKey is { Length: >= 32 },
                "Identity:BaseUrl must be an absolute URL and Identity:InternalApiKey at least 32 characters. In Development run scripts/db/setup-local.sh; elsewhere use environment variables.")
            .ValidateOnStart();

        services.AddTransient<InternalKeyHandler>();
        services.AddHttpClient(RemoteSecuritySnapshotSource.ClientName, (provider, client) =>
            {
                var identity = provider.GetRequiredService<IOptions<IdentityClientOptions>>().Value;
                client.BaseAddress = new Uri(identity.BaseUrl);
                client.Timeout = identity.RequestTimeout;
            })
            .AddHttpMessageHandler<InternalKeyHandler>();

        services.AddSingleton<RemoteSecuritySnapshotSource>();
        services.AddSingleton<ISecuritySnapshotSource>(provider => provider.GetRequiredService<RemoteSecuritySnapshotSource>());
        services.AddHostedService<SecurityChangePoller>();
        services.AddHealthChecks().AddCheck<SecurityHealthCheck>("security", tags: [HealthTags.Ready]);

        return services;
    }

    /// <summary>
    /// Security for Identity itself: it checks tokens against its own keys and computes snapshots from its own database, with no network call.
    /// The caller registers <see cref="ITokenVerificationKeys"/> and <see cref="ISecuritySnapshotSource"/>.
    /// </summary>
    public static IServiceCollection AddErpLocalSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        AddCore(services, configuration);
        services.TryAddScoped<IdentityClientOptionsMarker>();
        return services;
    }

    private static void AddCore(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.SectionName));
        services.AddOptions<IdentityClientOptions>().Bind(configuration.GetSection(IdentityClientOptions.SectionName));
        services.AddErpAuthentication();
        services.AddErpAuthorization();
    }

    /// <summary>Present only so that the local registration is distinguishable in tests.</summary>
    internal sealed class IdentityClientOptionsMarker;
}
