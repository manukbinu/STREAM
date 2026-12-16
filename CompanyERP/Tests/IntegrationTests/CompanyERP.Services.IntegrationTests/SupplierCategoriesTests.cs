using System.Globalization;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>The company's supplier categories through real HTTP on the real database: one list for the whole company, whichever branch asks.</summary>
[Collection(SharedPlatform.Name)]
public sealed class SupplierCategoriesTests(PlatformFixture platform)
{
    private const string Types = "/api/v1/operations/supplier-categories";

    private static string[] Keeper()
    {
        var page = PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.Page;
        return [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];
    }

    [Fact]
    public async Task A_category_is_the_companys_and_every_branch_sees_it_and_its_code_and_name_are_unique()
    {
        var person = await AdminPerson.ManagerAsync(platform, Keeper());
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var first = (await person.MakeBranchAsync(company)).Id();
        var second = (await person.MakeBranchAsync(company)).Id();
        var code = "T" + Guid.NewGuid().ToString("N")[..8];
        var name = AdminNames.Name("Type");

        using var made = await person.PostAsync(Types, new { code, name, remarks = "A kind of supplier.", isActive = true }, company, first);
        made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync(Ct));
        var type = await made.ReadJsonAsync();
        type.GetProperty("code").GetString().ShouldBe(code);
        type.GetProperty("remarks").GetString().ShouldBe("A kind of supplier.");

        using var options = await person.GetAsync($"{Types}/options", company, second);
        options.StatusCode.ShouldBe(HttpStatusCode.OK, await options.Content.ReadAsStringAsync(Ct));
        (await options.ReadJsonAsync()).EnumerateArray().Select(row => row.Id()).ShouldContain(type.Id());

        using var sameCode = await person.PostAsync(Types, new { code = code.ToLowerInvariant(), name = name + " 2" }, company, second);
        await sameCode.ProblemAsync(HttpStatusCode.Conflict, "supplier_category.code_taken");

        using var sameName = await person.PostAsync(Types, new { code = code + "X", name = name.ToUpperInvariant() }, company, second);
        await sameName.ProblemAsync(HttpStatusCode.Conflict, "supplier_category.name_taken");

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

    [Fact]
    public async Task A_supplier_can_be_given_a_category_that_is_active_and_a_category_in_use_cannot_be_deleted()
    {
        var suppliers = PermissionCodes.Operations.Basic.Suppliers.Supplier.Page;
        var person = await AdminPerson.ManagerAsync(platform, [.. Keeper(), $"{suppliers}.view", $"{suppliers}.create", $"{suppliers}.edit"]);
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var branch = (await person.MakeBranchAsync(company)).Id();
        var code = "C" + Guid.NewGuid().ToString("N")[..8];

        using var madeCategory = await person.PostAsync(Types, new { code, name = AdminNames.Name("Category"), isActive = true }, company, branch);
        madeCategory.StatusCode.ShouldBe(HttpStatusCode.Created, await madeCategory.Content.ReadAsStringAsync(Ct));
        var category = await madeCategory.ReadJsonAsync();

        using var made = await person.PostAsync("/api/v1/operations/suppliers", new { code = AdminNames.Code("SUP"), name = AdminNames.Name("Supplier"), activeFrom = "2026-03-01", supplierCategoryId = category.Id() }, company, branch);
        made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync(Ct));
        var supplier = await made.ReadJsonAsync();
        supplier.GetProperty("supplierCategoryId").GetInt64().ShouldBe(category.Id());
        supplier.GetProperty("supplierCategory").GetString().ShouldStartWith(code);

        using var delete = await person.DeleteAsync($"{Types}/{category.Id().ToString(CultureInfo.InvariantCulture)}", company, branch);
        await delete.ProblemAsync(HttpStatusCode.Conflict, "supplier_category.in_use");

        using var off = await person.PutAsync($"{Types}/{category.Id().ToString(CultureInfo.InvariantCulture)}", new { code, name = category.GetProperty("name").GetString(), isActive = false, version = category.Version() }, company, branch);
        off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync(Ct));

        using var refused = await person.PostAsync("/api/v1/operations/suppliers", new { code = AdminNames.Code("SUP"), name = AdminNames.Name("Supplier"), activeFrom = "2026-03-01", supplierCategoryId = category.Id() }, company, branch);
        await refused.ProblemAsync(HttpStatusCode.BadRequest, "supplier.category_unavailable");
    }
}
