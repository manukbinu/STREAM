using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Common.Infrastructure.Persistence;

/// <summary>
/// Applies a context's migrations. It must run with the <em>owner</em> credentials (the application role cannot create tables),
/// and afterwards takes the migration history table away from the application role, so a compromised service cannot rewrite what
/// has been applied.
/// </summary>
public static partial class DatabaseMigration
{
    public static async Task MigrateAsync<TContext>(
        IServiceProvider services,
        string applicationRole,
        ILogger logger,
        CancellationToken cancellationToken = default)
        where TContext : ErpDbContext
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var context = scope.ServiceProvider.GetRequiredService<TContext>();

        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        var names = string.Join(", ", pending);
        LogPending(logger, typeof(TContext).Name, pending.Count, names);

        await context.Database.MigrateAsync(cancellationToken);
        await RestrictHistoryTableAsync(context, applicationRole, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Context}: {Count} pending migration(s) {Names}")]
    private static partial void LogPending(ILogger logger, string context, int count, string names);

    private static async Task RestrictHistoryTableAsync(DbContext context, string applicationRole, CancellationToken cancellationToken)
    {
        var helper = context.GetService<ISqlGenerationHelper>();
        var schema = context.Model.GetDefaultSchema();

        var table = helper.DelimitIdentifier(PersistenceConstants.MigrationsHistoryTable, schema);
        var role = helper.DelimitIdentifier(applicationRole);

        // Both names come from constants in this solution, never from input, and are quoted by the provider's own helper.
#pragma warning disable EF1002
        await context.Database.ExecuteSqlRawAsync($"REVOKE ALL ON TABLE {table} FROM {role}", cancellationToken);
#pragma warning restore EF1002
    }
}
