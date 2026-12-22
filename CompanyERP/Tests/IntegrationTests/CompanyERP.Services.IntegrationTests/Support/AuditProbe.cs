using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>One entry a test puts in the activity log, by the front door: the Audit service's internal ingestion endpoint, which judges it like any other.</summary>
internal sealed record ProbeEntry
{
    public Guid EventId { get; init; } = Guid.NewGuid();

    public string SourceService { get; init; } = "identity";

    public DateTimeOffset OccurredAt { get; init; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public long? UserId { get; init; }

    public string? Username { get; init; }

    public long? CompanyId { get; init; }

    public long? BranchId { get; init; }

    public long? FinancialPeriodId { get; init; }

    public string ActivityType { get; init; } = ActivityTypes.Update;

    public string? ModuleName { get; init; } = "Administration";

    public string? SectionName { get; init; } = "Basic";

    public string? EntityName { get; init; }

    public string? RecordId { get; init; }

    public string ActionDescription { get; init; } = "Something happened";

    public object? OldValues { get; init; }

    public object? NewValues { get; init; }

    public object? AdditionalMetadata { get; init; }

    public string? IpAddress { get; init; }

    public string? BrowserInformation { get; init; }

    public string? DeviceInformation { get; init; }

    public string? RequestId { get; init; }

    public string? CorrelationId { get; init; }
}

/// <summary>Puts entries in the activity log of the tests, and asks the Audit service as a person.</summary>
internal static class AuditProbe
{
    public const string BasePath = "/api/v1/administration/activity-logs";

    /// <summary>A name that cannot be anyone else's, for the entity a test's entries are about: a test narrows what it reads to it, because the log is shared and only grows.</summary>
    public static string NewEntity(string prefix = "Probe") => $"{prefix}{string.Concat($"{Guid.NewGuid():N}".Select(Letter))}"[..20];

    /// <summary>A hexadecimal digit as a letter from g to v: the log's search looks at the name of the entity too, and digits would hold a short word that a test searches for ("b1") now and then.</summary>
    private static char Letter(char digit) => (char)(char.IsAsciiDigit(digit) ? 'g' + (digit - '0') : 'q' + (digit - 'a'));

    /// <summary>A user id no real person has, for entries a test attributes to somebody.</summary>
    public static long NewUserId() => Random.Shared.NextInt64(1_000_000_000_000, 9_000_000_000_000);

    /// <summary>Sends the entries to the Audit service as a service's outbox would, and expects every one to be taken.</summary>
    public static async Task IngestAsync(PlatformFixture platform, params ProbeEntry[] entries)
    {
        foreach (var chunk in entries.Chunk(400))
        {
            using var response = await PostEventsAsync(platform, chunk);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));

            var result = JsonSerializer.Deserialize<ActivityEventBatchResult>(await response.Content.ReadAsStringAsync(Ct), ActivityJson.Options)!;
            result.Results.ShouldAllBe(entry => entry.Status != ActivityEventStatus.Rejected, string.Join("; ", result.Results.Select(entry => entry.Reason)));
        }
    }

    public static async Task<HttpResponseMessage> PostEventsAsync(PlatformFixture platform, IEnumerable<ProbeEntry> entries)
    {
        var events = entries.Select(entry => new
        {
            eventId = entry.EventId,
            sourceService = entry.SourceService,
            occurredAt = entry.OccurredAt,
            userId = entry.UserId,
            username = entry.Username,
            companyId = entry.CompanyId,
            branchId = entry.BranchId,
            financialPeriodId = entry.FinancialPeriodId,
            activityType = entry.ActivityType,
            moduleName = entry.ModuleName,
            sectionName = entry.SectionName,
            entityName = entry.EntityName,
            recordId = entry.RecordId,
            actionDescription = entry.ActionDescription,
            oldValues = entry.OldValues,
            newValues = entry.NewValues,
            additionalMetadata = entry.AdditionalMetadata,
            ipAddress = entry.IpAddress,
            browserInformation = entry.BrowserInformation,
            deviceInformation = entry.DeviceInformation,
            requestId = entry.RequestId,
            correlationId = entry.CorrelationId,
        }).ToArray();

        return await InternalAsync(platform, HttpMethod.Post, InternalRoutes.ActivityEvents, new { events });
    }

    /// <summary>A request to the Audit service's internal port, with the internal key (or without it, or with another).</summary>
    public static async Task<HttpResponseMessage> InternalAsync(
        PlatformFixture platform,
        HttpMethod method,
        string path,
        object? body = null,
        string? key = ServiceFactory<AuditApi>.InternalKey,
        string port = "7203")
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add(LocalPortStartupFilter.HeaderName, port);
        if (key is not null)
        {
            request.Headers.Add("X-Internal-Api-Key", key);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: ActivityJson.Options);
        }

        using var client = platform.Audit.CreateClient();
        return await client.SendAsync(request, Ct);
    }

    /// <summary>A request to the Audit service's public API as the person with the token (none: not signed in).</summary>
    public static async Task<HttpResponseMessage> GetAsync(PlatformFixture platform, string path, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var client = platform.Audit.CreateClient();
        return await client.SendAsync(request, Ct);
    }

    /// <summary>The same, expecting 200, and giving the answer.</summary>
    public static async Task<JsonElement> ReadAsync(PlatformFixture platform, string path, string? token)
    {
        using var response = await GetAsync(platform, path, token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>The path of the list narrowed to one entity, with more of the query string if given (<c>limit=2&amp;before=...</c>).</summary>
    public static string ListOf(string entity, string? more = null) =>
        $"{BasePath}?entity={Uri.EscapeDataString(entity)}{(more is null ? string.Empty : "&" + more)}";

    public static string DetailOf(long id) => $"{BasePath}/{id.ToString(CultureInfo.InvariantCulture)}";

    public static string HistoryOf(string entity, string recordId) =>
        $"{BasePath}/records/{Uri.EscapeDataString(entity)}/{Uri.EscapeDataString(recordId)}";

    public static string OfUser(long userId, string? more = null) =>
        $"{BasePath}/users/{userId.ToString(CultureInfo.InvariantCulture)}{(more is null ? string.Empty : "?" + more)}";

    /// <summary>The ids of the entries a list answered with, in the order it gave them.</summary>
    public static long[] IdsOf(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt64())];

    public static string? CursorOf(JsonElement page, string name) =>
        page.GetProperty(name) is { ValueKind: JsonValueKind.String } cursor ? cursor.GetString() : null;

    /// <summary>The id the log gave to the entry with this event id (found by asking the database, as only the log knows it).</summary>
    public static async Task<Dictionary<Guid, long>> IdsOfEventsAsync(IEnumerable<Guid> eventIds)
    {
        await using var connection = new Npgsql.NpgsqlConnection(CompanyERP.TestSupport.TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new Npgsql.NpgsqlCommand("SELECT event_id, id FROM activity.activity_logs WHERE event_id = ANY(@ids)", connection);
        command.Parameters.AddWithValue("ids", eventIds.ToArray());

        var ids = new Dictionary<Guid, long>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            ids[reader.GetGuid(0)] = reader.GetInt64(1);
        }

        return ids;
    }
}
