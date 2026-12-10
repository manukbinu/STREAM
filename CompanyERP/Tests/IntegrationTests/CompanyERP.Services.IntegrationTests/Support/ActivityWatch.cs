using System.Globalization;
using System.Text.Json;
using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>An entry of the activity log, whole: what a test of coverage looks at.</summary>
internal sealed record Seen(
    long Id,
    string Type,
    string Source,
    string? Module,
    string? Section,
    string? Entity,
    string? RecordId,
    long? UserId,
    string? Username,
    long? CompanyId,
    long? BranchId,
    long? PeriodId,
    string Description,
    JsonElement? Old,
    JsonElement? New,
    JsonElement? Metadata)
{
    /// <summary>A name from the entry's labels (<c>labels.record</c>, <c>labels.company</c>, ...), or null.</summary>
    public string? Label(string name) =>
        Metadata is { ValueKind: JsonValueKind.Object } metadata
        && metadata.TryGetProperty("labels", out var labels)
        && labels.ValueKind == JsonValueKind.Object
        && labels.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>A text property of the metadata, or null.</summary>
    public string? MetaText(string name) =>
        Metadata is { ValueKind: JsonValueKind.Object } metadata && metadata.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>
/// Watches what one action leaves in the activity log: everything waiting in the services' outboxes is delivered before the action (so none of it is mistaken for the
/// action's) and after it (so all of it is there), and what the log gained in between is the action's.
/// </summary>
internal static class ActivityWatch
{
    public static async Task<List<Seen>> DuringAsync(PlatformFixture platform, Func<Task> action)
    {
        await DeliverAsync(platform);
        var marker = await MarkerAsync();
        await action();
        await DeliverAsync(platform);
        return await SinceAsync(marker);
    }

    private static async Task DeliverAsync(PlatformFixture platform)
    {
        // What was held back while a service was away is made due, so that it is not waited for.
        await AdminDb.ExecuteAsync("UPDATE identity.outbox_messages SET next_attempt_at = now() - interval '1 second' WHERE status = 0 AND next_attempt_at > now()");
        await AdminDb.ExecuteAsync("UPDATE administration.outbox_messages SET next_attempt_at = now() - interval '1 second' WHERE status = 0 AND next_attempt_at > now()");
        await platform.FlushOutboxesAsync();
    }

    private static async Task<long> MarkerAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT coalesce(max(id), 0) FROM activity.activity_logs", connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<List<Seen>> SinceAsync(long marker)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT id, activity_type, source_service, module_name, section_name, entity_name, record_id, user_id, username, company_id, branch_id, financial_period_id,
                   action_description, old_values::text, new_values::text, additional_metadata::text
            FROM activity.activity_logs WHERE id > @marker ORDER BY id
            """, connection);
        command.Parameters.AddWithValue("marker", marker);

        var seen = new List<Seen>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            string? Text(int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
            long? Number(int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);
            JsonElement? Json(int ordinal) => reader.IsDBNull(ordinal) ? null : JsonDocument.Parse(reader.GetString(ordinal)).RootElement.Clone();

            seen.Add(new Seen(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2), Text(3), Text(4), Text(5), Text(6), Number(7), Text(8), Number(9), Number(10), Number(11),
                reader.GetString(12), Json(13), Json(14), Json(15)));
        }

        return seen;
    }

    public static string Id(long value) => value.ToString(CultureInfo.InvariantCulture);
}
