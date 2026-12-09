using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Organization;

namespace CompanyERP.Identity.Tests.Organization;

/// <summary>
/// Where a person may work, worked out from what Identity knows. Every rule of the scope in the security snapshot is one of these tests: the answer is what every
/// service enforces, so it is checked without a database and from every side.
/// </summary>
public sealed class OrgScopeBuilderTests
{
    // Company 10 has branches 101 (on), 102 (switched off) and 103 (deleted at its source); company 20 has 201; company 30 has none;
    // company 40 is switched off and company 50 deleted at its source.
    private static readonly ScopeCompany[] Companies =
    [
        new(10, IsActive: true, IsSourceDeleted: false),
        new(20, IsActive: true, IsSourceDeleted: false),
        new(30, IsActive: true, IsSourceDeleted: false),
        new(40, IsActive: false, IsSourceDeleted: false),
        new(50, IsActive: true, IsSourceDeleted: true),
    ];

    private static readonly ScopeBranch[] Branches =
    [
        new(101, 10, IsActive: true, IsSourceDeleted: false),
        new(102, 10, IsActive: false, IsSourceDeleted: false),
        new(103, 10, IsActive: true, IsSourceDeleted: true),
        new(201, 20, IsActive: true, IsSourceDeleted: false),
        new(401, 40, IsActive: true, IsSourceDeleted: false),
        new(501, 50, IsActive: true, IsSourceDeleted: false),
    ];

    private static OrgScope Build(
        ScopeUser? user = null,
        IEnumerable<ScopeAccess>? access = null,
        IEnumerable<ScopeCompany>? companies = null,
        IEnumerable<ScopeBranch>? branches = null) =>
        OrgScopeBuilder.Build(user ?? new ScopeUser(false, null, null), companies ?? Companies, branches ?? Branches, access ?? []);

    private static string Describe(OrgScope scope) =>
        string.Join(
            " | ",
            scope.Companies.Select(company =>
                $"{company.CompanyId}{(company.IsUsable ? string.Empty : "!")}{(company.AllBranches ? "*" : string.Empty)}[{string.Join(",", company.Branches.Select(branch => $"{branch.BranchId}{(branch.IsUsable ? string.Empty : "!")}"))}]"));

    // --- no access ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_person_with_no_access_has_no_company_at_all()
    {
        var scope = Build();

        scope.AllCompanies.ShouldBeFalse();
        scope.Companies.ShouldBeEmpty();
        scope.DefaultCompanyId.ShouldBeNull();
        scope.DefaultBranchId.ShouldBeNull();
        scope.CanUseCompany(10).ShouldBeFalse();
    }

    // --- everything ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_person_with_all_companies_has_every_company_each_with_every_branch_and_the_flag()
    {
        var scope = Build(new ScopeUser(true, null, null));

        scope.AllCompanies.ShouldBeTrue();
        Describe(scope).ShouldBe("10*[101,102!,103!] | 20*[201] | 30*[] | 40!*[401] | 50!*[501]");
        scope.Companies.ShouldAllBe(company => company.AllBranches);
    }

    [Fact]
    public void Their_own_access_rows_change_nothing_when_they_have_everything()
    {
        var withRows = Build(new ScopeUser(true, null, null), [new ScopeAccess(10, 101), new ScopeAccess(20, null)]);
        var without = Build(new ScopeUser(true, null, null));

        Describe(withRows).ShouldBe(Describe(without));
    }

    [Fact]
    public void With_every_company_and_no_copies_yet_there_are_no_companies_but_the_flag_stays()
    {
        var scope = Build(new ScopeUser(true, null, null), companies: [], branches: []);

        scope.AllCompanies.ShouldBeTrue();
        scope.Companies.ShouldBeEmpty();
    }

