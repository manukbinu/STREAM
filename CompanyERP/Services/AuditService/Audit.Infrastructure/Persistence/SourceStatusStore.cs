using CompanyERP.Audit.Application.Abstractions;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace CompanyERP.Audit.Infrastructure.Persistence;

/// <summary>
/// Keeps the latest report of each source service with one <c>INSERT ... ON CONFLICT DO UPDATE</c>: the first report of a service makes its row, every later one replaces
/// it, and two arriving together cannot make two rows (the unique index decides). The time kept is when the report <em>arrived</em>, by this service's clock. The
/// application role may update this table and no other (see the migration that made it).
/// </summary>
internal sealed class SourceStatusStore(AuditDbContext context, TimeProvider timeProvider) : ISourceStatusStore
{
    private const string UpsertSql = $"""
        INSERT INTO {DatabaseSchemas.Activity}.source_statuses (
            service, pending, parked, oldest_pending_seconds, last_delivered_at, reported_at, created_by, created_at)
        VALUES (
            @service, @pending, @parked, @oldest_pending_seconds, @last_delivered_at, @reported_at, @by, @at)
        ON CONFLICT (service) WHERE is_deleted = false DO UPDATE SET
            pending = EXCLUDED.pending,
            parked = EXCLUDED.parked,
            oldest_pending_seconds = EXCLUDED.oldest_pending_seconds,
            last_delivered_at = EXCLUDED.last_delivered_at,
            reported_at = EXCLUDED.reported_at,
            modified_by = @by,
            modified_at = @at
        """;

    public async Task UpsertAsync(NewSourceStatus status, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().ToUniversalTime();

        // The command pipeline normally holds a transaction already; join it. A single statement needs none of its own.
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        var wasClosed = connection.State != System.Data.ConnectionState.Open;
        if (wasClosed)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            var transaction = context.Database.CurrentTransaction?.GetDbTransaction() as NpgsqlTransaction;
            await using var command = new NpgsqlCommand(UpsertSql, connection, transaction);

            command.Parameters.AddWithValue("service", status.Service);
            command.Parameters.AddWithValue("pending", status.Pending);
            command.Parameters.AddWithValue("parked", status.Parked);
            command.Parameters.AddWithValue("oldest_pending_seconds", status.OldestPendingSeconds);
            command.Parameters.Add(new NpgsqlParameter("last_delivered_at", NpgsqlDbType.TimestampTz) { Value = (object?)status.LastDeliveredAt?.ToUniversalTime() ?? DBNull.Value });
            command.Parameters.AddWithValue("reported_at", now);
            command.Parameters.AddWithValue("by", SystemIdentity.SystemUserId);
            command.Parameters.AddWithValue("at", now);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            if (wasClosed)
            {
                await connection.CloseAsync();
            }
        }
    }
}
