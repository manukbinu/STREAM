using System.Net.Http.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>Who may open the activity log at all: a signed-in person who holds the View permission of the Activity Log page, on every endpoint of it.</summary>
[Collection(SharedPlatform.Name)]
public sealed class ActivityLogAccessTests(PlatformFixture platform)
{
    private const string View = PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View;

    private static string[] EveryPath(string entity, long recordedId, long userId) =>
    [
        AuditProbe.BasePath,
        AuditProbe.DetailOf(recordedId),
        AuditProbe.HistoryOf(entity, "1"),
        AuditProbe.OfUser(userId),
        $"{AuditProbe.BasePath}/meta",
        $"{AuditProbe.BasePath}/sources",
    ];

    private async Task<(string Entity, long Id, long UserId)> OneEntryAsync()
    {
        var entity = AuditProbe.NewEntity();
        var userId = AuditProbe.NewUserId();
        var entry = new ProbeEntry { EntityName = entity, RecordId = "1", UserId = userId };
        await AuditProbe.IngestAsync(platform, entry);
        return (entity, (await AuditProbe.IdsOfEventsAsync([entry.EventId]))[entry.EventId], userId);
    }

    [Fact]
    public async Task Nobody_who_is_not_signed_in_reads_anything()
    {
        var (entity, id, userId) = await OneEntryAsync();

        foreach (var path in EveryPath(entity, id, userId))
        {
            using var response = await AuditProbe.GetAsync(platform, path, token: null);

            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, path);
            (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("auth.unauthenticated", path);
        }
    }

    [Fact]
    public async Task A_person_without_the_view_permission_is_refused_everywhere_even_with_every_other_permission_of_the_page()
    {
        var (entity, id, userId) = await OneEntryAsync();
        var person = await AdminPerson.CreateAsync(
            platform,
            PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.Export,
            PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.Print,
            PermissionCodes.Administration.Basic.Users.User.View);

        foreach (var path in EveryPath(entity, id, userId))
        {
            using var response = await AuditProbe.GetAsync(platform, path, person.Token);

            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);
            (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("auth.permission_denied", path);
        }
    }

    [Fact]
    public async Task A_person_with_the_view_permission_may_read_every_endpoint()
    {
        var (entity, id, userId) = await OneEntryAsync();
        var person = await AdminPerson.CreateAsync(platform, View);

        foreach (var path in EveryPath(entity, id, userId))
        {
            using var response = await AuditProbe.GetAsync(platform, path, person.Token);

            response.StatusCode.ShouldBe(HttpStatusCode.OK, path + " " + await response.Content.ReadAsStringAsync(Ct));
        }
    }

    [Fact]
    public async Task Taking_the_permission_away_closes_the_log_at_once()
    {
        var person = await AdminPerson.CreateAsync(platform, View);
        (await AuditProbe.GetAsync(platform, AuditProbe.BasePath, person.Token)).StatusCode.ShouldBe(HttpStatusCode.OK);

        person.Forbid(View);

        (await AuditProbe.GetAsync(platform, AuditProbe.BasePath, person.Token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task There_is_no_way_to_change_or_remove_an_entry()
    {
        var (entity, id, _) = await OneEntryAsync();
        var person = await AdminPerson.CreateAsync(platform, View);

        foreach (var method in new[] { HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete, HttpMethod.Post })
        {
            foreach (var path in new[] { AuditProbe.DetailOf(id), AuditProbe.BasePath, AuditProbe.HistoryOf(entity, "1") })
            {
                using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(new { actionDescription = "rewritten" }) };
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", person.Token);
                using var client = platform.Audit.CreateClient();

                using var response = await client.SendAsync(request, Ct);

                // No route answers to a write at all: what is left of such a request is refused (the platform's fallback policy), or is not found.
                response.StatusCode.ShouldBeOneOf([HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed, HttpStatusCode.Forbidden], $"{method} {path}");
            }
        }

        // ... and the entry is as it was.
        var detail = await AuditProbe.ReadAsync(platform, AuditProbe.DetailOf(id), person.Token);
        detail.StringProperty("actionDescription").ShouldBe("Something happened");
    }

    [Fact]
    public async Task The_activity_log_is_reached_through_the_gateway()
    {
        var (entity, _, _) = await OneEntryAsync();
        var admin = await UsersTestKit.AdministratorAsync(platform);

        using var response = await admin.ThroughTheGatewayAsync(HttpMethod.Get, AuditProbe.ListOf(entity));

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var page = await response.ReadJsonAsync();
        page.GetProperty("items").GetArrayLength().ShouldBe(1);
        page.PropertyNames().ShouldBe(["items", "olderCursor", "newerCursor"]);
    }
}
