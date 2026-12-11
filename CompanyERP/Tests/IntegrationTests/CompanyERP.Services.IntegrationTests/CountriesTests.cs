using System.Globalization;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary><c>/api/v1/administration/countries</c> through real HTTP, on the real database.</summary>
[Collection(SharedPlatform.Name)]
public sealed class CountriesTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/administration/countries";

    private Task<AdminPerson> KeeperAsync() => AdminPerson.CreateAsync(
        platform,
        PermissionCodes.Administration.Basic.Countries.Country.View,
        PermissionCodes.Administration.Basic.Countries.Country.Create,
        PermissionCodes.Administration.Basic.Countries.Country.Edit,
        PermissionCodes.Administration.Basic.Countries.Country.Delete,
        PermissionCodes.Administration.Basic.Countries.Country.Restore);

    /// <summary>A two-letter code no other run of this test is likely to hold: the test database keeps what earlier runs made.</summary>
    private static async Task<string> FreeCodeAsync()
    {
        var taken = (await AdminDb.RowsAsync("SELECT code FROM administration.countries")).Select(row => row[0]).ToHashSet(StringComparer.Ordinal);
        return Enumerable.Range(0, 26 * 26)
            .Select(i => $"{(char)('A' + (i / 26))}{(char)('A' + (i % 26))}")
            .Where(code => !taken.Contains(code))
            .OrderBy(_ => Random.Shared.Next())
            .First();
    }

    [Fact]
    public async Task A_country_is_added_offered_changed_deleted_and_restored()
    {
        var keeper = await KeeperAsync();
        var reader = await AdminPerson.CreateAsync(platform);
        var code = await FreeCodeAsync();
        var name = AdminNames.Name("Country");

        using var created = await keeper.PostAsync(Url, new { code = code.ToLowerInvariant(), name, alpha3Code = "abc", dialingCode = "+999", currencyCode = "xyz" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        var country = await created.ReadJsonAsync();
        country.Text("code").ShouldBe(code);
        country.Text("alpha3Code").ShouldBe("ABC");
        country.Text("currencyCode").ShouldBe("XYZ");
        var url = $"{Url}/{country.Id().ToString(CultureInfo.InvariantCulture)}";

        (await OfferedAsync(reader, code)).ShouldBe(true, "anybody signed in may fill a dropdown");

        using var recoded = await keeper.PutAsync(url, new { code = await FreeCodeAsync(), name, version = country.Version() });
        await recoded.ProblemAsync(HttpStatusCode.Conflict, "country.code_fixed");

        using var off = await keeper.PutAsync(url, new { code, name, isActive = false, version = country.Version() });
        off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));
        (await OfferedAsync(reader, code)).ShouldBe(false);

        using var deleted = await keeper.DeleteAsync(url);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await OfferedAsync(reader, code)).ShouldBe(false, "a deleted country still names the records that have it");

        using var restored = await keeper.PostAsync($"{url}/restore");
        restored.StatusCode.ShouldBe(HttpStatusCode.OK, await restored.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task The_current_rate_of_a_currency_is_what_one_unit_is_worth_in_dirhams()
    {
        var keeper = await KeeperAsync();
        var stranger = await AdminPerson.CreateAsync(platform);

        using var response = await keeper.GetAsync($"{Url}/rates");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var rates = (await response.ReadJsonAsync()).GetProperty("rates");
        rates.GetProperty("USD").GetDecimal().ShouldBe(4m);
        rates.GetProperty("AED").GetDecimal().ShouldBe(1m);

        using var anybody = await stranger.GetAsync($"{Url}/rates");
        anybody.StatusCode.ShouldBe(HttpStatusCode.OK, "a form that shows a country's currency shows its rate, whoever fills it in");
    }

    [Fact]
    public async Task A_code_or_a_name_another_country_has_is_refused()
    {
        var keeper = await KeeperAsync();
        var code = await FreeCodeAsync();
        var name = AdminNames.Name("Country");
        using var first = await keeper.PostAsync(Url, new { code, name });
        first.StatusCode.ShouldBe(HttpStatusCode.Created, await first.Content.ReadAsStringAsync(Ct));

        using var sameCode = await keeper.PostAsync(Url, new { code, name = AdminNames.Name("Country") });
        await sameCode.ProblemAsync(HttpStatusCode.Conflict, "country.code_taken");

        using var sameName = await keeper.PostAsync(Url, new { code = await FreeCodeAsync(), name = name.ToUpperInvariant() });
        await sameName.ProblemAsync(HttpStatusCode.Conflict, "country.name_taken");
    }

    [Fact]
    public async Task Without_the_permission_the_list_cannot_be_read_or_added_to()
    {
        var nobody = await AdminPerson.CreateAsync(platform);

        using var list = await nobody.GetAsync(Url);
        await list.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");

        using var add = await nobody.PostAsync(Url, new { code = "QQ", name = "Nowhere" });
        await add.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    /// <summary>Whether the dropdown list offers the country; it must name it either way.</summary>
    private static async Task<bool> OfferedAsync(AdminPerson person, string code)
    {
        using var response = await person.GetAsync($"{Url}/options");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var options = await response.ReadJsonAsync();
        return options.EnumerateArray().Single(option => option.Text("code") == code).Flag("isActive");
    }
}
