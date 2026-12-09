using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.DbMigrator;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Every company for the people who must have it, and only them: the development and test command can give it (<c>create-user --all-companies</c>), the seed gives it to the
/// bootstrap administrator, and nothing a request can do ever does.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ScopeCreateUserCommandTests(PlatformFixture platform)
{
    private const string Password = "a-good-password-for-the-flag-1";

    private IServiceProvider Identity => platform.Identity.Services;

    private static string NewName() => $"ac-{Guid.NewGuid():N}";

    private static IConfiguration TestOwner() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MainOwner"] = TestDatabases.ConnectionString(DatabaseRoles.MainOwner, "mainDB") })
        .Build();

    private static Func<string, string?> Env(string? password) => name => name == CreateUserCommand.PasswordVariable ? password : null;

    private static async Task<(int Exit, string Out, string Error)> RunAsync(string[] args, string? password = Password)
    {
        await TestDatabases.EnsureMigratedAsync();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = await CreateUserCommand.RunAsync(args, Env(password), output, error, TestOwner(), Ct);
        return (exit, output.ToString(), error.ToString());
    }

    private Task<bool> HasAllCompaniesAsync(string username) =>
        TestAccounts.ReadAsync(Identity, db => db.Users.AsNoTracking().Where(user => user.Username == username).Select(user => user.HasAllCompaniesAccess).SingleAsync(Ct));

    // --- the command line -------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_flag_is_read_and_is_off_unless_given()
    {
        var (given, problem) = CreateUserCommand.Parse(["--username", "ada", "--all-companies", "--test"]);
        problem.ShouldBeNull();
        given!.AllCompanies.ShouldBeTrue();

        CreateUserCommand.Parse(["--username", "ada"]).Arguments!.AllCompanies.ShouldBeFalse();
        CreateUserCommand.Parse(["--all-companies", "--username", "ada"]).Arguments!.AllCompanies.ShouldBeTrue("in any place on the line");
    }

    [Fact]
    public void The_flag_takes_no_value_so_a_word_after_it_is_the_next_argument_and_a_wrong_one_is_refused()
    {
        var (arguments, problem) = CreateUserCommand.Parse(["--username", "ada", "--all-companies", "yes"]);

        arguments.ShouldBeNull();
        problem.ShouldBe("Unknown argument 'yes'.");
    }

    // --- the command, run ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task With_the_flag_the_person_may_use_every_company_and_the_output_is_still_one_line_without_the_password()
    {
        var username = NewName();

        var (exit, output, error) = await RunAsync(["--username", username, "--all-companies", "--test"]);

        exit.ShouldBe(0, error);
        output.ShouldBe($"created user '{username}'{Environment.NewLine}");
        (output + error).ShouldNotContain(Password);
        (await HasAllCompaniesAsync(username)).ShouldBeTrue();
    }

    [Fact]
    public async Task Without_the_flag_the_person_has_no_company_at_all()
    {
        var username = NewName();

        (await RunAsync(["--username", username, "--test"])).Exit.ShouldBe(0);

        (await HasAllCompaniesAsync(username)).ShouldBeFalse();
    }

    [Fact]
    public async Task Every_company_is_only_ever_added_a_second_run_with_the_flag_gives_it_and_one_without_leaves_it()
    {
        var username = NewName();
        (await RunAsync(["--username", username, "--test"])).Exit.ShouldBe(0);

        (await RunAsync(["--username", username, "--all-companies", "--test"])).Out.ShouldBe($"updated user '{username}'{Environment.NewLine}");
        (await HasAllCompaniesAsync(username)).ShouldBeTrue();

        (await RunAsync(["--username", username, "--test"])).Exit.ShouldBe(0);
        (await HasAllCompaniesAsync(username)).ShouldBeTrue("never taken away by running it again");
    }

    [Fact]
    public async Task The_person_made_with_the_flag_has_the_flag_in_their_snapshot_and_may_work_in_a_company_made_afterwards()
    {
        var username = NewName();
        (await RunAsync(["--username", username, "--all-companies", "--role", "system-administrator", "--test"])).Exit.ShouldBe(0);
        var id = await TestAccounts.ReadAsync(Identity, db => db.Users.Where(user => user.Username == username).Select(user => user.Id).SingleAsync(Ct));
        var company = await TestAccounts.CreateCompanyAsync(platform);

        var scope = (await TestAccounts.SnapshotOfAsync(platform, id)).GetProperty("scope");

        scope.GetProperty("allCompanies").GetBoolean().ShouldBeTrue();
        scope.GetProperty("companies").EnumerateArray().Select(entry => entry.GetProperty("companyId").GetInt64()).ShouldContain(company);
    }

    [Fact]
    public void The_request_to_make_a_person_never_prints_the_password_even_with_the_flag()
    {
        new NewUserRequest("ada", "hunter2-hunter2", AllCompanies: true).ToString().ShouldNotContain("hunter2");
    }

    // --- the bootstrap administrator ---------------------------------------------------------------------------------------------------------------------------

    /// <summary>Runs the administrator seed against the real test database, in a transaction that is never committed, so what it does is seen and never kept.</summary>
    private async Task<T> SeedAsync<T>(string adminUsername, Func<IdentityDbContext, Task<T>> afterwards, Func<IdentityDbContext, Task>? before = null)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);

        if (before is not null)
        {
            await before(db);
        }

        await IdentitySeed.SeedAdministratorAsync(
            db,
            scope.ServiceProvider.GetRequiredService<IPasswordService>(),
            scope.ServiceProvider.GetRequiredService<AuthSettings>(),
            new BootstrapOptions { AdminUsername = adminUsername },
            NullLogger.Instance,
            Ct);

        db.ChangeTracker.Clear();
        var result = await afterwards(db);
        await transaction.RollbackAsync(Ct);
        return result;
    }

    [Fact]
    public async Task An_administrator_made_before_companies_existed_is_given_every_company_when_the_seed_next_runs()
    {
        var existing = await TestAccounts.CreateUserAsync(Identity, roleCodes: "system-administrator");

        var granted = await SeedAsync(existing.Username, db => db.Users.AsNoTracking().Where(user => user.Id == existing.Id).Select(user => user.HasAllCompaniesAccess).SingleAsync(Ct));

        granted.ShouldBeTrue();
        (await HasAllCompaniesAsync(existing.Username)).ShouldBeFalse("this test's own run is never kept");
    }

    [Fact]
    public async Task Running_the_seed_again_changes_nothing()
    {
        var existing = await TestAccounts.CreateUserAsync(Identity, roleCodes: "system-administrator");

        var modified = await SeedTwiceAsync(existing);

        modified.First.ShouldNotBeNull();
        modified.Second.ShouldBe(modified.First, "the second run wrote nothing");
    }

    private async Task<(DateTimeOffset? First, DateTimeOffset? Second)> SeedTwiceAsync(TestUser existing)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);

        async Task RunAsync() => await IdentitySeed.SeedAdministratorAsync(
            db,
            scope.ServiceProvider.GetRequiredService<IPasswordService>(),
            scope.ServiceProvider.GetRequiredService<AuthSettings>(),
            new BootstrapOptions { AdminUsername = existing.Username },
            NullLogger.Instance,
            Ct);

        await RunAsync();
        var first = await db.Users.AsNoTracking().Where(user => user.Id == existing.Id).Select(user => user.ModifiedAt).SingleAsync(Ct);
        await RunAsync();
        var second = await db.Users.AsNoTracking().Where(user => user.Id == existing.Id).Select(user => user.ModifiedAt).SingleAsync(Ct);

        await transaction.RollbackAsync(Ct);
        return (first, second);
    }

    [Fact]
    public async Task An_account_with_the_name_that_is_not_an_administrator_is_not_given_every_company()
    {
        var ordinary = await TestAccounts.CreateUserAsync(Identity);

        var granted = await SeedAsync(ordinary.Username, db => db.Users.AsNoTracking().Where(user => user.Id == ordinary.Id).Select(user => user.HasAllCompaniesAccess).SingleAsync(Ct));

        granted.ShouldBeFalse();
    }

    [Fact]
    public async Task When_the_named_account_does_not_exist_but_others_do_nothing_is_made_and_no_password_is_needed()
    {
        var name = NewName();

        var made = await SeedAsync(name, db => db.Users.AnyAsync(user => user.Username == name, Ct));

        made.ShouldBeFalse("an administrator is only ever made when nobody else exists");
    }

    [Fact]
    public void The_administrator_is_made_with_every_company_and_must_choose_a_password()
    {
        var made = IdentitySeed.NewAdministrator(new BootstrapOptions { AdminUsername = "root", AdminDisplayName = "Root" }, "a-hash");

        made.HasAllCompaniesAccess.ShouldBeTrue();
        made.MustChangePassword.ShouldBeTrue();
        made.Username.ShouldBe("root");
        made.PasswordHash.ShouldBe("a-hash");
        made.IsActive.ShouldBeTrue();
    }
}
