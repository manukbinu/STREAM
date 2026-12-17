using System.Globalization;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The normalized name of a supplier (docs/adr/0063): the text a manufacturer is found by when a customer's RFQ names it. The application writes it whenever it writes the name, and the migrator's
/// step makes every supplier's what the application would have written, in every database (the SQL of the migration that gave suppliers the column is exact only for plain letters).
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class SupplierNormalizedNameTests(PlatformFixture platform)
{
    private const string Suppliers = "/api/v1/operations/suppliers";

    private static async Task<string> NormalizedNameOfAsync(long supplierId) =>
        (await AdminDb.RowsAsync("SELECT normalized_name FROM administration.suppliers WHERE id = @id", ("id", supplierId))).Single()[0];

    private static async Task<(string ModifiedAt, string ModifiedBy)> StampOfAsync(long supplierId)
    {
        var row = (await AdminDb.RowsAsync("SELECT modified_at::text, modified_by::text FROM administration.suppliers WHERE id = @id", ("id", supplierId))).Single();
        return (row[0], row[1]);
    }

    [Fact]
    public async Task The_application_writes_the_normalized_name_whenever_it_writes_the_name_and_the_step_makes_every_supplier_the_same_without_leaving_a_trace()
    {
        var person = await AdminPerson.ManagerAsync(platform, [.. Makers()]);
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        var branch = (await person.MakeBranchAsync(company)).Id();

        // Written with the name: tidied, one space between words, in capitals (letters with accents too).
        var accented = await MakerKit.MakeAsync(person, company, branch, "  Société   Générale\tS.p.A. ");
        var plain = await MakerKit.MakeAsync(person, company, branch, "Falcon Fittings");
        (await NormalizedNameOfAsync(accented.Id())).ShouldBe("SOCIÉTÉ GÉNÉRALE S.P.A.");
        (await NormalizedNameOfAsync(plain.Id())).ShouldBe("FALCON FITTINGS");

        using (var renamed = await person.PutAsync(
            $"{Suppliers}/{plain.Id().ToString(CultureInfo.InvariantCulture)}",
            new { code = plain.Text("code"), name = "Falcon  Valves", activeFrom = "2026-03-01", supplierCategoryId = accented.GetProperty("supplierCategoryId").GetInt64(), version = plain.Version() },
            company,
            branch))
        {
            renamed.StatusCode.ShouldBe(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync(Ct));
        }

        (await NormalizedNameOfAsync(plain.Id())).ShouldBe("FALCON VALVES", "the name changed, and so did what it is found by");

        // A row the SQL of a migration got wrong, a deleted one too: what the application would have written is made of both, and nothing else about them changes.
        using (var removed = await person.DeleteAsync($"{Suppliers}/{accented.Id().ToString(CultureInfo.InvariantCulture)}", company, branch))
        {
            removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await AdminDb.ExecuteAsync("UPDATE administration.suppliers SET normalized_name = 'WRONG' WHERE id = ANY(@ids)", ("ids", new[] { accented.Id(), plain.Id() }));
        var before = (await StampOfAsync(accented.Id()), await StampOfAsync(plain.Id()));

        var seen = await ActivityWatch.DuringAsync(platform, async () =>
        {
            var changed = await AdministrationDatabase.NormalizeSupplierNamesAsync(platform.Administration.Services, NullLogger.Instance, Ct);
            changed.ShouldBeGreaterThanOrEqualTo(2);
        });

        (await NormalizedNameOfAsync(accented.Id())).ShouldBe("SOCIÉTÉ GÉNÉRALE S.P.A.", "a deleted supplier is made right too");
        (await NormalizedNameOfAsync(plain.Id())).ShouldBe("FALCON VALVES");
        (await StampOfAsync(accented.Id()), await StampOfAsync(plain.Id())).ShouldBe(before, "who changed it and when are not touched: nobody changed the supplier");
        seen.Where(entry => entry.Entity == "Supplier").ShouldBeEmpty("it is not a change anybody made, so the activity log says nothing");

        // Safe to run again: the second time there is nothing to do.
        (await AdministrationDatabase.NormalizeSupplierNamesAsync(platform.Administration.Services, NullLogger.Instance, Ct)).ShouldBe(0);
    }

    private static string[] Makers() => MakerKit.Rights();
}
