using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// The test databases are shared and long-lived, and the outbox is operational data (a queue, not a record), so tests tidy it. Nothing here
/// touches the activity log, which is append-only and is never cleaned.
/// </summary>
internal static class OutboxResidue
{
    private static readonly string[] Schemas = ["identity", "administration"];

    /// <summary>
    /// Events that wait for a time months from now: left by tests that move a clock forward, and never to be delivered while anyone is looking.
    /// </summary>
    public static Task ClearFutureDatedAsync() =>
        DeleteAsync("created_at > now() + interval '10 minutes' OR next_attempt_at > now() + interval '1 day'");

    /// <summary>
    /// What an earlier, interrupted run left: events parked as undeliverable, and the deliberately malformed event of the rejection test,
    /// which would otherwise be retried by every later run until it parks and turns the health check Degraded.
    /// </summary>
    public static Task ClearParkedAndMalformedAsync() =>
        DeleteAsync("status = 2 OR payload::text LIKE '%00000000-0000-0000-0000-00000000dead%'");

    public static async Task DeleteAsync(Guid eventId)
    {
        await using var connection = await OpenAsync();
        foreach (var schema in Schemas)
        {
            await using var command = new NpgsqlCommand($"DELETE FROM {schema}.outbox_messages WHERE event_id = @id", connection);
            command.Parameters.AddWithValue("id", eventId);
            await command.ExecuteNonQueryAsync(Ct);
        }
    }

    private static async Task DeleteAsync(string condition)
    {
        await using var connection = await OpenAsync();
        foreach (var schema in Schemas)
        {
            await using var command = new NpgsqlCommand($"DELETE FROM {schema}.outbox_messages WHERE {condition}", connection);
            await command.ExecuteNonQueryAsync(Ct);
        }
    }

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        return connection;
    }
}
