using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Organization;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Organization;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>A person made straight in the database, with a password the test knows.</summary>
internal sealed record TestUser(long Id, string Username, string Email, string Password);

/// <summary>
/// Creates the people, roles and rules a test needs by writing to Identity's database through its own DbContext, the way the
/// administration screens eventually will: so the change feed, the audit columns and everything else see exactly what production would.
/// </summary>
internal static class TestAccounts
{
    public const string DefaultPassword = "correct-horse-battery-staple";

    public static async Task<TestUser> CreateUserAsync(
        IServiceProvider identity,
        string? password = null,
        bool mustChangePassword = false,
        bool active = true,
        params string[] roleCodes)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var passwords = scope.ServiceProvider.GetRequiredService<IPasswordService>();

        var secret = password ?? DefaultPassword;
        var username = $"user-{Guid.NewGuid():N}"[..36];
        var user = User.Create(username, $"Test {username}", $"{username}@example.test", passwords.Hash(secret), mustChangePassword);
        if (!active)
        {
            _ = user.Deactivate();
        }

        db.Users.Add(user);
        foreach (var code in roleCodes)
        {
            var role = await db.Roles.SingleAsync(candidate => candidate.Code == code, Ct);
            db.UserRoles.Add(UserRole.Create(user.Id, role.Id));
        }