    // --- a company with every branch ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_row_with_no_branch_gives_the_company_with_every_branch_it_has_now_including_switched_off_and_deleted_ones()
    {
        var scope = Build(access: [new ScopeAccess(10, null)]);

        Describe(scope).ShouldBe("10*[101,102!,103!]");
        scope.Companies.Single().AllBranches.ShouldBeTrue();
        scope.CanUseBranch(10, 101).ShouldBeTrue();
        scope.CanUseBranch(10, 102).ShouldBeFalse("switched off: in the scope, not usable");
        scope.CanUseBranch(10, 103).ShouldBeFalse("deleted: in the scope, not usable");
        scope.CanUseBranch(10, 201).ShouldBeFalse("a branch of another company");
    }

    [Fact]
    public void A_branch_added_later_is_in_the_scope_without_anything_being_assigned()
    {
        var access = new[] { new ScopeAccess(20, null) };

        Describe(Build(access: access)).ShouldBe("20*[201]");
        Describe(Build(access: access, branches: [.. Branches, new ScopeBranch(202, 20, true, false)])).ShouldBe("20*[201,202]");
    }

    [Fact]
    public void A_company_with_every_branch_and_no_branches_yet_is_still_in_the_scope()
    {
        Describe(Build(access: [new ScopeAccess(30, null)])).ShouldBe("30*[]");
    }

    [Fact]
    public void When_a_person_has_the_company_as_a_whole_and_stray_branch_rows_too_the_whole_company_wins()
    {
        Describe(Build(access: [new ScopeAccess(10, 101), new ScopeAccess(10, null)])).ShouldBe("10*[101,102!,103!]");
    }

    // --- a list of branches ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Rows_with_branches_give_the_company_with_only_those_branches()
    {
        var scope = Build(access: [new ScopeAccess(10, 101), new ScopeAccess(10, 102)]);

        Describe(scope).ShouldBe("10[101,102!]");
        scope.Companies.Single().AllBranches.ShouldBeFalse();
        scope.CanUseBranch(10, 101).ShouldBeTrue();
        scope.CanUseBranch(10, 103).ShouldBeFalse("a branch of the company that the person was not given");
    }

    [Fact]
    public void A_branch_is_listed_even_when_deleted_at_its_source_so_it_can_be_found_and_restored()
    {
        Describe(Build(access: [new ScopeAccess(10, 103)])).ShouldBe("10[103!]");
    }

    [Fact]
    public void Each_company_has_its_own_branches()
    {
        Describe(Build(access: [new ScopeAccess(10, 101), new ScopeAccess(20, null)])).ShouldBe("10[101] | 20*[201]");
    }

    // --- switched off and deleted ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_company_that_is_switched_off_or_deleted_stays_in_the_scope_but_is_not_usable()
    {
        var scope = Build(access: [new ScopeAccess(40, null), new ScopeAccess(50, 501)]);

        Describe(scope).ShouldBe("40!*[401] | 50![501]");
        scope.Contains(40).ShouldBeTrue("the assignment is not lost");
        scope.CanUseCompany(40).ShouldBeFalse();
        scope.CanUseCompany(50).ShouldBeFalse();
        scope.CanUseBranch(40, 401).ShouldBeFalse("the branch is fine but its company is not");
        scope.UsableCompanies.ShouldBeEmpty();
    }

    [Fact]
    public void Switching_the_company_back_on_brings_the_access_back_with_no_change_to_what_was_assigned()
    {
        var access = new[] { new ScopeAccess(40, null) };
        Build(access: access).CanUseCompany(40).ShouldBeFalse();

        var switchedOn = Companies.Select(company => company.Id == 40 ? company with { IsActive = true } : company);

        Build(access: access, companies: switchedOn).CanUseCompany(40).ShouldBeTrue();
    }

    // --- where they start ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_defaults_are_kept_while_they_are_in_the_scope()
    {
        var scope = Build(new ScopeUser(false, 10, 101), [new ScopeAccess(10, 101), new ScopeAccess(20, null)]);

        scope.DefaultCompanyId.ShouldBe(10);
        scope.DefaultBranchId.ShouldBe(101);
    }

