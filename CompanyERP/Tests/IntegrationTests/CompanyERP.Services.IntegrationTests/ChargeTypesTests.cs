using System.Globalization;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>The company's charge types through real HTTP on the real database: one list for the whole company, whichever branch asks.</summary>
[Collection(SharedPlatform.Name)]
public sealed class ChargeTypesTests(PlatformFixture platform)
{
    private const string Types = "/api/v1/operations/charge-types";

    private static string[] Keeper()
    {
        var page = PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Page;
        return [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];
    }

    [Fact]
    public async Task A_type_is_the_companys_and_every_branch_sees_it_and_its_code_and_name_are_unique()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var first = (await person.MakeBranchAsync(company)).Id();
        var second = (await person.MakeBranchAsync(company)).Id();
        var code = "T" + Guid.NewGuid().ToString("N")[..8];
        var name = AdminNames.Name("Type");

        using var made = await person.PostAsync(Types, new { code, name, description = "By sea or by air.", isActive = true }, company, first);
        made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync(Ct));
        var type = await made.ReadJsonAsync();
        type.GetProperty("code").GetString().ShouldBe(code);
        type.GetProperty("description").GetString().ShouldBe("By sea or by air.");

        using var options = await person.GetAsync($"{Types}/options", company, second);
        options.StatusCode.ShouldBe(HttpStatusCode.OK, await options.Content.ReadAsStringAsync(Ct));
        (await options.ReadJsonAsync()).EnumerateArray().Select(row => row.Id()).ShouldContain(type.Id());

        using var sameCode = await person.PostAsync(Types, new { code = code.ToLowerInvariant(), name = name + " 2" }, company, second);
        await sameCode.ProblemAsync(HttpStatusCode.Conflict, "charge_type.code_taken");

        using var sameName = await person.PostAsync(Types, new { code = code + "X", name = name.ToUpperInvariant() }, company, second);
        await sameName.ProblemAsync(HttpStatusCode.Conflict, "charge_type.name_taken");

        using var off = await person.PutAsync($"{Types}/{type.Id().ToString(CultureInfo.InvariantCulture)}", new { code, name, isActive = false, version = type.Version() }, company, second);
        off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));

        using var after = await person.GetAsync($"{Types}/options", company, second);
        (await after.ReadJsonAsync()).EnumerateArray().Select(row => row.Id()).ShouldNotContain(type.Id());
    }

    [Fact]
    public async Task A_code_must_be_letters_digits_hyphens_or_underscores()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var branch = (await person.MakeBranchAsync(company)).Id();

        using var response = await person.PostAsync(Types, new { code = "not valid", name = AdminNames.Name("Type") }, company, branch);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
    }
}
