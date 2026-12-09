using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Persistence.Tests.Support;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Persistence.Tests;

/// <summary>Company and branch isolation: the query filters on reads, the write guard on writes, and the three-state context.</summary>
[Collection(PersistenceGroup.Name)]
public sealed class OrgScopeTests(PersistenceFixture fixture) : IAsyncLifetime
{
    public ValueTask InitializeAsync() => new(fixture.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static bool IsOrgContextNotSet(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is OrgContextNotSetException)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Two companies, two customers each; company 1 also has tickets in branch 10, in branch 11 and company-wide.</summary>
    private async Task<(long Own, long Foreign)> SeedAsync()
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var db = PersistenceFixture.Db(scope);

        var own = new Customer { Name = "own", CompanyId = 1 };
        var foreign = new Customer { Name = "foreign", CompanyId = 2 };
        db.Customers.AddRange(own, foreign, new Customer { Name = "own-2", CompanyId = 1 }, new Customer { Name = "foreign-2", CompanyId = 2 });

        db.Tickets.AddRange(
            new Ticket { Subject = "branch-10", CompanyId = 1, BranchId = 10 },
            new Ticket { Subject = "branch-11", CompanyId = 1, BranchId = 11 },
            new Ticket { Subject = "company-wide", CompanyId = 1, BranchId = null },
            new Ticket { Subject = "other-company", CompanyId = 2, BranchId = 10 });

        await db.SaveChangesAsync(Ct);
        return (own.Id, foreign.Id);
    }

    // ---- Reads ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reading_company_data_with_no_context_set_fails_loudly()
    {
        await SeedAsync();

        await using var scope = fixture.NewScope();

        var failure = await Should.ThrowAsync<Exception>(async () => await PersistenceFixture.Db(scope).Customers.ToListAsync(Ct));

        IsOrgContextNotSet(failure).ShouldBeTrue("an unset context must throw, not return nothing or everything");
    }

    [Fact]
    public async Task A_company_sees_only_its_own_rows()
    {
        await SeedAsync();

        await using var company1 = fixture.NewScope(org => org.SetScoped(1));
        await using var company2 = fixture.NewScope(org => org.SetScoped(2));

        (await PersistenceFixture.Db(company1).Customers.Select(c => c.Name).OrderBy(n => n).ToListAsync(Ct)).ShouldBe(["own", "own-2"]);
        (await PersistenceFixture.Db(company2).Customers.Select(c => c.Name).OrderBy(n => n).ToListAsync(Ct)).ShouldBe(["foreign", "foreign-2"]);
    }