    [Fact]
    public void A_default_company_that_is_not_in_the_scope_any_more_is_dropped_with_its_branch()
    {
        var scope = Build(new ScopeUser(false, 30, 301), [new ScopeAccess(10, 101)]);

        scope.DefaultCompanyId.ShouldBeNull();
        scope.DefaultBranchId.ShouldBeNull();
    }

    [Fact]
    public void A_default_branch_that_is_not_in_the_scope_is_dropped_and_the_company_is_kept()
    {
        var scope = Build(new ScopeUser(false, 10, 102), [new ScopeAccess(10, 101)]);

        scope.DefaultCompanyId.ShouldBe(10);
        scope.DefaultBranchId.ShouldBeNull();
    }

    [Fact]
    public void A_default_branch_of_another_company_is_dropped()
    {
        var scope = Build(new ScopeUser(false, 10, 201), [new ScopeAccess(10, null), new ScopeAccess(20, null)]);

        scope.DefaultCompanyId.ShouldBe(10);
        scope.DefaultBranchId.ShouldBeNull();
    }

    [Fact]
    public void A_default_branch_with_no_default_company_is_dropped()
    {
        Build(new ScopeUser(false, null, 101), [new ScopeAccess(10, null)]).DefaultBranchId.ShouldBeNull();
    }

    [Fact]
    public void A_default_that_is_switched_off_is_still_kept_because_it_is_still_theirs()
    {
        var scope = Build(new ScopeUser(false, 40, 401), [new ScopeAccess(40, null)]);

        scope.DefaultCompanyId.ShouldBe(40);
        scope.DefaultBranchId.ShouldBe(401);
    }

    [Fact]
    public void The_defaults_of_a_person_with_every_company_are_checked_against_every_company()
    {
        var scope = Build(new ScopeUser(true, 20, 201));

        scope.DefaultCompanyId.ShouldBe(20);
        scope.DefaultBranchId.ShouldBe(201);
        Build(new ScopeUser(true, 99, null)).DefaultCompanyId.ShouldBeNull("no such company");
    }

    // --- what is not there ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_row_for_a_company_or_branch_whose_copy_has_not_arrived_is_left_out_not_an_error()
    {
        var scope = Build(access: [new ScopeAccess(999, null), new ScopeAccess(10, 999), new ScopeAccess(10, 101)]);

        Describe(scope).ShouldBe("10[101]");
    }

    [Fact]
    public void A_branch_row_naming_a_branch_of_another_company_is_ignored()
    {
        Describe(Build(access: [new ScopeAccess(10, 201)])).ShouldBe("10[]");
    }

    // --- order and repetition ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Everything_is_ordered_by_id_whatever_order_it_was_read_in()
    {
        var access = new[] { new ScopeAccess(20, null), new ScopeAccess(10, 102), new ScopeAccess(10, 101) };

        var forward = Build(access: access, companies: Companies, branches: Branches);
        var reversed = Build(access: access.Reverse(), companies: Companies.Reverse(), branches: Branches.Reverse());

        Describe(forward).ShouldBe("10[101,102!] | 20*[201]");
        Describe(reversed).ShouldBe(Describe(forward));
    }

    [Fact]
    public void The_same_row_twice_or_the_same_copy_twice_changes_nothing()
    {
        var scope = Build(
            access: [new ScopeAccess(10, 101), new ScopeAccess(10, 101)],
            companies: [.. Companies, new ScopeCompany(10, true, false)],
            branches: [.. Branches, new ScopeBranch(101, 10, true, false)]);

        Describe(scope).ShouldBe("10[101]");
    }

    [Fact]
    public void The_result_is_the_same_every_time_it_is_asked()
    {
        var user = new ScopeUser(false, 10, 101);
        var access = new[] { new ScopeAccess(10, null), new ScopeAccess(20, 201) };

        Describe(Build(user, access)).ShouldBe(Describe(Build(user, access)));
    }
}
