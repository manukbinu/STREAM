using CompanyERP.Administration.Application.WorkingContexts;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;

namespace CompanyERP.Administration.Tests.WorkingContexts;

public sealed class WorkingContextResolverTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    // ---- builders -------------------------------------------------------------------------------------------------------------------

    private static BranchScope Branch(long id, bool usable = true) => new(id, usable);

    /// <summary>A company the person is assigned some of the branches of.</summary>
    private static CompanyScope Company(long id, params BranchScope[] branches) => new(id, true, false, branches);

    /// <summary>A company the person is assigned every branch of.</summary>
    private static CompanyScope CompanyAll(long id, params BranchScope[] branches) => new(id, true, true, branches);

    /// <summary>A company that is switched off or deleted.</summary>
    private static CompanyScope Off(long id, params BranchScope[] branches) => new(id, false, false, branches);

    private static CompanyScope OffAll(long id, params BranchScope[] branches) => new(id, false, true, branches);

    private static OrgScope Scope(long? defaultCompany = null, long? defaultBranch = null, bool all = false, params CompanyScope[] companies) =>
        new(all, defaultCompany, defaultBranch, companies);

    private static RememberedContext Row(long company, long? branch, int minutes, long id = 0) => new(company, branch, null, T0.AddMinutes(minutes), id);

    private static readonly IReadOnlyList<RememberedContext> Nothing = [];

    // ---- the company ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_company_used_last_wins_over_the_default_and_over_the_rest()
    {
        var scope = Scope(defaultCompany: 1, companies: [Company(1), Company(2), Company(3)]);

        WorkingContextResolver.ResolveCompany(scope, [Row(2, null, 5), Row(3, null, 9), Row(1, null, 1)]).ShouldBe(3);
    }

    [Fact]
    public void A_tie_in_time_is_settled_by_the_later_row()
    {
        var scope = Scope(companies: [Company(1), Company(2)]);

        WorkingContextResolver.ResolveCompany(scope, [Row(1, null, 5, id: 11), Row(2, null, 5, id: 12)]).ShouldBe(2);
        WorkingContextResolver.ResolveCompany(scope, [Row(2, null, 5, id: 12), Row(1, null, 5, id: 11)]).ShouldBe(2);
    }

    [Fact]
    public void A_company_used_last_that_is_switched_off_is_skipped_for_the_default()
    {
        var scope = Scope(defaultCompany: 1, companies: [Company(1), Off(2)]);

        WorkingContextResolver.ResolveCompany(scope, [Row(2, null, 5)]).ShouldBe(1);
    }

    [Fact]
    public void A_company_used_last_that_the_person_no_longer_has_is_skipped_for_the_default()
    {
        var scope = Scope(defaultCompany: 1, companies: [Company(1), Company(3)]);

        WorkingContextResolver.ResolveCompany(scope, [Row(2, null, 5)]).ShouldBe(1);
    }

    [Fact]
    public void Only_the_latest_row_counts_so_an_older_company_is_not_resurrected()
    {
        // They used 1, then 2; 2 has since been switched off. 1 is still usable, but they had left it: the default decides, then the only company.
        var scope = Scope(defaultCompany: 3, companies: [Company(1), Off(2), Company(3)]);

        WorkingContextResolver.ResolveCompany(scope, [Row(1, null, 1), Row(2, null, 2)]).ShouldBe(3);
    }

    [Fact]
    public void The_default_company_is_used_when_nothing_is_remembered()
    {
        var scope = Scope(defaultCompany: 2, companies: [Company(1), Company(2)]);

        WorkingContextResolver.ResolveCompany(scope, Nothing).ShouldBe(2);
    }

    [Fact]
    public void A_default_company_that_is_not_usable_is_skipped_for_the_only_one()
    {
        var scope = Scope(defaultCompany: 2, companies: [Company(1), Off(2)]);

        WorkingContextResolver.ResolveCompany(scope, Nothing).ShouldBe(1);
    }

    [Fact]
    public void A_default_company_that_is_not_in_the_scope_is_skipped_for_the_only_one()
    {
        var scope = Scope(defaultCompany: 9, companies: [Company(1)]);

        WorkingContextResolver.ResolveCompany(scope, Nothing).ShouldBe(1);
    }

    [Fact]
    public void The_only_company_the_person_can_use_is_chosen_when_nothing_else_decides()
    {
        WorkingContextResolver.ResolveCompany(Scope(companies: [Company(5)]), Nothing).ShouldBe(5);
        WorkingContextResolver.ResolveCompany(Scope(companies: [Company(5), Off(6)]), Nothing).ShouldBe(5, "a company that is switched off is not a choice");
    }

    [Fact]
    public void With_several_companies_and_nothing_to_go_on_none_is_chosen()
    {
        WorkingContextResolver.ResolveCompany(Scope(companies: [Company(1), Company(2)]), Nothing).ShouldBeNull();
    }

    [Fact]
    public void With_no_company_at_all_there_is_none()
    {
        WorkingContextResolver.ResolveCompany(OrgScope.None, Nothing).ShouldBeNull();
        WorkingContextResolver.ResolveCompany(Scope(companies: [Off(1)]), [Row(1, null, 1)]).ShouldBeNull("the only company is switched off");
    }

    // ---- the branch -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_branch_used_last_in_the_company_wins()
    {
        var scope = Scope(defaultCompany: 1, defaultBranch: 10, companies: [Company(1, Branch(10), Branch(11), Branch(12))]);

        WorkingContextResolver.ResolveBranch(scope, 1, [Row(1, 12, 5)]).ShouldBe(12);
    }

    [Fact]
    public void A_remembered_branch_that_is_switched_off_is_skipped_for_the_default()
    {
        var scope = Scope(defaultCompany: 1, defaultBranch: 10, companies: [Company(1, Branch(10), Branch(11, usable: false), Branch(12))]);

        WorkingContextResolver.ResolveBranch(scope, 1, [Row(1, 11, 5)]).ShouldBe(10);
    }

    [Fact]
    public void A_remembered_branch_the_person_no_longer_has_is_skipped_for_the_default()
    {
        var scope = Scope(defaultCompany: 1, defaultBranch: 10, companies: [Company(1, Branch(10), Branch(12))]);

        WorkingContextResolver.ResolveBranch(scope, 1, [Row(1, 11, 5)]).ShouldBe(10);
    }

    [Fact]
    public void A_remembered_choice_of_no_branch_falls_through_to_the_default()
    {
        var scope = Scope(defaultCompany: 1, defaultBranch: 10, companies: [Company(1, Branch(10), Branch(12))]);

        WorkingContextResolver.ResolveBranch(scope, 1, [Row(1, null, 5)]).ShouldBe(10);
    }

    [Fact]
    public void A_branch_remembered_in_another_company_is_never_used_here()
    {
        var scope = Scope(companies: [Company(1, Branch(10), Branch(11)), Company(2, Branch(20), Branch(21))]);

        WorkingContextResolver.ResolveBranch(scope, 2, [Row(1, 10, 5)]).ShouldBeNull();
    }

    [Fact]
    public void The_default_branch_counts_only_in_the_company_it_belongs_to()
    {
        // The default company is 1 with default branch 10. The person is now working in company 2, where there are two branches and 10 is not one of them.
        var scope = Scope(defaultCompany: 1, defaultBranch: 10, companies: [Company(1, Branch(10)), Company(2, Branch(20), Branch(21))]);

        WorkingContextResolver.ResolveBranch(scope, 2, Nothing).ShouldBeNull();
        WorkingContextResolver.ResolveBranch(scope, 1, Nothing).ShouldBe(10);
    }

    [Fact]
    public void A_default_branch_that_is_switched_off_is_skipped_for_the_only_one()
    {
        var scope = Scope(defaultCompany: 1, defaultBranch: 10, companies: [Company(1, Branch(10, usable: false), Branch(11))]);

        WorkingContextResolver.ResolveBranch(scope, 1, Nothing).ShouldBe(11);
    }

    [Fact]
    public void The_only_branch_the_person_can_use_is_chosen_when_nothing_else_decides()
    {
        WorkingContextResolver.ResolveBranch(Scope(companies: [Company(1, Branch(10))]), 1, Nothing).ShouldBe(10);
        WorkingContextResolver.ResolveBranch(Scope(companies: [CompanyAll(1, Branch(10), Branch(11, usable: false))]), 1, Nothing)
            .ShouldBe(10, "a branch that is switched off is not a choice, whether the list is assigned or is every branch");
    }

    [Fact]
    public void With_several_branches_and_nothing_to_go_on_none_is_chosen()
    {
        WorkingContextResolver.ResolveBranch(Scope(companies: [CompanyAll(1, Branch(10), Branch(11))]), 1, Nothing).ShouldBeNull();
    }

    [Fact]
    public void With_no_usable_branch_there_is_none()
    {
        WorkingContextResolver.ResolveBranch(Scope(companies: [CompanyAll(1)]), 1, Nothing).ShouldBeNull();
        WorkingContextResolver.ResolveBranch(Scope(companies: [Company(1, Branch(10, usable: false))]), 1, Nothing).ShouldBeNull();
        WorkingContextResolver.ResolveBranch(Scope(companies: [OffAll(1, Branch(10))]), 1, [Row(1, 10, 1)]).ShouldBeNull("the company itself is not usable");
        WorkingContextResolver.ResolveBranch(OrgScope.None, 1, Nothing).ShouldBeNull();
    }

    // ---- both ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_person_with_a_company_and_a_branch_to_start_in_misses_nothing()
    {
        var scope = Scope(defaultCompany: 1, defaultBranch: 10, companies: [Company(1, Branch(10), Branch(11))]);

        var resolved = WorkingContextResolver.Resolve(scope, Nothing);

        resolved.ShouldBe(new ResolvedContext(1, 10));
        resolved.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void A_person_with_a_company_but_no_branch_is_told_a_branch_is_missing()
    {
        var scope = Scope(companies: [CompanyAll(1, Branch(10), Branch(11))]);

        var resolved = WorkingContextResolver.Resolve(scope, Nothing);

        resolved.CompanyId.ShouldBe(1);
        resolved.BranchId.ShouldBeNull();
        resolved.Missing.ShouldBe([MissingContext.Branch]);
    }

    [Fact]
    public void A_person_with_no_company_is_told_only_that_a_company_is_missing()
    {
        var resolved = WorkingContextResolver.Resolve(Scope(companies: [Company(1), Company(2)]), Nothing);

        resolved.CompanyId.ShouldBeNull();
        resolved.BranchId.ShouldBeNull();
        resolved.Missing.ShouldBe([MissingContext.Company], "with no company there is nothing to say about a branch yet");
    }

    [Fact]
    public void A_person_with_no_access_at_all_gets_nothing()
    {
        var resolved = WorkingContextResolver.Resolve(OrgScope.None, Nothing);

        resolved.ShouldBe(new ResolvedContext(null, null));
        resolved.Missing.ShouldBe([MissingContext.Company]);
    }

    [Fact]
    public void Switching_back_to_a_company_restores_the_branch_used_there()
    {
        var scope = Scope(companies: [CompanyAll(1, Branch(10), Branch(11)), CompanyAll(2, Branch(20), Branch(21))]);
        var remembered = new[] { Row(1, 11, 1), Row(2, 21, 9) };

        // They last used company 2, so that is where they start; asked about company 1 the branch is the one they used there.
        WorkingContextResolver.Resolve(scope, remembered).ShouldBe(new ResolvedContext(2, 21));
        WorkingContextResolver.ResolveBranch(scope, 1, remembered).ShouldBe(11);
    }

    [Fact]
    public void The_words_the_application_switches_on_are_these()
    {
        MissingContext.Company.ShouldBe("company");
        MissingContext.Branch.ShouldBe("branch");
        MissingContext.FinancialPeriod.ShouldBe("financialPeriod");
    }

    // ---- the financial period -----------------------------------------------------------------------------------------------------

    private static readonly DateOnly Today = new(2026, 12, 9);

    private static SelectablePeriod Period(long id, string start, string end, FinancialPeriodStatus status = FinancialPeriodStatus.Open) => new(
        id,
        1000,
        "FY2026",
        "2026",
        $"P{id}",
        $"Period {id}",
        DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
        DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture),
        status);

    /// <summary>Nine months of 2026 (January to September) closed, October Open, November Locked, December Open: today (9 December) is in December.</summary>
    private static readonly SelectablePeriod[] Year =
    [
        Period(1, "2026-01-01", "2026-01-31", FinancialPeriodStatus.Closed),
        Period(2, "2026-02-01", "2026-02-28", FinancialPeriodStatus.Closed),
        Period(10, "2026-10-01", "2026-10-31"),
        Period(11, "2026-11-01", "2026-11-30", FinancialPeriodStatus.Locked),
        Period(12, "2026-12-01", "2026-12-31"),
    ];

    [Fact]
    public void The_period_used_last_in_the_company_wins_even_when_it_is_closed_or_locked_because_it_can_still_be_chosen_to_read()
    {
        WorkingContextResolver.ResolvePeriod(Year, rememberedPeriodId: 2, Today).ShouldBe(2);
        WorkingContextResolver.ResolvePeriod(Year, rememberedPeriodId: 11, Today).ShouldBe(11);
        WorkingContextResolver.ResolvePeriod(Year, rememberedPeriodId: 10, Today).ShouldBe(10, "an Open one that is not today's, as they chose it");
    }

    [Fact]
    public void A_remembered_period_that_can_no_longer_be_chosen_is_skipped_for_the_open_period_that_holds_today()
    {
        // Period 9 is not in the list: it was switched off, deleted, or is a draft, or is another company's.
        WorkingContextResolver.ResolvePeriod(Year, rememberedPeriodId: 9, Today).ShouldBe(12);
    }

    [Fact]
    public void With_nothing_remembered_the_open_period_that_holds_today_is_chosen()
    {
        WorkingContextResolver.ResolvePeriod(Year, null, Today).ShouldBe(12);
        WorkingContextResolver.ResolvePeriod(Year, null, new DateOnly(2026, 10, 31)).ShouldBe(10, "the last day of a period is inside it");
        WorkingContextResolver.ResolvePeriod(Year, null, new DateOnly(2026, 12, 1)).ShouldBe(12, "and so is the first");
    }

    [Fact]
    public void A_closed_period_that_holds_today_is_not_chosen_for_an_open_one()
    {
        // 15 November is in November, which is Locked: the Open period that holds today does not exist, so the latest Open one decides.
        WorkingContextResolver.ResolvePeriod(Year, null, new DateOnly(2026, 11, 15)).ShouldBe(12);
    }

    [Fact]
    public void When_no_open_period_holds_today_the_latest_open_period_is_chosen_whether_today_is_before_or_after_them_all()
    {
        WorkingContextResolver.ResolvePeriod(Year, null, new DateOnly(2025, 6, 1)).ShouldBe(12, "before the whole calendar");
        WorkingContextResolver.ResolvePeriod(Year, null, new DateOnly(2027, 6, 1)).ShouldBe(12, "after it");
        WorkingContextResolver.ResolvePeriod(Year, null, new DateOnly(2026, 5, 1)).ShouldBe(12, "in a gap");
    }

    [Fact]
    public void With_no_open_period_the_latest_one_that_can_be_chosen_is_chosen()
    {
        SelectablePeriod[] closed = [Period(1, "2026-01-01", "2026-01-31", FinancialPeriodStatus.Closed), Period(2, "2026-02-01", "2026-02-28", FinancialPeriodStatus.Locked), Period(3, "2026-03-01", "2026-03-31", FinancialPeriodStatus.Closed)];

        WorkingContextResolver.ResolvePeriod(closed, null, Today).ShouldBe(3);
        WorkingContextResolver.ResolvePeriod(closed, null, new DateOnly(2026, 2, 10)).ShouldBe(3, "today is inside a locked one, which is not an open period");
    }

    [Fact]
    public void Latest_means_the_one_that_starts_last_whatever_order_the_periods_come_in_or_were_made_in()
    {
        SelectablePeriod[] shuffled = [Period(5, "2026-05-01", "2026-05-31"), Period(99, "2026-01-01", "2026-01-31"), Period(7, "2026-07-01", "2026-07-31"), Period(1, "2026-03-01", "2026-03-31")];

        WorkingContextResolver.ResolvePeriod(shuffled, null, new DateOnly(2027, 1, 1)).ShouldBe(7);
        WorkingContextResolver.ResolvePeriod([.. shuffled.Reverse()], null, new DateOnly(2027, 1, 1)).ShouldBe(7);
    }

    [Fact]
    public void A_company_with_no_period_to_choose_gives_none()
    {
        WorkingContextResolver.ResolvePeriod([], null, Today).ShouldBeNull();
        WorkingContextResolver.ResolvePeriod([], 12, Today).ShouldBeNull("what was remembered is gone");
    }

    [Fact]
    public void A_company_with_no_period_to_choose_has_nothing_missing_and_one_that_has_some_but_settled_on_none_would_have_it_named()
    {
        new ResolvedContext(1, 10, null, PeriodsAvailable: false).Missing.ShouldBeEmpty("there is nothing to choose");
        new ResolvedContext(1, 10, 12, PeriodsAvailable: true).Missing.ShouldBeEmpty();
        new ResolvedContext(1, 10, null, PeriodsAvailable: true).Missing.ShouldBe([MissingContext.FinancialPeriod]);
        new ResolvedContext(1, null, null, PeriodsAvailable: true).Missing.ShouldBe([MissingContext.Branch, MissingContext.FinancialPeriod], "the branch first, as the header asks in order");
        new ResolvedContext(null, null, null, PeriodsAvailable: true).Missing.ShouldBe([MissingContext.Company], "with no company there is nothing to say about a branch or a period yet");
    }
}
