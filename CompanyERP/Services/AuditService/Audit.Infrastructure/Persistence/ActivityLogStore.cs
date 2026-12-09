using CompanyERP.Audit.Application.Abstractions;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace CompanyERP.Audit.Infrastructure.Persistence;

/// <summary>
/// Appends events with <c>INSERT ... ON CONFLICT DO NOTHING</c>, so a redelivered event is simply skipped (no exception, no
/// second row) and a batch is stored in one transaction (the command pipeline's, or its own when called without one). The
/// application role has INSERT but not UPDATE or DELETE on the table.
/// </summary>
internal sealed class ActivityLogStore(AuditDbContext context, TimeProvider timeProvider) : IActivityLogStore
{
    private const string InsertSql = $"""
        INSERT INTO {DatabaseSchemas.Activity}.activity_logs (
            event_id, source_service, user_id, username, company_id, branch_id, financial_period_id, activity_type, module_name, section_name,
            entity_name, record_id, action_description, old_values, new_values, activity_date_time, ip_address,
            browser_information, device_information, request_id, correlation_id, additional_metadata, created_by, created_at)
        VALUES (
            @event_id, @source_service, @user_id, @username, @company_id, @branch_id, @financial_period_id, @activity_type, @module_name, @section_name,
            @entity_name, @record_id, @action_description, @old_values, @new_values, @activity_date_time, @ip_address,
            @browser_information, @device_information, @request_id, @correlation_id, @additional_metadata, @created_by, @created_at)
        ON CONFLICT (source_service, event_id) DO NOTHING
        """;

    public async Task<IReadOnlyList<StoredActivity>> StoreAsync(IReadOnlyList<NewActivityLog> logs, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var outcomes = new List<StoredActivity>(logs.Count);

        // The command pipeline normally already holds a transaction for the whole batch; join it. Only open one when called without.
        var ambient = context.Database.CurrentTransaction;
        await using var own = ambient is null ? await context.Database.BeginTransactionAsync(cancellationToken) : null;
        var transaction = ambient ?? own!;

        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        var npgsqlTransaction = (NpgsqlTransaction)transaction.GetDbTransaction();

        foreach (var log in logs)
        {
            await using var command = new NpgsqlCommand(InsertSql, connection, npgsqlTransaction);

            command.Parameters.AddWithValue("event_id", log.EventId);
            command.Parameters.AddWithValue("source_service", log.SourceService);
            command.Parameters.AddWithValue("user_id", (object?)log.UserId ?? DBNull.Value);
            command.Parameters.AddWithValue("username", (object?)log.Username ?? DBNull.Value);
            command.Parameters.AddWithValue("company_id", (object?)log.CompanyId ?? DBNull.Value);
            command.Parameters.AddWithValue("branch_id", (object?)log.BranchId ?? DBNull.Value);
            command.Parameters.AddWithValue("financial_period_id", (object?)log.FinancialPeriodId ?? DBNull.Value);
            command.Parameters.AddWithValue("activity_type", log.ActivityType);
            command.Parameters.AddWithValue("module_name", (object?)log.ModuleName ?? DBNull.Value);
            command.Parameters.AddWithValue("section_name", (object?)log.SectionName ?? DBNull.Value);
            command.Parameters.AddWithValue("entity_name", (object?)log.EntityName ?? DBNull.Value);
            command.Parameters.AddWithValue("record_id", (object?)log.RecordId ?? DBNull.Value);
            command.Parameters.AddWithValue("action_description", log.ActionDescription);
            command.Parameters.Add(Json("old_values", log.OldValues));
            command.Parameters.Add(Json("new_values", log.NewValues));
            command.Parameters.AddWithValue("activity_date_time", log.ActivityDateTime.ToUniversalTime());
            command.Parameters.AddWithValue("ip_address", (object?)log.IpAddress ?? DBNull.Value);
            command.Parameters.AddWithValue("browser_information", (object?)log.BrowserInformation ?? DBNull.Value);
            command.Parameters.AddWithValue("device_information", (object?)log.DeviceInformation ?? DBNull.Value);
            command.Parameters.AddWithValue("request_id", (object?)log.RequestId ?? DBNull.Value);
            command.Parameters.AddWithValue("correlation_id", (object?)log.CorrelationId ?? DBNull.Value);
            command.Parameters.Add(Json("additional_metadata", log.AdditionalMetadata));
            command.Parameters.AddWithValue("created_by", SystemIdentity.SystemUserId);
            command.Parameters.AddWithValue("created_at", now.ToUniversalTime());

            var inserted = await command.ExecuteNonQueryAsync(cancellationToken);
            outcomes.Add(new StoredActivity(log.EventId, Inserted: inserted == 1));
        }

        if (own is not null)
        {
            await own.CommitAsync(cancellationToken);
        }

        return outcomes;
    }

    private static NpgsqlParameter Json(string name, string? value) =>
        new(name, NpgsqlDbType.Jsonb) { Value = (object?)value ?? DBNull.Value };
}
