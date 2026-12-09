using System.Collections.Concurrent;
using System.Data.Common;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace CompanyERP.Common.Infrastructure.Persistence;

/// <summary>
/// Reads a financial period from the service's own period table (Administration's, or another service's replica of it) on the connection and
/// transaction the context is using. With <c>lockForShare</c> the row is locked <c>FOR SHARE</c> until the transaction ends: a close or lock of
/// the period (an <c>UPDATE</c>) then waits for every write already under way, and once it commits nothing more can be written. The foreign
/// key's own lock does not do that, because it does not conflict with an update of the status.
/// <para>
/// The SQL is built from the EF model (schema, table and column names), so the service only has to say which entity is its period table.
/// </para>
/// </summary>
internal static class FinancialPeriodReader
{
    private static readonly ConcurrentDictionary<(Type Context, bool Lock), string> Statements = new();

    public static FinancialPeriodInfo? Find(ErpDbContext context, long periodId, bool lockForShare)
    {
        var database = context.Database;
        database.OpenConnection();
        try
        {
            using var command = Prepare(context, periodId, lockForShare);
            using var reader = command.ExecuteReader();
            return reader.Read() ? Read(reader) : null;
        }
        finally
        {
            database.CloseConnection();
        }
    }

    public static async Task<FinancialPeriodInfo?> FindAsync(ErpDbContext context, long periodId, bool lockForShare, CancellationToken cancellationToken)
    {
        var database = context.Database;
        await database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = Prepare(context, periodId, lockForShare);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            return await reader.ReadAsync(cancellationToken) ? Read(reader) : null;
        }
        finally
        {
            await database.CloseConnectionAsync();
        }
    }

    private static DbCommand Prepare(ErpDbContext context, long periodId, bool lockForShare)
    {
        var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = Statements.GetOrAdd((context.GetType(), lockForShare), key => BuildSql(context, key.Lock));
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();

        var parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = periodId;
        command.Parameters.Add(parameter);

        return command;
    }

    private static string BuildSql(ErpDbContext context, bool lockForShare)
    {
        var clrType = context.PeriodEntityType
            ?? throw new InvalidOperationException($"{context.GetType().Name} names no financial period table, so periods cannot be read. Override FinancialPeriodEntityType.");
        var entityType = context.Model.FindEntityType(clrType)
            ?? throw new InvalidOperationException($"{clrType.Name} is not part of the model of {context.GetType().Name}.");
        var table = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
            ?? throw new InvalidOperationException($"{clrType.Name} is not mapped to a table.");

        string Column(string property) =>
            Quote(entityType.FindProperty(property)?.GetColumnName(table) ?? throw new InvalidOperationException($"{clrType.Name} has no mapped property {property}."));

        var from = table.Schema is { } schema ? $"{Quote(schema)}.{Quote(table.Name)}" : Quote(table.Name);

        // The column order is the order Read expects.
        return $"SELECT {Column(nameof(Entity.Id))}, {Column(nameof(ICompanyScoped.CompanyId))}, " +
               $"{Column(nameof(IFinancialPeriodRecord.Code))}, {Column(nameof(IFinancialPeriodRecord.Name))}, " +
               $"{Column(nameof(IFinancialPeriodRecord.StartDate))}, {Column(nameof(IFinancialPeriodRecord.EndDate))}, " +
               $"{Column(nameof(IFinancialPeriodRecord.Status))}, {Column(nameof(IFinancialPeriodRecord.IsActive))} " +
               $"FROM {from} WHERE {Column(nameof(Entity.Id))} = @id AND {Column(nameof(ISoftDeletable.IsDeleted))} = false" +
               (lockForShare ? " FOR SHARE" : string.Empty);
    }

    private static string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private static FinancialPeriodInfo Read(DbDataReader reader) => new(
        reader.GetInt64(0),
        reader.GetInt64(1),
        reader.GetString(2),
        reader.GetString(3),
        reader.GetFieldValue<DateOnly>(4),
        reader.GetFieldValue<DateOnly>(5),
        // A status this code does not know is treated as not open: the safe answer for something that accepts transactions.
        Enum.TryParse<FinancialPeriodStatus>(reader.GetString(6), ignoreCase: false, out var status) ? status : FinancialPeriodStatus.Draft,
        reader.GetBoolean(7));
}

/// <summary>The <see cref="IFinancialPeriodLookup"/> every service gets: the period table of its own context, read without a lock (the command pipeline's early check).</summary>
internal sealed class EfFinancialPeriodLookup<TContext>(TContext context) : IFinancialPeriodLookup
    where TContext : ErpDbContext
{
    public Task<FinancialPeriodInfo?> FindAsync(long periodId, CancellationToken cancellationToken = default) =>
        FinancialPeriodReader.FindAsync(context, periodId, lockForShare: false, cancellationToken);
}
