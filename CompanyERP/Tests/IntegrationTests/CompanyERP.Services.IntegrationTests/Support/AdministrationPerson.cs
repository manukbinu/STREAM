using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// A person of the Administration tests (see <see cref="AdministrationPeople"/>): a real access token for a user who exists nowhere else, with the permissions and
/// the companies and branches the test gives them. Changing what they may do or where takes effect on their next request, as it does in the platform.
/// </summary>
internal sealed class AdminPerson
{
    private readonly PlatformFixture _platform;
    private readonly string _token;
    private readonly SortedSet<string> _permissions = new(StringComparer.Ordinal);
    private readonly SortedSet<long> _roles = [];
    private readonly Dictionary<long, CompanyEntry> _companies = [];
    private bool _allCompanies;
    private bool _mustChangePassword;
    private long _version = 1;

    private sealed record CompanyEntry(bool Usable, bool AllBranches, List<BranchScope> Branches);

    private AdminPerson(PlatformFixture platform, long userId, string username, string token)
    {
        _platform = platform;
        UserId = userId;
        Username = username;
        _token = token;
    }

    public long UserId { get; }

    public string Username { get; }

    public string Token => _token;

    public long? DefaultCompanyId { get; private set; }

    public long? DefaultBranchId { get; private set; }

    /// <summary>The permissions of the person who manages companies and branches, as a role would give them.</summary>
    public static readonly string[] CompanyManager =
    [
        PermissionCodes.Administration.Basic.Companies.Company.View,
        PermissionCodes.Administration.Basic.Companies.Company.Create,
        PermissionCodes.Administration.Basic.Companies.Company.Edit,
        PermissionCodes.Administration.Basic.Companies.Company.Delete,
        PermissionCodes.Administration.Basic.Companies.Company.Restore,
    ];

    public static readonly string[] BranchManager =
    [
        PermissionCodes.Administration.Basic.Branches.Branch.View,
        PermissionCodes.Administration.Basic.Branches.Branch.Create,
        PermissionCodes.Administration.Basic.Branches.Branch.Edit,
        PermissionCodes.Administration.Basic.Branches.Branch.Delete,
        PermissionCodes.Administration.Basic.Branches.Branch.Restore,
    ];

    /// <summary>A new person with these permissions and no company at all.</summary>
    public static async Task<AdminPerson> CreateAsync(PlatformFixture platform, params string[] permissions)
    {
        // Ids far above anything the database hands out, so a person of a test is never somebody else's row.
        var userId = Random.Shared.NextInt64(1_000_000_000_000, 9_000_000_000_000);
        var username = $"adm-{userId.ToString(CultureInfo.InvariantCulture)}";

        var token = TokenForge.WithTheRealKey(await platform.People.KeyIdAsync(platform), userId, sessionId: 1);
        var person = new AdminPerson(platform, userId, username, token);

        person._permissions.UnionWith(permissions);
        person.Publish();
        return person;
    }

    /// <summary>
    /// A person of the Administration tests who is also a real person in Identity (made there first, with <see cref="TestAccounts"/>): what Administration asks Identity to do in their name, such as
    /// sending an email from their own mail account, finds somebody there.
    /// </summary>
    public static async Task<AdminPerson> ForUserAsync(PlatformFixture platform, TestUser user, params string[] permissions)
    {
        var token = TokenForge.WithTheRealKey(await platform.People.KeyIdAsync(platform), user.Id, sessionId: 1);
        var person = new AdminPerson(platform, user.Id, user.Username, token);

        person._permissions.UnionWith(permissions);
        person.Publish();
        return person;
    }

    /// <summary>A person who manages companies and branches and may use none yet: what a company they make then comes to be in their scope.</summary>
    public static Task<AdminPerson> ManagerAsync(PlatformFixture platform, params string[] more) =>
        CreateAsync(platform, [.. CompanyManager, .. BranchManager, .. more]);

    // ---- what they may do and where --------------------------------------------------------------------------------------------------

    public AdminPerson Allow(params string[] permissions)
    {
        _permissions.UnionWith(permissions);
        return Publish();
    }

