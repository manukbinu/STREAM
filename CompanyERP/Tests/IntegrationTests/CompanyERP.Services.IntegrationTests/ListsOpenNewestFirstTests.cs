using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// How every list opens (docs/adr/0062): the record made last first, which is <c>sortBy=createdAt&amp;sortDirection=desc</c>, and, in Deleted records, the one deleted last first,
/// <c>sortBy=deletedAt&amp;sortDirection=desc</c>. Each list is given three records made as M, Z and A, so that neither the alphabet (A, M, Z) nor the order they were made in
/// can be mistaken for the other.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ListsOpenNewestFirstTests(PlatformFixture platform)
{
    private const string Since = "2026-03-01";

    /// <summary>The marks of the three records of a list, in the order they are made.</summary>
    private static readonly string[] Marks = ["M", "Z", "A"];

    /// <summary>One list: what to call it when it fails, where it is, and what its n-th record (0 to 2) is made of.</summary>
    private sealed record Case(string Name, string Url, Func<int, string, object> Body);

    private static string[] Records(string page) => [$"{page}.view", $"{page}.create", $"{page}.edit", $"{page}.delete", $"{page}.restore"];

    private static string At(string url, long id) => $"{url}/{id.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>A text no other run of these tests used: the test database keeps what earlier runs made.</summary>
    private static string Token() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private async Task<(AdminPerson Person, long Company, long Branch)> SetUpAsync(params string[] permissions)
    {
        var person = await AdminPerson.ManagerAsync(platform, permissions);
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var branch = (await person.MakeBranchAsync(company)).Id();
        return (person, company, branch);
    }

    /// <summary>The ids of the list, in the order it answers, of those that were made here (what else the list holds is not the test's).</summary>
    private static async Task<long[]> MineAsync(AdminPerson person, long? company, long? branch, string url, string query, IReadOnlyCollection<long> mine)
    {
        using var response = await person.GetAsync($"{url}{(url.Contains('?', StringComparison.Ordinal) ? '&' : '?')}pageSize=100&{query}", company, branch);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(row => row.Id()).Where(mine.Contains)];
    }

    /// <summary>
    /// Makes three records of the list one after the other and reads it the way the screens do, then deletes them in the order first, third, second and reads what was deleted.
    /// <paramref name="find"/> narrows a list that is not the company's alone (the countries) to what was made here.
    /// </summary>
    private static async Task CheckAsync(AdminPerson person, long? company, long? branch, Case list, string token, string find = "")
    {
        var made = new List<long>();
        for (var n = 0; n < Marks.Length; n++)
        {
            using var response = await person.PostAsync(list.Url, list.Body(n, token), company, branch);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, $"{list.Name}: {await response.Content.ReadAsStringAsync(Ct)}");
            made.Add((await response.ReadJsonAsync()).Id());
        }

        (await MineAsync(person, company, branch, list.Url, $"{find}sortBy=createdAt&sortDirection=desc", made)).ShouldBe([made[2], made[1], made[0]], $"{list.Name}: the last made first");
        (await MineAsync(person, company, branch, list.Url, $"{find}sortBy=createdAt&sortDirection=asc", made)).ShouldBe([made[0], made[1], made[2]], $"{list.Name}: the first made first");

        foreach (var n in new[] { 0, 2, 1 })
        {
            using var deleted = await person.DeleteAsync(At(list.Url, made[n]), company, branch);
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent, $"{list.Name}: {await deleted.Content.ReadAsStringAsync(Ct)}");
        }

        (await MineAsync(person, company, branch, list.Url, $"{find}status=deleted&sortBy=deletedAt&sortDirection=desc", made)).ShouldBe([made[1], made[2], made[0]], $"{list.Name}: the last deleted first");
        (await MineAsync(person, company, branch, list.Url, $"{find}status=deleted&sortBy=deletedAt&sortDirection=asc", made)).ShouldBe([made[0], made[2], made[1]], $"{list.Name}: the first deleted first");
    }

    [Fact]
    public async Task The_lists_of_Operations_open_with_the_record_made_last_and_the_deleted_ones_with_the_one_deleted_last()
    {
        var (person, company, branch) = await SetUpAsync(
            [
                .. Records(PermissionCodes.Operations.Basic.Customers.Customer.Page),
                .. Records(PermissionCodes.Operations.Basic.Suppliers.Supplier.Page),
                .. Records(PermissionCodes.Operations.Basic.PaymentSchedules.PaymentSchedule.Page),
                .. Records(PermissionCodes.Operations.Basic.TermsAndConditions.Terms.Page),
                .. Records(PermissionCodes.Operations.Basic.DocumentTypes.DocumentType.Page),
                .. Records(PermissionCodes.Operations.Basic.RfqTypes.RfqType.Page),
                .. Records(PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Page),
                .. Records(PermissionCodes.Operations.Basic.SupplierCategories.SupplierCategory.Page),
            ]);
        var token = Token();
        int[] days = [60, 90, 30];

        Case[] lists =
        [
            new("customers", "/api/v1/operations/customers", (n, _) => new { code = $"CU-{Marks[n]}", name = $"Customer {Marks[n]}" }),
            new("suppliers", "/api/v1/operations/suppliers", (n, _) => new { code = $"SU-{Marks[n]}", name = $"Supplier {Marks[n]}", activeFrom = Since }),
            new("payment schedules", "/api/v1/operations/payment-schedules", (n, t) => new { name = $"Schedule {Marks[n]} {t}", shortName = $"{Marks[n]}{t}", days = days[n] }),
            new("terms and conditions", "/api/v1/operations/terms-and-conditions", (n, t) => new { title = $"Terms {Marks[n]} {t}", body = "Be fair.", appliesTo = "both" }),
            new("document types", "/api/v1/operations/document-types", (n, t) => new { name = $"Type {Marks[n]} {t}" }),
            new("RFQ types", "/api/v1/operations/rfq-types", (n, t) => new { code = $"RT-{Marks[n]}", name = $"RFQ type {Marks[n]} {t}" }),
            new("charge types", "/api/v1/operations/charge-types", (n, t) => new { code = $"CT-{Marks[n]}", name = $"Charge type {Marks[n]} {t}" }),
            new("supplier categories", "/api/v1/operations/supplier-categories", (n, t) => new { code = $"SC-{Marks[n]}", name = $"Category {Marks[n]} {t}" }),
        ];

        foreach (var list in lists)
        {
            await CheckAsync(person, company, branch, list, token);
        }
    }

    [Fact]
    public async Task The_lists_of_Procurement_open_with_the_record_made_last_and_the_deleted_ones_with_the_one_deleted_last()
    {
        var (person, company, branch) = await SetUpAsync(
            [
                .. Records(PermissionCodes.Procurement.Basic.Items.Item.Page),
                .. Records(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page),
                .. Records(PermissionCodes.Procurement.Basic.UnitsOfMeasure.UnitOfMeasure.Page),
                .. Records(PermissionCodes.Procurement.Basic.ProductCertificates.ProductCertificate.Page),
            ]);
        var token = Token();
        string[] numbers = ["50", "90", "10"];

        Case[] lists =
        [
            new("units of measure", "/api/v1/procurement/units-of-measure", (n, t) => new { code = $"U{Marks[n]}", name = $"Unit {Marks[n]} {t}" }),
            new("item groups", "/api/v1/procurement/product-groups", (n, t) => new { level = "main", number = numbers[n], description = $"Group {Marks[n]} {t}" }),
            new("items", "/api/v1/procurement/items", (n, t) => new { code = $"IT-{Marks[n]}", name = $"Item {Marks[n]} {t}" }),
            new("product certificates", "/api/v1/procurement/product-certificates", (n, t) => new { code = $"PC-{Marks[n]}-{t}", name = $"Certificate {Marks[n]} {t}" }),
        ];

        foreach (var list in lists)
        {
            await CheckAsync(person, company, branch, list, token);
        }
    }

    [Fact]
    public async Task The_supplier_quotations_open_with_the_one_made_last_and_the_deleted_ones_with_the_one_deleted_last()
    {
        var world = await QuotationKit.SetUpAsync(platform);
        var one = await QuotationKit.ApprovedRfqAsync(world);
        var two = await QuotationKit.ApprovedRfqAsync(world);
        (JsonElement Rfq, QuotationSupplier Supplier)[] quoted = [(one, world.One), (two, world.One), (one, world.Two)];
        var lines = new List<object[]>();
        foreach (var (rfq, supplier) in quoted)
        {
            var draft = await QuotationKit.ReadAsync(world.Buyer, world, $"{QuotationKit.Quotations}/draft?rfqId={rfq.Id()}&supplierId={supplier.Id}");
            lines.Add([.. draft.GetProperty("lines").EnumerateArray().Select(line => new { rfqLineId = line.GetProperty("rfqLineId").GetInt64() })]);
        }

        await CheckAsync(
            world.Buyer,
            world.Company,
            world.Branch,
            new Case("supplier quotations", QuotationKit.Quotations, (n, _) => new { rfqId = quoted[n].Rfq.Id(), supplierId = quoted[n].Supplier.Id, lines = lines[n] }),
            Token());
    }

    [Fact]
    public async Task The_price_comparisons_open_with_the_one_made_last_and_the_deleted_ones_with_the_one_deleted_last()
    {
        var world = await ComparisonKit.SetUpAsync(platform);
        var rfqs = new List<JsonElement>();
        foreach (var mark in Marks)
        {
            rfqs.Add(await QuotationKit.ApprovedRfqAsync(world, title: $"RFQ {mark}"));
            await ComparisonKit.QuoteAsync(world, rfqs[^1], world.One, [new Answer(12.5m)]);
        }

        await CheckAsync(world.Buyer, world.Company, world.Branch, new Case("price comparisons", ComparisonKit.Comparisons, (n, _) => new { rfqId = rfqs[n].Id() }), Token());
    }

    [Fact]
    public async Task The_cost_sheets_open_with_the_one_made_last_and_the_deleted_ones_with_the_one_deleted_last()
    {
        var world = await CostSheetKit.SetUpAsync(platform);
        var rfqs = new List<JsonElement>();
        foreach (var mark in Marks)
        {
            rfqs.Add(await QuotationKit.ApprovedRfqAsync(world.Quoted, title: $"RFQ {mark}"));
            await ComparisonKit.QuoteAsync(world.Quoted, rfqs[^1], world.One, [new Answer(12.5m)]);
            await ComparisonKit.CompleteAsync(world.Quoted, await ComparisonKit.CompareAsync(world.Quoted, rfqs[^1]));
        }

        await CheckAsync(world.Buyer, world.Company, world.Branch, new Case("cost sheets", CostSheetKit.Sheets, (n, _) => new { rfqId = rfqs[n].Id() }), Token());
    }

    [Fact]
    public async Task The_proposals_open_with_the_one_made_last_and_the_deleted_ones_with_the_one_deleted_last()
    {
        var world = await ProposalKit.SetUpAsync(platform);
        var rfqs = new List<JsonElement>();
        foreach (var mark in Marks)
        {
            rfqs.Add((await ProposalKit.ApprovedAsync(world, $"RFQ {mark}")).Rfq);
        }

        await CheckAsync(world.Buyer, world.Company, world.Branch, new Case("proposals", ProposalKit.Proposals, (n, _) => new { rfqId = rfqs[n].Id() }), Token());
    }

    [Fact]
    public async Task The_countries_open_with_the_one_added_last_and_the_deleted_ones_with_the_one_deleted_last()
    {
        var person = await AdminPerson.CreateAsync(platform, Records(PermissionCodes.Administration.Basic.Countries.Country.Page));
        var token = Token();
        var codes = new Queue<string>(await FreeCodesAsync(3));

        await CheckAsync(
            person,
            company: null,
            branch: null,
            new Case("countries", "/api/v1/administration/countries", (n, t) => new { code = codes.Dequeue(), name = $"Land {Marks[n]} {t}" }),
            token,
            find: $"search={token}&");
    }

    [Fact]
    public async Task Companies_and_branches_open_with_the_one_made_last_and_the_deleted_ones_with_the_one_deleted_last()
    {
        var person = await AdminPerson.ManagerAsync(platform);
        var token = Token();

        await CheckAsync(
            person,
            company: null,
            branch: null,
            new Case("companies", "/api/v1/administration/companies", (n, t) => new { code = $"CO{Marks[n]}{t}", name = $"Company {Marks[n]} {t}", isActive = true }),
            token,
            find: $"search={token}&");

        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        await CheckAsync(
            person,
            company,
            branch: null,
            new Case("branches", "/api/v1/administration/branches", (n, t) => new { code = $"BR{Marks[n]}{t}", name = $"Branch {Marks[n]} {t}", isActive = true }),
            token);
    }

    /// <summary>Two-letter codes no country has, so that a run can add its own.</summary>
    private static async Task<IReadOnlyList<string>> FreeCodesAsync(int count)
    {
        var taken = (await AdminDb.RowsAsync("SELECT code FROM administration.countries")).Select(row => row[0]).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. Enumerable.Range(0, 26 * 26)
                .Select(i => $"{(char)('A' + (i / 26))}{(char)('A' + (i % 26))}")
                .Where(code => !taken.Contains(code))
                .OrderBy(_ => Random.Shared.Next())
                .Take(count),
        ];
    }
}
