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

    /// <summary>Two companies, two customers each; company 1 has branches 10 and 11, company 2 has branch 20, each with a ticket.</summary>
    private async Task<(long Own, long Foreign)> SeedAsync()
    {
        await fixture.AddBranchesAsync((1, 10), (1, 11), (2, 20));

        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var db = PersistenceFixture.Db(scope);

        var own = new Customer { Name = "own" }.InCompany(1);
        var foreign = new Customer { Name = "foreign" }.InCompany(2);
        db.Customers.AddRange(own, foreign, new Customer { Name = "own-2" }.InCompany(1), new Customer { Name = "foreign-2" }.InCompany(2));

        db.Tickets.AddRange(
            new Ticket { Subject = "branch-10" }.In(1, 10),
            new Ticket { Subject = "branch-11" }.In(1, 11),
            new Ticket { Subject = "other-company" }.In(2, 20));

        await db.SaveChangesAsync(Ct);
        return (own.Id, foreign.Id);
    }

    private async Task<List<string>> TicketsSeenAsync(Action<OrgContext> org)
    {
        await using var scope = fixture.NewScope(org);
        return await PersistenceFixture.Db(scope).Tickets.Select(t => t.Subject).OrderBy(s => s).ToListAsync(Ct);
    }

    // ---- Reads: company ---------------------------------------------------------------------------------------------------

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
    public async Task System_scope_sees_every_company_and_every_branch()
    {
        await SeedAsync();

        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));

        (await PersistenceFixture.Db(scope).Customers.CountAsync(Ct)).ShouldBe(4);
        (await PersistenceFixture.Db(scope).Tickets.CountAsync(Ct)).ShouldBe(3);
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

    // ---- Reads: branch ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_selected_branch_shows_only_that_branch()
    {
        await SeedAsync();

        (await TicketsSeenAsync(org => org.SetScoped(1, branchId: 10))).ShouldBe(["branch-10"]);
        (await TicketsSeenAsync(org => org.SetScoped(1, branchId: 11, branches: BranchAccess.Only([10, 11])))).ShouldBe(["branch-11"]);
    }

    [Fact]
    public async Task With_no_branch_selected_a_user_sees_only_the_branches_they_may_use()
    {
        await SeedAsync();

        (await TicketsSeenAsync(org => org.SetScoped(1, branches: BranchAccess.Only([10])))).ShouldBe(["branch-10"]);
        (await TicketsSeenAsync(org => org.SetScoped(1, branches: BranchAccess.Only([11, 10])))).ShouldBe(["branch-10", "branch-11"]);
        (await TicketsSeenAsync(org => org.SetScoped(1, branches: BranchAccess.All))).ShouldBe(["branch-10", "branch-11"]);
        (await TicketsSeenAsync(org => org.SetScoped(1, branches: BranchAccess.None))).ShouldBeEmpty("a user with no branch sees no branch data");
    }

    [Fact]
    public async Task A_branch_of_another_company_is_never_visible_even_with_access_to_every_branch()
    {
        await SeedAsync();

        (await TicketsSeenAsync(org => org.SetScoped(2, branches: BranchAccess.All))).ShouldBe(["other-company"]);
        (await TicketsSeenAsync(org => org.SetScoped(1, branches: BranchAccess.Only([20])))).ShouldBeEmpty("branch 20 belongs to company 2, whatever the access list says");
    }

    [Fact]
    public async Task With_no_branch_selected_and_no_access_stated_branch_data_is_refused_not_guessed()
    {
        await SeedAsync();

        await using var scope = fixture.NewScope(org => org.SetScoped(1));

        var failure = await Should.ThrowAsync<Exception>(async () => await PersistenceFixture.Db(scope).Tickets.ToListAsync(Ct));

        IsOrgContextNotSet(failure).ShouldBeTrue("returning everything would leak and returning nothing would hide the problem");
    }

    [Fact]
    public async Task Company_data_needs_no_branch_at_all()
    {
        await SeedAsync();

        await using var scope = fixture.NewScope(org => org.SetScoped(1));

        (await PersistenceFixture.Db(scope).Customers.CountAsync(Ct)).ShouldBe(2);
    }

    // ---- Writes -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_row_is_stamped_with_the_active_company_and_branch()
    {
        await fixture.AddBranchesAsync((1, 10));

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
        db.Customers.Add(new Customer { Name = "smuggled" }.InCompany(2));

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    // ---- A company's own first rows ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_company_wide_row_naming_a_company_made_in_the_same_save_is_let_through_whoever_is_working_where()
    {
        foreach (var working in new Action<OrgContext>[] { org => org.SetScoped(1), org => org.SetScoped(7) })
        {
            await fixture.ResetAsync();
            await using var scope = fixture.NewScope(working);
            var db = PersistenceFixture.Db(scope);

            var company = new TestCompany { Name = "New company" };
            db.Companies.Add(company);
            db.Customers.Add(new Customer { Name = "its first row" }.InCompany(company.Id));
            await db.SaveChangesAsync(Ct);

            (await db.Customers.IgnoreQueryFilters([ErpFilters.Company]).Where(c => c.CompanyId == company.Id).CountAsync(Ct)).ShouldBe(1);
        }
    }

    [Fact]
    public async Task Thousands_of_rows_naming_the_company_made_in_the_same_save_are_saved_in_one_go_and_each_is_judged_without_looking_at_all_the_others()
    {
        // The guard once asked the tracker, for every new row, whether the company it names is one of those being made: the more rows, the longer each took, so a load of tens of
        // thousands of rows (an approved vendor list) took longer than a request may. The companies made in the save are found once.
        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var db = PersistenceFixture.Db(scope);
        var company = new TestCompany { Name = "New company" };
        db.Companies.Add(company);
        db.Customers.AddRange(Enumerable.Range(0, 30_000).Select(number => new Customer { Name = $"row {number}" }.InCompany(company.Id)));

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        await db.SaveChangesAsync(Ct);

        System.Diagnostics.Stopwatch.GetElapsedTime(started).ShouldBeLessThan(TimeSpan.FromSeconds(120), "the guard once took about twenty seconds for eight thousand rows, and the time grew with the square of the rows: four minutes for thirty thousand");
        (await db.Customers.IgnoreQueryFilters([ErpFilters.Company]).Where(c => c.CompanyId == company.Id).CountAsync(Ct)).ShouldBe(30_000);
    }

    [Fact]
    public async Task It_is_let_through_with_no_working_company_at_all_which_is_how_a_company_is_made()
    {
        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var db = PersistenceFixture.Db(scope);
        var company = new TestCompany { Name = "New company" };
        db.Companies.Add(company);
        db.Customers.Add(new Customer { Name = "its first row" }.InCompany(company.Id));
        await db.SaveChangesAsync(Ct);

        await using var unset = fixture.NewScope();
        var other = PersistenceFixture.Db(unset);
        var second = new TestCompany { Name = "Another new company" };
        other.Companies.Add(second);
        other.Customers.Add(new Customer { Name = "its first row" }.InCompany(second.Id));

        await other.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_row_naming_a_company_that_already_exists_is_still_refused_though_a_company_is_made_beside_it()
    {
        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var db = PersistenceFixture.Db(scope);
        db.Companies.Add(new TestCompany { Name = "New company" });
        db.Customers.Add(new Customer { Name = "smuggled" }.InCompany(2));

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_row_naming_a_company_made_in_an_earlier_save_is_refused_because_it_is_not_new_any_more()
    {
        long made;
        await using (var first = fixture.NewScope(org => org.SetScoped(1)))
        {
            var db = PersistenceFixture.Db(first);
            var company = new TestCompany { Name = "Made before" };
            db.Companies.Add(company);
            await db.SaveChangesAsync(Ct);
            made = company.Id;
        }

        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var later = PersistenceFixture.Db(scope);
        later.Customers.Add(new Customer { Name = "late" }.InCompany(made));

        await Should.ThrowAsync<OrgScopeViolationException>(() => later.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_row_of_a_branch_is_never_let_through_this_way_because_it_needs_its_branch_to_be_selected()
    {
        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var db = PersistenceFixture.Db(scope);
        var company = new TestCompany { Name = "New company" };
        db.Companies.Add(company);
        db.Tickets.Add(new Ticket { Subject = "its first ticket" }.In(company.Id, 10));

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_row_with_no_company_named_is_stamped_as_ever_and_not_mistaken_for_one_of_the_new_company()
    {
        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var db = PersistenceFixture.Db(scope);
        db.Companies.Add(new TestCompany { Name = "New company" });
        var plain = new Customer { Name = "plain" };
        db.Customers.Add(plain);

        await db.SaveChangesAsync(Ct);

        plain.CompanyId.ShouldBe(1, "it was stamped with the company the person works in");
    }

    [Fact]
    public async Task A_new_row_naming_another_branch_than_the_selected_one_is_refused()
    {
        await fixture.AddBranchesAsync((1, 10), (1, 11));

        await using var scope = fixture.NewScope(org => org.SetScoped(1, branchId: 10));
        var db = PersistenceFixture.Db(scope);
        db.Tickets.Add(new Ticket { Subject = "x" }.In(1, 11));

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_new_branch_row_needs_a_selected_branch_even_when_the_user_may_use_every_branch()
    {
        await fixture.AddBranchesAsync((1, 10));

        await using var scope = fixture.NewScope(org => org.SetScoped(1, branches: BranchAccess.All));
        var db = PersistenceFixture.Db(scope);
        db.Tickets.Add(new Ticket { Subject = "which branch?" });

        await Should.ThrowAsync<OrgContextNotSetException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Writing_company_data_with_no_context_set_fails_loudly()
    {
        await using var scope = fixture.NewScope();
        var db = PersistenceFixture.Db(scope);
        db.Customers.Add(new Customer { Name = "orphan" }.InCompany(1));

        await Should.ThrowAsync<OrgContextNotSetException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_row_of_another_company_can_neither_be_changed_nor_deleted()
    {
        var (_, foreign) = await SeedAsync();

        await using var scope = fixture.NewScope(org => org.SetScoped(1));
        var db = PersistenceFixture.Db(scope);

        // A stub that points at a row of company 2, as a forged request might.
        var stub = new Customer { Name = "hijacked" }.InCompany(2).WithId(foreign);
        db.Attach(stub).State = EntityState.Modified;

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));

        db.ChangeTracker.Clear();
        var forgedDelete = new Customer { Name = "x" }.InCompany(2).WithId(foreign);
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

        db.Entry(customer).Property(nameof(Customer.CompanyId)).CurrentValue = 2L;

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_row_of_a_branch_the_user_may_not_use_can_neither_be_changed_nor_deleted()
    {
        await SeedAsync();

        // With no branch selected, the list of branches the user may use decides.
        await using (var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck)))
        {
            var ids = await PersistenceFixture.Db(scope).Tickets.Where(t => t.Subject == "branch-11").Select(t => t.Id).ToListAsync(Ct);
            ids.Count.ShouldBe(1);
        }

        await using var other = fixture.NewScope(org => org.SetScoped(1, branches: BranchAccess.Only([10, 11])));
        var otherDb = PersistenceFixture.Db(other);
        var ticket = await otherDb.Tickets.SingleAsync(t => t.Subject == "branch-11", Ct);

        // The same row, seen by someone who may use branch 10 only (a stub, as a forged request would send it).
        await using var narrow = fixture.NewScope(org => org.SetScoped(1, branches: BranchAccess.Only([10])));
        var narrowDb = PersistenceFixture.Db(narrow);
        var stub = new Ticket { Subject = "hijacked" }.In(1, 11);
        typeof(Ticket).GetProperty(nameof(Ticket.Id))!.SetValue(stub, ticket.Id);
        narrowDb.Attach(stub).State = EntityState.Modified;

        await Should.ThrowAsync<OrgScopeViolationException>(() => narrowDb.SaveChangesAsync(Ct));

        narrowDb.ChangeTracker.Clear();
        narrowDb.Attach(stub);
        narrowDb.Tickets.Remove(stub);

        await Should.ThrowAsync<OrgScopeViolationException>(() => narrowDb.SaveChangesAsync(Ct));

        // With a branch selected, the selected branch decides: the ticket of branch 11 is not branch 10's to change.
        await using var selected = fixture.NewScope(org => org.SetScoped(1, branchId: 10));
        var selectedDb = PersistenceFixture.Db(selected);
        selectedDb.Attach(stub).State = EntityState.Modified;

        await Should.ThrowAsync<OrgScopeViolationException>(() => selectedDb.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_branch_row_can_be_changed_by_a_user_who_may_use_its_branch_with_none_selected()
    {
        await SeedAsync();

        await using var scope = fixture.NewScope(org => org.SetScoped(1, branches: BranchAccess.Only([10])));
        var db = PersistenceFixture.Db(scope);
        var ticket = await db.Tickets.SingleAsync(t => t.Subject == "branch-10", Ct);

        ticket.Subject = "renamed";

        (await db.SaveChangesAsync(Ct)).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task The_branch_of_an_existing_row_can_never_be_edited()
    {
        await SeedAsync();

        await using var scope = fixture.NewScope(org => org.SetScoped(1, branches: BranchAccess.All));
        var db = PersistenceFixture.Db(scope);
        var ticket = await db.Tickets.SingleAsync(t => t.Subject == "branch-10", Ct);

        db.Entry(ticket).Property(nameof(Ticket.BranchId)).CurrentValue = 11L;

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task System_scope_may_write_across_companies_because_it_states_a_reason()
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var db = PersistenceFixture.Db(scope);
        db.Customers.AddRange(new Customer { Name = "a" }.InCompany(1), new Customer { Name = "b" }.InCompany(2));

        (await db.SaveChangesAsync(Ct)).ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task A_background_job_must_name_where_what_it_creates_belongs()
    {
        await fixture.AddBranchesAsync((1, 10));

        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var db = PersistenceFixture.Db(scope);

        db.Customers.Add(new Customer { Name = "whose?" });
        var noCompany = await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
        noCompany.Message.ShouldContain("company");

        db.ChangeTracker.Clear();
        db.Tickets.Add(new Ticket { Subject = "where?" }.In(1, 0));
        var noBranch = await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
        noBranch.Message.ShouldContain("branch");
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
        context.SetScoped(5, 6, 7, BranchAccess.Only([6, 8]));

        context.Kind.ShouldBe(OrgScopeKind.Scoped);
        context.CompanyId.ShouldBe(5);
        context.BranchId.ShouldBe(6);
        context.FinancialPeriodId.ShouldBe(7);
        context.BranchAccess!.Allows(8).ShouldBeTrue();
        context.SystemReason.ShouldBeNull();

        context.SetSystem(SystemScopeReasons.HealthCheck);
        context.FinancialPeriodId.ShouldBeNull("a system scope carries nothing of the previous working context");
        context.BranchAccess.ShouldBeNull();
    }

    [Fact]
    public void A_selected_branch_must_be_one_the_user_may_use()
    {
        var context = new OrgContext();

        Should.Throw<ArgumentException>(() => context.SetScoped(1, branchId: 11, branches: BranchAccess.Only([10])));
        Should.Throw<ArgumentException>(() => context.SetScoped(1, branchId: 10, branches: BranchAccess.None));

        context.SetScoped(1, branchId: 10, branches: BranchAccess.All);
        context.BranchId.ShouldBe(10);
    }

    [Fact]
    public void Branch_access_is_a_set_of_ids_or_everything_or_nothing()
    {
        BranchAccess.All.Allows(long.MaxValue).ShouldBeTrue("every branch, including ones created later");
        BranchAccess.All.IsAll.ShouldBeTrue();

        BranchAccess.None.Allows(1).ShouldBeFalse();
        BranchAccess.Only([]).ShouldBeSameAs(BranchAccess.None);

        var some = BranchAccess.Only([30, 10, 20, 10]);
        some.ToArray().ShouldBe([10, 20, 30], "sorted, without duplicates");
        some.Allows(20).ShouldBeTrue();
        some.Allows(25).ShouldBeFalse();
        some.IsAll.ShouldBeFalse();
    }
}
