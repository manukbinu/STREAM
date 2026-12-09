using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Administration and Identity together, with nothing standing in for either: a person who really signed in makes a company and a branch; Administration's outbox
/// delivers the events to the real Identity, which makes its copies and gives the maker access; the person's security snapshot then says so; and every service
/// that asks for it, Administration included, lets them work in the company they made, and in no other. The rest of the Administration tests give people the scope
/// they need directly; this is the one place that proves the two services agree about what a scope is.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class AdministrationRealIdentityTests(PlatformFixture platform)
{
    private const string Companies = "/api/v1/administration/companies";
    private const string Branches = "/api/v1/administration/branches";
    private const string Context = "/api/v1/me/working-context";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>A request to Administration as a person who really signed in, with the working-context headers they choose.</summary>
    private async Task<HttpResponseMessage> AsAsync(Visitor visitor, HttpMethod method, string path, object? body = null, long? company = null)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", visitor.AccessToken);
        if (company is { } companyId)
        {
            request.Headers.Add("X-Company-Id", companyId.ToString(CultureInfo.InvariantCulture));
        }

        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request, Ct);
    }

    /// <summary>Waits for what takes a few moments in the platform (an outbox delivery, a change feed) rather than for a fixed time.</summary>
    private static async Task<T> UntilAsync<T>(Func<Task<T>> read, Func<T, bool> done, string what)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var value = await read();
            if (done(value))
            {
                return value;
            }

            if (clock.Elapsed > Patience)
            {
                Assert.Fail($"{what} did not happen within {Patience.TotalSeconds:0} seconds. The last answer: {value}");
            }

            await Task.Delay(100, Ct);
        }
    }

    private async Task<HttpStatusCode> StatusOfAsync(Visitor visitor, HttpMethod method, string path, long? company = null)
    {
        using var response = await AsAsync(visitor, method, path, company: company);
        return response.StatusCode;
    }

    private async Task<JsonElement> ContextOfAsync(Visitor visitor)
    {
        using var response = await AsAsync(visitor, HttpMethod.Get, Context);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    [Fact]
    public async Task What_a_person_makes_is_theirs_to_work_in_once_Identity_has_heard_of_it_and_nobody_elses()
    {
        // Everything older goes to the stand-in first, so that what reaches the real Identity is what this test made and nothing else.
        await platform.FlushOutboxesAsync();
        var maker = await Visitor.SignInAsync(platform, mustChangePassword: false, "system-administrator");
        var stranger = await Visitor.SignInAsync(platform, mustChangePassword: false, "system-administrator");

        try
        {
            platform.OrgEvents.Answer = OrgEventsAnswer.RealIdentity;

            // A company: made, and seen at once by its maker (they made it), but not yet theirs to work in: Identity has not heard of it.
            using var made = await AsAsync(maker, HttpMethod.Post, Companies, new { code = AdminNames.Code("E2E"), name = "End To End" });
            made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync(Ct));
            var company = await made.ReadJsonAsync();
            (await StatusOfAsync(maker, HttpMethod.Get, $"{Companies}/{company.Id()}")).ShouldBe(HttpStatusCode.OK);
            (await StatusOfAsync(maker, HttpMethod.Get, Branches, company.Id())).ShouldBe(HttpStatusCode.Forbidden);

            // Identity hears of it, makes its copy and gives the maker the company, with every branch of it.
            await platform.FlushOutboxesAsync();
            await UntilAsync(() => StatusOfAsync(maker, HttpMethod.Get, Branches, company.Id()), status => status == HttpStatusCode.OK, "the maker being able to work in their company");

            var offered = await UntilAsync(() => ContextOfAsync(maker), context => context.GetProperty("companies").EnumerateArray().Any(offer => offer.Id() == company.Id()), "the company being offered");
            offered.GetProperty("companies").EnumerateArray().Select(offer => offer.Id()).ShouldContain(company.Id());

            // Not anybody else's: the other person has the same permissions and no access to it.
            (await StatusOfAsync(stranger, HttpMethod.Get, Branches, company.Id())).ShouldBe(HttpStatusCode.Forbidden);
            (await ContextOfAsync(stranger)).GetProperty("companies").EnumerateArray().Select(offer => offer.Id()).ShouldNotContain(company.Id());

            // A branch of it, made while working there; the maker has every branch of the company, so it is theirs at once.
            using var branchMade = await AsAsync(maker, HttpMethod.Post, Branches, new { code = AdminNames.Code("BR"), name = "End To End Branch" }, company.Id());
            branchMade.StatusCode.ShouldBe(HttpStatusCode.Created, await branchMade.Content.ReadAsStringAsync(Ct));
            var branch = await branchMade.ReadJsonAsync();
            await platform.FlushOutboxesAsync();

            // They may choose it, and what they chose is what they start in next time.
            var settled = await UntilAsync(() => ContextOfAsync(maker), context => context.GetProperty("current").GetProperty("branch").ValueKind == JsonValueKind.Object, "the only branch of the only company being where they start");
            settled.GetProperty("current").GetProperty("company").Id().ShouldBe(company.Id());
            settled.GetProperty("current").GetProperty("branch").Id().ShouldBe(branch.Id());
            settled.GetProperty("missing").GetArrayLength().ShouldBe(0);

            using var chosen = await AsAsync(maker, HttpMethod.Put, Context, new { companyId = company.Id(), branchId = branch.Id() });
            chosen.StatusCode.ShouldBe(HttpStatusCode.OK, await chosen.Content.ReadAsStringAsync(Ct));

            using var options = await AsAsync(maker, HttpMethod.Get, $"{Context}/options?companyId={company.Id()}");
            (await options.ReadJsonAsync()).GetProperty("branches").EnumerateArray().Select(offer => offer.Id()).ShouldBe([branch.Id()]);

            using var list = await AsAsync(maker, HttpMethod.Get, $"{Branches}?pageSize=50", company: company.Id());
            (await list.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Id()).ShouldBe([branch.Id()]);

            // Switched off in Administration, it stops being a company anyone may work in, as soon as Identity has heard.
            (await AsAsync(maker, HttpMethod.Post, $"{Companies}/{company.Id()}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
            await platform.FlushOutboxesAsync();
            await UntilAsync(() => StatusOfAsync(maker, HttpMethod.Get, Branches, company.Id()), status => status == HttpStatusCode.Forbidden, "the switched-off company leaving the scope");

            var without = await ContextOfAsync(maker);
            without.GetProperty("companies").EnumerateArray().Select(offer => offer.Id()).ShouldNotContain(company.Id());

            // And back on.
            (await AsAsync(maker, HttpMethod.Post, $"{Companies}/{company.Id()}/activate")).StatusCode.ShouldBe(HttpStatusCode.OK);
            await platform.FlushOutboxesAsync();
            await UntilAsync(() => StatusOfAsync(maker, HttpMethod.Get, Branches, company.Id()), status => status == HttpStatusCode.OK, "the company coming back into the scope");

            // What Identity did is in the activity log: the maker was given the company, and the choice was recorded once.
            await platform.FlushOutboxesAsync();
            (await AdminLog.OfRecordAsync("User", maker.User.Id)).Select(entry => entry.Type).ShouldContain("ChangeUserAccess", "giving a maker access to what they made is an entry of its own, about the person");
            (await AdminLog.OfTypesByAsync(["ChangeActiveCompany", "ChangeActiveBranch", "ChangeActiveFinancialPeriod"], maker.User.Id)).Count.ShouldBe(1);
        }
        finally
        {
            platform.OrgEvents.Answer = OrgEventsAnswer.Accept;
        }
    }

    [Fact]
    public async Task A_rebuild_brings_Identity_a_company_it_never_heard_of_and_gives_nobody_access_to_it()
    {
        await platform.FlushOutboxesAsync();
        var maker = await Visitor.SignInAsync(platform, mustChangePassword: false, "system-administrator");

        // Identity never hears of this company: the stand-in takes what the outbox sends.
        using var made = await AsAsync(maker, HttpMethod.Post, Companies, new { code = AdminNames.Code("RBLD"), name = "Rebuilt" });
        var company = await made.ReadJsonAsync();
        await platform.FlushOutboxesAsync();
        (await AdminDb.RowsAsync("SELECT count(*) FROM identity.org_companies WHERE id = @id", ("id", company.Id())))[0][0].ShouldBe("0");

        string? versionBefore;
        using (var before = await AsAsync(maker, HttpMethod.Get, Branches, company: company.Id()))
        {
            before.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            versionBefore = before.Headers.TryGetValues("X-Authz-Version", out var values) ? values.Single() : null;
        }

        try
        {
            // The republish sends it, and everything else, again, to the real Identity this time.
            platform.OrgEvents.Answer = OrgEventsAnswer.RealIdentity;
            using var client = platform.Administration.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/org/republish");
            request.Headers.Add(LocalPortStartupFilter.HeaderName, "7202");
            request.Headers.Add("X-Internal-Api-Key", ServiceFactory<AdministrationApi>.InternalKey);
            using var republished = await client.SendAsync(request, Ct);
            republished.StatusCode.ShouldBe(HttpStatusCode.OK);
            await platform.FlushOutboxesAsync();
        }
        finally
        {
            platform.OrgEvents.Answer = OrgEventsAnswer.Accept;
        }

        var copies = await UntilAsync(
            () => AdminDb.RowsAsync("SELECT name FROM identity.org_companies WHERE id = @id", ("id", company.Id())),
            rows => rows.Count == 1,
            "Identity having its copy of the company");
        copies[0][0].ShouldBe("Rebuilt");

        // Wait until the person's snapshot has been made again, with the copy in it, and only then ask whether the person may work in the company.
        await UntilAsync(
            async () =>
            {
                using var response = await AsAsync(maker, HttpMethod.Get, Branches, company: company.Id());
                return response.Headers.TryGetValues("X-Authz-Version", out var values) ? values.Single() : null;
            },
            version => version != versionBefore,
            "the person's permissions being worked out again");

        (await StatusOfAsync(maker, HttpMethod.Get, Branches, company.Id())).ShouldBe(HttpStatusCode.Forbidden, "a rebuild never gives anyone access: only a creation does");
    }
}
