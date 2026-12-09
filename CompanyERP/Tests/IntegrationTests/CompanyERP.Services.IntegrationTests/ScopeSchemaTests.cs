using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Identity.Domain.Organization;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What the database itself refuses, whatever wrote the row: an access row for a branch that is not the company's, a person given the same company twice, a default branch
/// of another company, and a default branch with no company. The handlers say the same things in words; these are the guarantees underneath.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ScopeSchemaTests(PlatformFixture platform)
{
    private IServiceProvider Identity => platform.Identity.Services;

    private static string StateOf(DbUpdateException exception) => ((PostgresException)exception.InnerException!).SqlState;

    private async Task<DbUpdateException> SaveRefusedAsync(Action<IdentityDbContext> change)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        change(db);
        return await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    private async Task<(long Person, long CompanyA, long BranchA, long CompanyB, long BranchB)> WorldAsync()
    {
        var companyA = await TestAccounts.CreateCompanyAsync(platform);
        var companyB = await TestAccounts.CreateCompanyAsync(platform);
        var person = await TestAccounts.CreateUserAsync(Identity);
        return (person.Id, companyA, await TestAccounts.CreateBranchAsync(platform, companyA), companyB, await TestAccounts.CreateBranchAsync(platform, companyB));
    }

    [Fact]
    public async Task A_person_cannot_be_given_a_branch_that_is_not_the_companys_it_is_given_with()
    {
        var (person, companyA, _, _, branchB) = await WorldAsync();

        var refused = await SaveRefusedAsync(db => db.UserOrgAccess.Add(UserOrgAccess.ToBranch(person, companyA, branchB)));

        StateOf(refused).ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task A_person_cannot_be_given_a_company_or_branch_that_there_is_no_copy_of_or_be_a_person_that_does_not_exist()
    {
        var (person, companyA, _, _, _) = await WorldAsync();

        StateOf(await SaveRefusedAsync(db => db.UserOrgAccess.Add(UserOrgAccess.ToCompany(person, long.MaxValue)))).ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        StateOf(await SaveRefusedAsync(db => db.UserOrgAccess.Add(UserOrgAccess.ToBranch(person, companyA, long.MaxValue)))).ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        StateOf(await SaveRefusedAsync(db => db.UserOrgAccess.Add(UserOrgAccess.ToCompany(long.MaxValue, companyA)))).ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task A_person_has_a_company_once_and_a_branch_once_and_no_branch_is_one_value_not_many()
    {
        var (person, companyA, branchA, _, _) = await WorldAsync();
        await TestAccounts.GiveAccessAsync(Identity, person, companyA);
        await TestAccounts.GiveAccessAsync(Identity, person, companyA, branchA);

        StateOf(await SaveRefusedAsync(db => db.UserOrgAccess.Add(UserOrgAccess.ToCompany(person, companyA)))).ShouldBe(PostgresErrorCodes.UniqueViolation);
        StateOf(await SaveRefusedAsync(db => db.UserOrgAccess.Add(UserOrgAccess.ToBranch(person, companyA, branchA)))).ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task Access_that_was_taken_away_can_be_given_again_because_only_live_rows_are_counted()
    {
        var (person, companyA, branchA, _, _) = await WorldAsync();
        await TestAccounts.GiveAccessAsync(Identity, person, companyA);
        await TestAccounts.GiveAccessAsync(Identity, person, companyA, branchA);

        await using (var scope = Identity.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.UserOrgAccess.RemoveRange(await db.UserOrgAccess.Where(row => row.UserId == person).ToListAsync(Ct));
            await db.SaveChangesAsync(Ct);
        }

        await TestAccounts.GiveAccessAsync(Identity, person, companyA);
        await TestAccounts.GiveAccessAsync(Identity, person, companyA, branchA);

        (await TestAccounts.ReadAsync(Identity, db => db.UserOrgAccess.CountAsync(row => row.UserId == person, Ct))).ShouldBe(2);
    }

    [Fact]
    public async Task Two_people_may_of_course_have_the_same_company()
    {
        var (person, companyA, _, _, _) = await WorldAsync();
        var other = await TestAccounts.CreateUserAsync(Identity);

        await TestAccounts.GiveAccessAsync(Identity, person, companyA);
        await TestAccounts.GiveAccessAsync(Identity, other.Id, companyA);
    }

    [Fact]
    public async Task A_default_branch_must_belong_to_the_default_company_and_a_default_company_must_have_a_copy()
    {
        var (person, companyA, branchA, _, branchB) = await WorldAsync();

        var otherCompanysBranch = await SaveRefusedAsync(db =>
        {
            var user = db.Users.Single(candidate => candidate.Id == person);
            user.ChangeAccess(companyA, branchB, "x", new { }, new { }).IsSuccess.ShouldBeTrue();
        });
        StateOf(otherCompanysBranch).ShouldBe(PostgresErrorCodes.ForeignKeyViolation);

        var noSuchCompany = await SaveRefusedAsync(db => db.Users.Single(candidate => candidate.Id == person).ChangeAccess(long.MaxValue, null, "x", new { }, new { }));
        StateOf(noSuchCompany).ShouldBe(PostgresErrorCodes.ForeignKeyViolation);

        await using var scope = Identity.CreateAsyncScope();
        var good = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        good.Users.Single(candidate => candidate.Id == person).ChangeAccess(companyA, branchA, "x", new { }, new { }).IsSuccess.ShouldBeTrue();
        await good.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_default_branch_with_no_default_company_is_refused_by_the_database_even_when_written_by_hand()
    {
        var (person, _, branchA, _, _) = await WorldAsync();

        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var refused = await Should.ThrowAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.users SET default_branch_id = {branchA}, default_company_id = NULL WHERE id = {person}", Ct));

        refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
        refused.ConstraintName.ShouldBe("ck_users_default_branch_has_company");
    }

    [Fact]
    public async Task A_branch_copy_cannot_exist_before_the_copy_of_its_company()
    {
        var orphan = await SaveRefusedAsync(db => db.OrgBranches.Add(OrgBranch.CreateCopy(TestAccounts.NewOrgId(), long.MaxValue, "B", "Branch", true, false, TimeProvider.System.GetUtcNow())));

        StateOf(orphan).ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task A_copy_is_never_given_an_id_by_the_platform_it_is_the_sources_id_or_nothing()
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var entity = db.Model.FindEntityType(typeof(OrgCompany))!.FindProperty(nameof(OrgCompany.Id))!;

        entity.ValueGenerated.ShouldBe(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never);

        var id = TestAccounts.NewOrgId();
        db.OrgCompanies.Add(OrgCompany.CreateCopy(id, "ID", "Id test", true, false, TimeProvider.System.GetUtcNow()));
        await db.SaveChangesAsync(Ct);
        (await TestAccounts.ReadAsync(Identity, other => other.OrgCompanies.AsNoTracking().Where(company => company.Id == id).Select(company => company.Id).SingleAsync(Ct))).ShouldBe(id);
    }
}