    public AdminPerson Forbid(params string[] permissions)
    {
        _permissions.ExceptWith(permissions);
        return Publish();
    }

    /// <summary>They have just been given a password by an administrator and may do nothing but choose their own.</summary>
    public AdminPerson MustChangePassword(bool value = true)
    {
        _mustChangePassword = value;
        return Publish();
    }

    /// <summary>They hold the role (Identity's id of it), as their security snapshot says: what work addressed to a role reaches them by.</summary>
    public AdminPerson HoldRole(long roleId)
    {
        _roles.Add(roleId);
        return Publish();
    }

    public AdminPerson LoseRole(long roleId)
    {
        _roles.Remove(roleId);
        return Publish();
    }

    /// <summary>They may use every company, present and future (the bootstrap administrator).</summary>
    public AdminPerson UseEveryCompany(bool value = true)
    {
        _allCompanies = value;
        return Publish();
    }

    /// <summary>They are assigned to the company: to every branch of it, or to the branches named (which are usable).</summary>
    public AdminPerson UseCompany(long companyId, bool allBranches = true, params long[] branchIds)
    {
        _companies[companyId] = new CompanyEntry(true, allBranches, [.. branchIds.Select(id => new BranchScope(id, true))]);
        return Publish();
    }

    /// <summary>The company is still theirs but is switched off or deleted, as Identity's copy says.</summary>
    public AdminPerson SwitchCompanyOff(long companyId)
    {
        var entry = _companies[companyId];
        _companies[companyId] = entry with { Usable = false };
        return Publish();
    }

    /// <summary>A branch of a company of theirs: assigned (or one of every branch of it), usable or switched off.</summary>
    public AdminPerson AddBranch(long companyId, long branchId, bool usable = true)
    {
        _companies[companyId].Branches.RemoveAll(branch => branch.BranchId == branchId);
        _companies[companyId].Branches.Add(new BranchScope(branchId, usable));
        return Publish();
    }

    public AdminPerson RemoveBranch(long companyId, long branchId)
    {
        _companies[companyId].Branches.RemoveAll(branch => branch.BranchId == branchId);
        return Publish();
    }

    public AdminPerson RemoveCompany(long companyId)
    {
        _companies.Remove(companyId);
        return Publish();
    }

    public AdminPerson Default(long? companyId, long? branchId)
    {
        DefaultCompanyId = companyId;
        DefaultBranchId = branchId;
        return Publish();
    }

    public SecuritySnapshot Snapshot => new(
        UserId,
        Username,
        $"Test {Username}",
        IsActive: true,
        _mustChangePassword,
        _version,
        [.. _permissions],
        [])
    {
        Scope = new OrgScope(
            _allCompanies,
            DefaultCompanyId,
            DefaultBranchId,
            [.. _companies.OrderBy(entry => entry.Key).Select(entry => new CompanyScope(entry.Key, entry.Value.Usable, entry.Value.AllBranches, [.. entry.Value.Branches]))]),
        RoleIds = [.. _roles],
    };

    private AdminPerson Publish()
    {
        _version++;
        _platform.People.Publish(Snapshot);
        return this;
    }

    // ---- asking ----------------------------------------------------------------------------------------------------------------------