        await db.SaveChangesAsync(Ct);
        return new TestUser(user.Id, username, user.Email!, secret);
    }

    /// <summary>A role that grants the given actions on the given nodes (by code). Returns the role's code.</summary>
    public static async Task<string> CreateRoleAsync(IServiceProvider identity, params (string NodeCode, string ActionCode)[] grants)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        var role = Role.Create($"role-{Guid.NewGuid():N}"[..30], "A test role", null);
        db.Roles.Add(role);

        foreach (var (nodeCode, actionCode) in grants)
        {
            var node = await db.PermissionNodes.SingleAsync(candidate => candidate.Code == nodeCode, Ct);
            var action = await db.PermissionActions.SingleAsync(candidate => candidate.Code == actionCode, Ct);
            db.RoleGrants.Add(RoleGrant.Create(role.Id, node.Id, action.Id));
        }

        await db.SaveChangesAsync(Ct);
        return role.Code;
    }

    public static async Task AssignRoleAsync(IServiceProvider identity, long userId, string roleCode)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await db.Roles.SingleAsync(candidate => candidate.Code == roleCode, Ct);

        db.UserRoles.Add(UserRole.Create(userId, role.Id));
        await db.SaveChangesAsync(Ct);
    }

    public static async Task RemoveRoleAsync(IServiceProvider identity, long userId, string roleCode)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await db.Roles.SingleAsync(candidate => candidate.Code == roleCode, Ct);

        db.UserRoles.Remove(await db.UserRoles.SingleAsync(assignment => assignment.UserId == userId && assignment.RoleId == role.Id, Ct));
        await db.SaveChangesAsync(Ct);
    }

    public static async Task SetRoleActiveAsync(IServiceProvider identity, string roleCode, bool active)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await db.Roles.SingleAsync(candidate => candidate.Code == roleCode, Ct);

        _ = active ? role.Activate() : role.Deactivate();
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>A direct grant or denial on one user.</summary>
    public static async Task RuleAsync(IServiceProvider identity, long userId, string nodeCode, string actionCode, PermissionEffect effect)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var node = await db.PermissionNodes.SingleAsync(candidate => candidate.Code == nodeCode, Ct);
        var action = await db.PermissionActions.SingleAsync(candidate => candidate.Code == actionCode, Ct);

        var existing = await db.UserPermissionRules.SingleOrDefaultAsync(rule => rule.UserId == userId && rule.NodeId == node.Id && rule.ActionId == action.Id, Ct);
        if (existing is null)
        {
            db.UserPermissionRules.Add(UserPermissionRule.Create(userId, node.Id, action.Id, effect, "integration test"));
        }
        else
        {
            existing.Change(effect, "integration test");
        }

        await db.SaveChangesAsync(Ct);
    }

    public static async Task RemoveRuleAsync(IServiceProvider identity, long userId, string nodeCode, string actionCode)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var node = await db.PermissionNodes.SingleAsync(candidate => candidate.Code == nodeCode, Ct);
        var action = await db.PermissionActions.SingleAsync(candidate => candidate.Code == actionCode, Ct);

        db.UserPermissionRules.Remove(await db.UserPermissionRules.SingleAsync(rule => rule.UserId == userId && rule.NodeId == node.Id && rule.ActionId == action.Id, Ct));
        await db.SaveChangesAsync(Ct);
    }

    public static async Task DeactivateUserAsync(IServiceProvider identity, long userId)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        _ = (await db.Users.SingleAsync(user => user.Id == userId, Ct)).Deactivate();
        await db.SaveChangesAsync(Ct);
    }

    public static async Task<T> ReadAsync<T>(IServiceProvider identity, Func<IdentityDbContext, Task<T>> query)
    {
        await using var scope = identity.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
    }

    /// <summary>Adds a grant to a role that already exists (made through the API, say): an action on a node, by their codes.</summary>
    public static async Task GrantToRoleAsync(IServiceProvider identity, string roleCode, string nodeCode, string actionCode)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        var role = await db.Roles.SingleAsync(candidate => candidate.Code == roleCode, Ct);
        var node = await db.PermissionNodes.SingleAsync(candidate => candidate.Code == nodeCode, Ct);
        var action = await db.PermissionActions.SingleAsync(candidate => candidate.Code == actionCode, Ct);

        db.RoleGrants.Add(RoleGrant.Create(role.Id, node.Id, action.Id));
        await db.SaveChangesAsync(Ct);
    }

    // --- every company, access, and the copies of Administration's companies and branches --------------------------------------------------

    /// <summary>Gives the person every company, as the seed does for the bootstrap administrator. (The application has no way to do this: it is not an API.)</summary>
    public static async Task GrantAllCompaniesAsync(IServiceProvider identity, long userId)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        (await db.Users.SingleAsync(user => user.Id == userId, Ct)).GrantAllCompaniesAccess();
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Gives the person a company (every branch of it, or the one branch), straight in the database, the way the access page does.</summary>
    public static async Task GiveAccessAsync(IServiceProvider identity, long userId, long companyId, long? branchId = null)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        db.UserOrgAccess.Add(branchId is null ? UserOrgAccess.ToCompany(userId, companyId) : UserOrgAccess.ToBranch(userId, companyId, branchId.Value));
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>An id for a company or branch that the tests invent: far above the ids the platform's sequences hand out, so nothing else is ever given it.</summary>
    public static long NewOrgId() => Random.Shared.NextInt64(1_000_000_000_000, 8_000_000_000_000);

    public static OrgChangedEvent CompanyEvent(
        long id,
        OrgChangeKind change = OrgChangeKind.Created,
        string? code = null,
        string? name = null,
        bool isActive = true,
        bool isDeleted = false,
        long changedBy = 1,
        DateTimeOffset? at = null,
        Guid? eventId = null) =>
        new(
            eventId ?? Guid.NewGuid(),
            at ?? TimeProvider.System.GetUtcNow(),
            OrgEntities.Company,
            change,
            id,
            id,
            code ?? $"C{id}",
            name ?? $"Company {id}",
            isActive,
            isDeleted,
            changedBy);

    public static OrgChangedEvent BranchEvent(
        long id,
        long companyId,
        OrgChangeKind change = OrgChangeKind.Created,
        string? code = null,
        string? name = null,
        bool isActive = true,
        bool isDeleted = false,
        long changedBy = 1,
        DateTimeOffset? at = null,
        Guid? eventId = null) =>
        new(
            eventId ?? Guid.NewGuid(),
            at ?? TimeProvider.System.GetUtcNow(),
            OrgEntities.Branch,
            change,
            id,
            companyId,
            code ?? $"B{id}",
            name ?? $"Branch {id}",
            isActive,
            isDeleted,
            changedBy);

    /// <summary>Sends events to Identity's internal endpoint, as Administration's outbox does: on the internal port, with the internal key.</summary>
    public static async Task<HttpResponseMessage> PostOrgEventsAsync(PlatformFixture platform, object body, bool withKey = true, string port = "7201")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/org-events") { Content = JsonContent.Create(body, options: ActivityJson.Options) };
        request.Headers.Add(LocalPortStartupFilter.HeaderName, port);
        if (withKey)
        {
            request.Headers.Add("X-Internal-Api-Key", ServiceFactory<IdentityApi>.InternalKey);
        }

        return await platform.Identity.CreateClient().SendAsync(request, Ct);
    }

    /// <summary>Sends the events and expects every one to be taken.</summary>
    public static async Task ApplyOrgEventsAsync(PlatformFixture platform, params OrgChangedEvent[] events)
    {
        using var response = await PostOrgEventsAsync(platform, new OrgChangedBatch(events));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));

        var batch = JsonSerializer.Deserialize<ActivityEventBatchResult>(await response.Content.ReadAsStringAsync(Ct), ActivityJson.Options)!;
        batch.Results.Select(result => result.Status).ShouldAllBe(status => status == ActivityEventStatus.Accepted, "every event is new, so every one is applied");
    }

    /// <summary>A company that exists in Identity's copy, made the way it is made for real: by the event Administration sends. Returns its id.</summary>
    public static async Task<long> CreateCompanyAsync(PlatformFixture platform, bool isActive = true, string? name = null, long changedBy = 1)
    {
        var id = NewOrgId();
        await ApplyOrgEventsAsync(platform, CompanyEvent(id, name: name, isActive: isActive, changedBy: changedBy));
        return id;
    }

    /// <summary>A branch of the company, in Identity's copy. Returns its id.</summary>
    public static async Task<long> CreateBranchAsync(PlatformFixture platform, long companyId, bool isActive = true, string? name = null, long changedBy = 1)
    {
        var id = NewOrgId();
        await ApplyOrgEventsAsync(platform, BranchEvent(id, companyId, name: name, isActive: isActive, changedBy: changedBy));
        return id;
    }

    /// <summary>The person's security snapshot, as another service gets it from Identity's internal endpoint.</summary>
    public static async Task<JsonElement> SnapshotOfAsync(PlatformFixture platform, long userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/internal/v1/security/snapshots/{userId}");
        request.Headers.Add(LocalPortStartupFilter.HeaderName, "7201");
        request.Headers.Add("X-Internal-Api-Key", ServiceFactory<IdentityApi>.InternalKey);

        using var response = await platform.Identity.CreateClient().SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.ReadJsonAsync();
    }

    // --- the activity log -----------------------------------------------------------------------------------------------------------------------

    /// <summary>One entry of the activity log, as far as these tests look at it.</summary>
    internal sealed record ActivityRow(string Type, string? Entity, string? RecordId, long? UserId, string Description, JsonElement? Old, JsonElement? New, JsonElement? Metadata);

    /// <summary>
    /// What the activity log holds about one record, oldest first, after everything waiting in the services' outboxes has been delivered to the Audit service.
    /// The log is append-only and shared by every test, so a test looks for the records it made itself.
    /// </summary>
    public static async Task<List<ActivityRow>> ActivityOfAsync(PlatformFixture platform, string entity, long recordId)
    {
        await platform.FlushOutboxesAsync();

        await using var connection = new Npgsql.NpgsqlConnection(CompanyERP.TestSupport.TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new Npgsql.NpgsqlCommand("""
            SELECT activity_type, entity_name, record_id, user_id, action_description, old_values::text, new_values::text, additional_metadata::text
            FROM activity.activity_logs
            WHERE entity_name = @entity AND record_id = @record
            ORDER BY id
            """, connection);
        command.Parameters.AddWithValue("entity", entity);
        command.Parameters.AddWithValue("record", recordId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        static JsonElement? Json(Npgsql.NpgsqlDataReader reader, int column) => reader.IsDBNull(column) ? null : JsonDocument.Parse(reader.GetString(column)).RootElement.Clone();

        var rows = new List<ActivityRow>();
        await using var result = await command.ExecuteReaderAsync(Ct);
        while (await result.ReadAsync(Ct))
        {
            rows.Add(new ActivityRow(
                result.GetString(0),
                result.IsDBNull(1) ? null : result.GetString(1),
                result.IsDBNull(2) ? null : result.GetString(2),
                result.IsDBNull(3) ? null : result.GetInt64(3),
                result.GetString(4),
                Json(result, 5),
                Json(result, 6),
                Json(result, 7)));
        }

        return rows;
    }
}
