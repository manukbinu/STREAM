using CompanyERP.Common.Infrastructure.DependencyInjection;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Requests;
using CompanyERP.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CompanyERP.Persistence.Tests.Support;

[CollectionDefinition(Name)]
public sealed class PersistenceGroup : ICollectionFixture<PersistenceFixture>
{
    /// <summary>All tests that use the shared <c>infra_test</c> schema run one after another.</summary>
    public const string Name = "persistence";
}

/// <summary>
/// The platform's persistence stack (interceptor, conventions, outbox) wired exactly as a service wires it, over a test model in
/// the <c>infra_test</c> schema of <c>mainDB_test</c>, with a controllable clock, user and request.
/// </summary>
public sealed class PersistenceFixture : IAsyncLifetime
{
    public static readonly DateTimeOffset Start = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    public TestClock Time { get; } = new(Start);

    public TestUser User { get; } = new();

    public TestRequestInfo Request { get; } = new();

    public FakeOutboxTransport Transport { get; } = new();

    public OutboxOptions Outbox { get; } = new()
    {
        BatchSize = 50,
        Lease = TimeSpan.FromMinutes(1),
        MaxRejections = 3,
        RejectionBackoff = TimeSpan.FromSeconds(10),
        MaxOutageBackoff = TimeSpan.FromSeconds(60),
        LagWarningThreshold = TimeSpan.FromMinutes(5),
        RetentionDays = 14,
        Destinations = { [OutboxDestinations.Audit] = new OutboxDestinationOptions { BaseUrl = "http://localhost:7203" } },
    };

    public ServiceProvider Services { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await TestDatabases.EnsureMigratedAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Time);
        services.AddScoped<ICurrentUser>(_ => User);
        services.AddScoped<IRequestInfo>(_ => Request);
        services.AddSingleton<IOutboxTransport>(Transport);
        services.AddSingleton<IOptions<OutboxOptions>>(Options.Create(Outbox));
        services.AddErpPersistence<TestDbContext>("tests", TestDbContext.SchemaName, _ => TestDatabases.MainOwner);

        Services = services.BuildServiceProvider();

        await using var scope = NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var database = scope.ServiceProvider.GetRequiredService<TestDbContext>().Database;
        await database.ExecuteSqlRawAsync($"DROP SCHEMA IF EXISTS {TestDbContext.SchemaName} CASCADE");
        await database.ExecuteSqlRawAsync(database.GenerateCreateScript());
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
    }

    /// <summary>A fresh dependency scope (one "request"), with an optional organizational context.</summary>
    public AsyncServiceScope NewScope(Action<OrgContext>? org = null)
    {
        var scope = Services.CreateAsyncScope();
        org?.Invoke(scope.ServiceProvider.GetRequiredService<OrgContext>());
        return scope;
    }

    public static TestDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<TestDbContext>();

    public OutboxDispatcher<TestDbContext> NewDispatcher() =>
        new(Services.GetRequiredService<IServiceScopeFactory>(), Transport, Options.Create(Outbox), Time, NullLogger<OutboxDispatcher<TestDbContext>>.Instance);

    /// <summary>Clears all test data and puts the clock, user and request back to their starting state. Call at the start of every test.</summary>
    public async Task ResetAsync()
    {
        await using var scope = NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var database = Db(scope).Database;

        await database.ExecuteSqlRawAsync(
            $"TRUNCATE {TestDbContext.SchemaName}.notes, {TestDbContext.SchemaName}.pinned_notes, {TestDbContext.SchemaName}.scratches, " +
            $"{TestDbContext.SchemaName}.customers, {TestDbContext.SchemaName}.tickets, {TestDbContext.SchemaName}.outbox_messages");

        Time.Set(Start);
        User.SignOut();
        Request.Clear();
        Transport.Reset();
    }
}