    public Task<HttpResponseMessage> GetAsync(string path, long? company = null, long? branch = null) => SendAsync(HttpMethod.Get, path, null, company, branch);

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null, long? company = null, long? branch = null) => SendAsync(HttpMethod.Post, path, body, company, branch);

    public Task<HttpResponseMessage> PutAsync(string path, object? body, long? company = null, long? branch = null) => SendAsync(HttpMethod.Put, path, body, company, branch);

    public Task<HttpResponseMessage> DeleteAsync(string path, long? company = null, long? branch = null) => SendAsync(HttpMethod.Delete, path, null, company, branch);

    /// <summary>Asks for something and goes away as soon as <paramref name="when"/> is so, before there is an answer: the window is closed, or the connection breaks off.</summary>
    public async Task PostAndLeaveAsync(string path, object? body, Func<bool> when, long? company = null, long? branch = null)
    {
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var asking = SendAsync(HttpMethod.Post, path, body, company, branch, until: leaving.Token);
        await Soon.TrueAsync(() => asking.IsCompleted || when(), "it never came to the moment to leave");
        asking.IsCompleted.ShouldBeFalse("it was answered before the person could leave");
        await leaving.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => asking);
    }

    /// <summary>
    /// A request to the Administration service with this person's token and, if given, the working-context headers. A body that is a string is sent as it is
    /// (so a test can send what is not valid JSON); anything else is serialised the way the application does.
    /// </summary>
    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        long? company = null,
        long? branch = null,
        string? bearer = null,
        IReadOnlyDictionary<string, string>? headers = null,
        CancellationToken? until = null)
    {
        using var client = _platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer ?? _token);

        if (company is { } companyId)
        {
            request.Headers.Add(ErpHeaders.CompanyId, companyId.ToString(CultureInfo.InvariantCulture));
        }

        if (branch is { } branchId)
        {
            request.Headers.Add(ErpHeaders.BranchId, branchId.ToString(CultureInfo.InvariantCulture));
        }

        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        request.Content = body switch
        {
            null => null,
            string json => new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            _ => JsonContent.Create(body),
        };

        return await client.SendAsync(request, until ?? Ct);
    }

    // ---- making what a test needs -------------------------------------------------------------------------------------------------

    /// <summary>
    /// Makes a company through the API as this person. It then is theirs to see (they made it), but not yet in their scope: see <see cref="UseCompany"/>.
    /// <para>
    /// Every company is made with its current financial year and period (docs/adr/0036). Most tests are about years and periods, or about the working context, and
    /// start from a company that has none and make the ones they need, so the first year is taken away again unless <paramref name="withFirstYear"/> says the test is
    /// about it. (It is removed from the tables, as a test's own tidying: the activity log, which is append-only, keeps what was said when the company was made.)
    /// </para>
    /// </summary>
    public async Task<JsonElement> MakeCompanyAsync(string? code = null, string? name = null, bool active = true, object? more = null, bool withFirstYear = false)
    {
        var body = Merge(new Dictionary<string, object?> { ["code"] = code ?? AdminNames.Code("C"), ["name"] = name ?? AdminNames.Name("Company"), ["isActive"] = active }, more);
        using var response = await PostAsync("/api/v1/administration/companies", body);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var company = await response.ReadJsonAsync();

        if (!withFirstYear)
        {
            await AdminDb.RemoveFinancialYearsOfAsync(company.Id());
        }

        return company;
    }

    /// <summary>Makes a branch of the company through the API as this person (who must work in the company).</summary>
    public async Task<JsonElement> MakeBranchAsync(long companyId, string? code = null, string? name = null, bool active = true, object? more = null)
    {
        var body = Merge(new Dictionary<string, object?> { ["code"] = code ?? AdminNames.Code("B"), ["name"] = name ?? AdminNames.Name("Branch"), ["isActive"] = active }, more);
        using var response = await PostAsync("/api/v1/administration/branches", body, company: companyId);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var branch = await response.ReadJsonAsync();

        // What Identity does when it hears of a new branch: a person assigned to the company, to all of it or to some of its branches, has the new branch too.
        if (_companies.ContainsKey(companyId))
        {
            AddBranch(companyId, branch.Id());
        }

        return branch;
    }

    private static Dictionary<string, object?> Merge(Dictionary<string, object?> body, object? more)
    {
        if (more is not null)
        {
            foreach (var property in JsonSerializer.SerializeToElement(more, JsonSerializerOptions.Web).EnumerateObject())
            {
                body[property.Name] = property.Value.Clone();
            }
        }

        return body;
    }
}

/// <summary>Names that cannot collide with what an earlier run left in the shared test database.</summary>
internal static class AdminNames
{
    /// <summary>A code of at most 30 letters and digits, new every time.</summary>
    public static string Code(string prefix) => $"{prefix}{Guid.NewGuid():N}"[..20];

    public static string Name(string prefix) => $"{prefix} {Guid.NewGuid():N}"[..(prefix.Length + 9)];
}
