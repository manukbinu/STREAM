using CompanyERP.Common.Application.Persistence;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Infrastructure.DependencyInjection;

public static class PersistenceRegistration
{
    /// <summary>
    /// Registers a service's DbContext with the platform's conventions: PostgreSQL with snake_case names, the save interceptor
    /// (audit stamping, write guard, activity capture), the organizational context, the unit of work, the activity recorder, and a
    /// database health check. The connection string is read when the first context is created, so it can be supplied late
    /// (user-secrets, environment variables) and a missing one fails the host at startup with a clear message.
    /// </summary>
    /// <param name="serviceName">A value from <c>ServiceNames</c>; stamped on every activity event.</param>
    /// <param name="schema">The schema that holds the context's tables; the migration history table lives there too.</param>
    /// <param name="connectionString">Resolves the connection string (this is the only place it is read).</param>
    public static IServiceCollection AddErpPersistence<TContext>(
        this IServiceCollection services,
        string serviceName,
        string schema,
        Func<IServiceProvider, string> connectionString)
        where TContext : ErpDbContext
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new PersistenceSettings(serviceName));
        services.TryAddScoped<OrgContext>();
        services.TryAddScoped<IOrgContext>(provider => provider.GetRequiredService<OrgContext>());
        services.TryAddScoped<ICurrentUser, NullCurrentUser>();
        services.TryAddScoped<IRequestInfo, NullRequestInfo>();
        services.TryAddScoped<ErpSaveChangesInterceptor>();
        services.TryAddScoped<IActivityRecorder, ActivityRecorder<TContext>>();
        services.TryAddScoped<IFinancialPeriodLookup, EfFinancialPeriodLookup<TContext>>();
        services.TryAddScoped<IUnitOfWork>(provider => provider.GetRequiredService<TContext>());

        services.AddDbContext<TContext>((provider, builder) => builder
            .UseNpgsql(
                connectionString(provider),
                npgsql => npgsql.MigrationsHistoryTable(PersistenceConstants.MigrationsHistoryTable, schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(provider.GetRequiredService<ErpSaveChangesInterceptor>()));

        services.AddSingleton<IHostedService>(provider => new ConnectionStringCheck(() => connectionString(provider)));
        services.AddHealthChecks().AddDbContextCheck<TContext>("database", tags: [HealthTags.Ready]);

        return services;
    }

    /// <summary>Same, reading <c>ConnectionStrings:{name}</c> from configuration.</summary>
    public static IServiceCollection AddErpPersistence<TContext>(
        this IServiceCollection services,
        string serviceName,
        string schema,
        string connectionStringName)
        where TContext : ErpDbContext =>
        services.AddErpPersistence<TContext>(serviceName, schema, provider =>
            provider.GetRequiredService<IConfiguration>().GetConnectionString(connectionStringName) is { Length: > 0 } value
                ? value
                : throw new InvalidOperationException(
                    $"The connection string 'ConnectionStrings:{connectionStringName}' is not configured. In Development run scripts/db/setup-local.sh; elsewhere set the environment variable ConnectionStrings__{connectionStringName}."));

    /// <summary>
    /// Adds the outbox dispatcher for this context: it delivers queued events to their destinations in the background, exposes the
    /// backlog in the readiness probe, and purges delivered messages. Requires the destinations under <c>Outbox:Destinations</c>
    /// unless <c>Outbox:Enabled</c> is false.
    /// </summary>
    public static IServiceCollection AddErpOutbox<TContext>(this IServiceCollection services, IConfiguration configuration)
        where TContext : ErpDbContext
    {
        services.AddOptions<OutboxOptions>()
            .Bind(configuration.GetSection(OutboxOptions.SectionName))
            .Validate(ValidDestinations, $"Outbox:Destinations:{OutboxDestinations.Audit}:BaseUrl must be an absolute URL and ApiKey at least {OutboxDestinationOptions.MinimumApiKeyLength} characters. In Development run scripts/db/setup-local.sh; elsewhere use environment variables. Set Outbox:Enabled=false to run without a dispatcher.")
            .ValidateOnStart();

        services.AddHttpClient(HttpOutboxTransport.ClientName);
        services.TryAddSingleton<IOutboxTransport, HttpOutboxTransport>();
        services.AddSingleton<OutboxDispatcher<TContext>>();
        services.AddSingleton<IOutboxMaintenance>(provider => provider.GetRequiredService<OutboxDispatcher<TContext>>());
        services.AddSingleton<OutboxStatusReporter<TContext>>();
        services.AddHostedService<OutboxDispatcherService<TContext>>();
        services.AddHealthChecks().AddCheck<OutboxHealthCheck<TContext>>("outbox", tags: [HealthTags.Ready]);

        return services;
    }

    private static bool ValidDestinations(OutboxOptions options)
    {
        if (!options.Enabled)
        {
            return true;
        }

        // The audit destination is required (every service raises activity events); any other destination a service names must be just as valid,
        // so a missing key for it stops the host at startup instead of leaving its events waiting for ever.
        return options.Destinations.ContainsKey(OutboxDestinations.Audit)
            && options.Destinations.Values.All(destination =>
                Uri.TryCreate(destination.BaseUrl, UriKind.Absolute, out _)
                && destination.ApiKey is { Length: >= OutboxDestinationOptions.MinimumApiKeyLength });
    }

    /// <summary>Resolves the connection string once at startup so a missing one stops the host instead of failing on the first query.</summary>
    private sealed class ConnectionStringCheck(Func<string> resolve) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            _ = resolve();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