    [Fact]
    public async Task System_scope_sees_every_company()
    {
        await SeedAsync();

        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));

        (await PersistenceFixture.Db(scope).Customers.CountAsync(Ct)).ShouldBe(4);
    }

    [Fact]
    public async Task Including_deleted_rows_does_not_lift_company_isolation()
    {
        var (own, foreign) = await SeedAsync();

        await using (var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator)))
        {
            var db = PersistenceFixture.Db(scope);
            db.Customers.RemoveRange(await db.Customers.Where(c => c.Id == own || c.Id == foreign).ToListAsync(Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using var company1 = fixture.NewScope(org => org.SetScoped(1));
        var visible = await PersistenceFixture.Db(company1).Customers.IncludeDeleted().Select(c => c.Id).ToListAsync(Ct);

        visible.ShouldContain(own, "its own deleted row is included");
        visible.ShouldNotContain(foreign, "another company's row stays hidden even when deleted rows are included");
    }

    [Fact]
    public async Task Branch_scope_shows_that_branch_and_company_wide_rows_but_never_another_branch()
    {
        await SeedAsync();

        await using var branch10 = fixture.NewScope(org => org.SetScoped(1, branchId: 10));
        await using var allBranches = fixture.NewScope(org => org.SetScoped(1, branchId: null));

        (await PersistenceFixture.Db(branch10).Tickets.Select(t => t.Subject).OrderBy(s => s).ToListAsync(Ct))
            .ShouldBe(["branch-10", "company-wide"]);

        (await PersistenceFixture.Db(allBranches).Tickets.Select(t => t.Subject).OrderBy(s => s).ToListAsync(Ct))
            .ShouldBe(["branch-10", "branch-11", "company-wide"]);
    }

    // ---- Writes -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_row_is_stamped_with_the_active_company_and_branch()
    {
        await using var scope = fixture.NewScope(org => org.SetScoped(1, branchId: 10));
        var db = PersistenceFixture.Db(scope);
        var customer = new Customer { Name = "new" };
        var ticket = new Ticket { Subject = "new" };
        db.Customers.Add(customer);
        db.Tickets.Add(ticket);

        await db.SaveChangesAsync(Ct);

        customer.CompanyId.ShouldBe(1);
        ticket.CompanyId.ShouldBe(1);
        ticket.BranchId.ShouldBe(10);
    }

    [Fact]
    public async Task A_new_row_naming_another_company_is_refused()
    {
        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var db = PersistenceFixture.Db(scope);
        db.Customers.Add(new Customer { Name = "smuggled", CompanyId = 2 });

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_new_row_naming_another_branch_than_the_active_one_is_refused()
    {
        await using var scope = fixture.NewScope(org => org.SetScoped(1, branchId: 10));
        var db = PersistenceFixture.Db(scope);
        db.Tickets.Add(new Ticket { Subject = "x", BranchId = 11 });

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Writing_company_data_with_no_context_set_fails_loudly()
    {
        await using var scope = fixture.NewScope();
        var db = PersistenceFixture.Db(scope);
        db.Customers.Add(new Customer { Name = "orphan", CompanyId = 1 });

        await Should.ThrowAsync<OrgContextNotSetException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_row_of_another_company_can_neither_be_changed_nor_deleted()
    {
        var (_, foreign) = await SeedAsync();

        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var db = PersistenceFixture.Db(scope);

        // A stub that points at a row of company 2, as a forged request might.
        var stub = new Customer { Name = "hijacked", CompanyId = 2 }.WithId(foreign);
        db.Attach(stub).State = EntityState.Modified;

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));

        db.ChangeTracker.Clear();
        var forgedDelete = new Customer { Name = "x", CompanyId = 2 }.WithId(foreign);
        db.Attach(forgedDelete);
        db.Customers.Remove(forgedDelete);

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task The_company_of_an_existing_row_can_never_be_edited()
    {
        var (own, _) = await SeedAsync();

        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var db = PersistenceFixture.Db(scope);
        var customer = await db.Customers.SingleAsync(c => c.Id == own, Ct);

        customer.CompanyId = 2;

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task System_scope_may_write_across_companies_because_it_states_a_reason()
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var db = PersistenceFixture.Db(scope);
        db.Customers.AddRange(new Customer { Name = "a", CompanyId = 1 }, new Customer { Name = "b", CompanyId = 2 });

        (await db.SaveChangesAsync(Ct)).ShouldBeGreaterThanOrEqualTo(2);
    }

    // ---- The context itself -----------------------------------------------------------------------------------------------

    [Fact]
    public void A_system_scope_needs_an_allow_listed_reason()
    {
        var context = new OrgContext();

        Should.Throw<ArgumentException>(() => context.SetSystem("because i said so"));

        context.SetSystem(SystemScopeReasons.OutboxDispatcher);
        context.Kind.ShouldBe(OrgScopeKind.System);
        context.SystemReason.ShouldBe(SystemScopeReasons.OutboxDispatcher);
    }

    [Fact]
    public void A_new_context_is_unset_and_scoping_replaces_a_system_scope()
    {
        var context = new OrgContext();
        context.Kind.ShouldBe(OrgScopeKind.Unset);

        context.SetSystem(SystemScopeReasons.Migrator);
        context.SetScoped(5, 6);

        context.Kind.ShouldBe(OrgScopeKind.Scoped);
        context.CompanyId.ShouldBe(5);
        context.BranchId.ShouldBe(6);
        context.SystemReason.ShouldBeNull();
    }
}
