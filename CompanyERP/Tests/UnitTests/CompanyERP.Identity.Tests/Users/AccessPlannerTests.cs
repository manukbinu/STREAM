using System.Globalization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Organization;
using CompanyERP.Identity.Application.Users;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Identity.Tests.Users;

/// <summary>
/// Saving the access page, as a pure decision: what changes, what is kept exactly as it is, and what is refused. The caller can give a role only if they hold everything
/// it grants, and a company or branch only if they have it themselves; what they may not touch they must send back untouched.
/// </summary>
public sealed class AccessPlannerTests
{
    private const long Viewer = 1, Accountant = 2, Administrator = 3, Gone = 99;

    private static readonly ScopeCompany[] Companies =
    [
        new(10, true, false),
        new(20, true, false),
        new(30, true, true), // deleted at its source
        new(40, false, false), // switched off
    ];

    private static readonly ScopeBranch[] Branches =
    [
        new(101, 10, true, false),
        new(102, 10, true, false),
        new(103, 10, true, true), // deleted at its source
        new(201, 20, true, false),
        new(202, 20, true, false),
        new(301, 30, true, false),
        new(401, 40, true, false),
    ];

    private static readonly OrgScope Everyone = new(true, null, null, []);

    /// <summary>The caller has company 10 as a whole and only branch 201 of company 20.</summary>
    private static readonly OrgScope Limited = new(
        false,
        null,
        null,
        [
            new CompanyScope(10, true, true, [new BranchScope(101, true), new BranchScope(102, true), new BranchScope(103, false)]),
            new CompanyScope(20, true, false, [new BranchScope(201, true)]),
        ]);

    private static AccessPlanInput Input(
        OrgScope? caller = null,
        long[]? assignable = null,
        long[]? current = null,
        long[]? requested = null,
        ScopeAccess[]? currentAccess = null,
        AccessCompanyRequest[]? requestedCompanies = null,
        bool targetHasAll = false,
        long? currentDefaultCompany = null,
        long? currentDefaultBranch = null,
        long? defaultCompany = null,
        long? defaultBranch = null)
    {
        var held = current ?? [Viewer];
        return new AccessPlanInput(
            caller ?? Everyone,
            (assignable ?? [Viewer, Accountant, Administrator]).ToHashSet(),
            new HashSet<long> { Viewer, Accountant, Administrator },
            held.ToHashSet(),
            targetHasAll,
            currentAccess ?? [],
            currentDefaultCompany,
            currentDefaultBranch,
            Companies,
            Branches,
            requested ?? held,
            requestedCompanies ?? Rebuild(currentAccess ?? []),
            defaultCompany,
            defaultBranch);
    }

    /// <summary>The companies of a request that sends the current access back exactly as it is.</summary>
    private static AccessCompanyRequest[] Rebuild(IEnumerable<ScopeAccess> access) =>
    [
        .. access.GroupBy(row => row.CompanyId).Select(group => group.Any(row => row.BranchId is null)
            ? new AccessCompanyRequest(group.Key, true, [])
            : new AccessCompanyRequest(group.Key, false, [.. group.Select(row => row.BranchId!.Value)])),
    ];

    private static AccessCompanyRequest All(long company) => new(company, true, []);

    private static AccessCompanyRequest Some(long company, params long[] branches) => new(company, false, branches);

    private static AccessPlan Planned(AccessPlanInput input)
    {
        var result = AccessPlanner.Plan(input);
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? $"{result.Error.Code}: {result.Error.Message}" : string.Empty);
        return result.Value;
    }

    private static Error Refused(AccessPlanInput input)
    {
        var result = AccessPlanner.Plan(input);
        result.IsFailure.ShouldBeTrue("the save should have been refused");
        return result.Error;
    }

    private static string Keys(IEnumerable<ScopeAccess> rows) => string.Join(",", rows.Select(row => $"{row.CompanyId}/{(row.BranchId is { } branch ? branch.ToString(CultureInfo.InvariantCulture) : "*")}"));

    // --- nothing changes ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Sending_the_page_back_as_it_was_changes_nothing()
    {
        var plan = Planned(Input(currentAccess: [new ScopeAccess(10, null), new ScopeAccess(20, 201)], defaultCompany: 10, currentDefaultCompany: 10));

        plan.IsEmpty.ShouldBeTrue();
        plan.RolesChange.ShouldBeFalse();
        plan.AccessChanges.ShouldBeFalse();
        plan.DefaultsChange.ShouldBeFalse();
    }

    [Fact]
    public void A_person_with_nothing_and_a_request_for_nothing_is_a_save_of_nothing()
    {
        Planned(Input(current: [], requested: [])).IsEmpty.ShouldBeTrue();
    }

    // --- roles ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_role_the_caller_may_give_is_added_and_one_they_may_take_away_is_removed()
    {
        var plan = Planned(Input(current: [Viewer], requested: [Accountant]));

        plan.RolesToAdd.ShouldBe([Accountant]);
        plan.RolesToRemove.ShouldBe([Viewer]);
        plan.RoleIdsAfter.ShouldBe([Accountant]);
        plan.RolesChange.ShouldBeTrue();
        plan.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public void A_role_sent_twice_is_one_role()
    {
        Planned(Input(current: [], requested: [Viewer, Viewer])).RolesToAdd.ShouldBe([Viewer]);
    }

    [Fact]
    public void Giving_a_role_that_grants_more_than_the_caller_holds_is_refused()
    {
        var error = Refused(Input(assignable: [Viewer], current: [Viewer], requested: [Viewer, Administrator]));

        error.Code.ShouldBe("access.role_exceeds_your_permissions");
        error.Type.ShouldBe(ErrorType.Forbidden);
    }

    [Fact]
    public void Taking_away_a_role_that_grants_more_than_the_caller_holds_is_refused()
    {
        var error = Refused(Input(assignable: [Viewer], current: [Viewer, Administrator], requested: [Viewer]));

        error.Code.ShouldBe("access.role_exceeds_your_permissions");
        error.Type.ShouldBe(ErrorType.Forbidden);
    }

    [Fact]
    public void A_role_the_caller_may_not_manage_is_kept_when_it_is_sent_back_exactly_as_it_is()
    {
        var plan = Planned(Input(assignable: [Viewer, Accountant], current: [Viewer, Administrator], requested: [Accountant, Administrator]));

        plan.RolesToAdd.ShouldBe([Accountant]);
        plan.RolesToRemove.ShouldBe([Viewer]);
        plan.RoleIdsAfter.ShouldBe([Accountant, Administrator]);
    }

    [Fact]
    public void A_role_that_does_not_exist_is_a_validation_error_on_the_roles()
    {
        var error = Refused(Input(requested: [Viewer, Gone]));

        error.Code.ShouldBe("validation_failed");
        error.Type.ShouldBe(ErrorType.Validation);
        error.FieldErrors!.Keys.ShouldBe(["roleIds"]);
    }

    [Fact]
    public void A_caller_with_nothing_may_give_no_role()
    {
        Refused(Input(assignable: [], current: [], requested: [Viewer])).Code.ShouldBe("access.role_exceeds_your_permissions");
    }

    // --- companies and branches ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_company_with_every_branch_is_added_as_one_row_with_no_branch()
    {
        var plan = Planned(Input(requestedCompanies: [All(10)]));

        Keys(plan.AccessToAdd).ShouldBe("10/*");
        plan.AccessToRemove.ShouldBeEmpty();
        Keys(plan.AccessAfter).ShouldBe("10/*");
    }

    [Fact]
    public void A_company_with_some_branches_is_added_as_one_row_per_branch()
    {
        var plan = Planned(Input(requestedCompanies: [Some(10, 102, 101)]));

        Keys(plan.AccessToAdd).ShouldBe("10/102,10/101");
    }

    [Fact]
    public void A_branch_sent_twice_is_one_branch()
    {
        Keys(Planned(Input(requestedCompanies: [Some(10, 101, 101)])).AccessToAdd).ShouldBe("10/101");
    }

    [Fact]
    public void A_company_with_every_branch_ignores_the_branch_ids_sent_with_it()
    {
        var plan = Planned(Input(requestedCompanies: [new AccessCompanyRequest(10, true, [201, 999])]));

        Keys(plan.AccessToAdd).ShouldBe("10/*");
    }

    [Fact]
    public void A_company_missing_from_the_request_is_taken_away()
    {
        var plan = Planned(Input(currentAccess: [new ScopeAccess(10, null), new ScopeAccess(20, 201)], requestedCompanies: [All(10)]));

        plan.AccessToAdd.ShouldBeEmpty();
        Keys(plan.AccessToRemove).ShouldBe("20/201");
        Keys(plan.AccessAfter).ShouldBe("10/*");
    }

    [Fact]
    public void Everything_taken_away_leaves_nothing()
    {
        var plan = Planned(Input(currentAccess: [new ScopeAccess(10, null)], requestedCompanies: []));

        Keys(plan.AccessToRemove).ShouldBe("10/*");
        plan.AccessAfter.ShouldBeEmpty();
    }

    [Fact]
    public void Going_from_every_branch_to_some_and_back_replaces_the_rows()
    {
        var toSome = Planned(Input(currentAccess: [new ScopeAccess(10, null)], requestedCompanies: [Some(10, 101)]));
        Keys(toSome.AccessToRemove).ShouldBe("10/*");
        Keys(toSome.AccessToAdd).ShouldBe("10/101");

        var toAll = Planned(Input(currentAccess: [new ScopeAccess(10, 101), new ScopeAccess(10, 102)], requestedCompanies: [All(10)]));
        Keys(toAll.AccessToRemove).ShouldBe("10/101,10/102");
        Keys(toAll.AccessToAdd).ShouldBe("10/*");
    }

    [Fact]
    public void Stray_branch_rows_beside_a_whole_company_are_cleaned_up_when_the_whole_company_is_saved()
    {
        var plan = Planned(Input(currentAccess: [new ScopeAccess(10, null), new ScopeAccess(10, 101)], requestedCompanies: [All(10)]));

        plan.AccessToAdd.ShouldBeEmpty();
        Keys(plan.AccessToRemove).ShouldBe("10/101");
    }

    [Fact]
    public void A_company_switched_off_can_be_given()
    {
        Keys(Planned(Input(requestedCompanies: [Some(40, 401)])).AccessToAdd).ShouldBe("40/401");
    }

    [Fact]
    public void Some_branches_with_none_chosen_is_refused_with_the_error_on_the_branches_of_that_company()
    {
        var error = Refused(Input(requestedCompanies: [All(20), Some(10)]));

        error.Code.ShouldBe("access.no_branches");
        error.Type.ShouldBe(ErrorType.BusinessRule);
        error.FieldErrors!.Keys.ShouldBe(["companies[1].branchIds"]);
    }

    [Fact]
    public void A_company_with_no_branch_list_at_all_is_no_branches_too()
    {
        Refused(Input(requestedCompanies: [new AccessCompanyRequest(10, false, null)])).Code.ShouldBe("access.no_branches");
    }

    [Theory]
    [InlineData(201)] // a branch of another company
    [InlineData(999)] // no such branch
    [InlineData(103)] // deleted at its source, and the person does not have it
    public void A_branch_that_is_not_one_of_that_companys_is_refused_with_the_error_on_its_branches(long branch)
    {
        var error = Refused(Input(requestedCompanies: [Some(10, 101, branch)]));

        error.Code.ShouldBe("access.branch_not_in_company");
        error.Type.ShouldBe(ErrorType.BusinessRule);
        error.FieldErrors!.Keys.ShouldBe(["companies[0].branchIds"]);
    }

    [Fact]
    public void A_branch_deleted_at_its_source_that_the_person_already_has_may_stay()
    {
        var plan = Planned(Input(currentAccess: [new ScopeAccess(10, 101), new ScopeAccess(10, 103)], requestedCompanies: [Some(10, 101, 103)]));

        plan.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_company_that_does_not_exist_or_was_deleted_cannot_be_given_but_one_already_held_may_stay()
    {
        Refused(Input(requestedCompanies: [All(999)])).FieldErrors!.Keys.ShouldBe(["companies[0].companyId"]);
        Refused(Input(requestedCompanies: [All(30)])).FieldErrors!.Keys.ShouldBe(["companies[0].companyId"]);

        Planned(Input(currentAccess: [new ScopeAccess(30, null)], requestedCompanies: [All(30)])).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_company_listed_twice_is_refused()
    {
        var error = Refused(Input(requestedCompanies: [All(10), Some(10, 101)]));

        error.Code.ShouldBe("validation_failed");
        error.FieldErrors!.Keys.ShouldBe(["companies[1].companyId"]);
    }

    // --- what the caller may give ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_caller_cannot_give_a_company_that_is_not_theirs()
    {
        var error = Refused(Input(caller: Limited, requestedCompanies: [All(10), All(40)]));

        error.Code.ShouldBe("access.outside_your_scope");
        error.Type.ShouldBe(ErrorType.Forbidden);
    }

    [Fact]
    public void A_caller_cannot_take_away_a_company_that_is_not_theirs()
    {
        var error = Refused(Input(caller: Limited, currentAccess: [new ScopeAccess(40, null)], requestedCompanies: []));

        error.Code.ShouldBe("access.outside_your_scope");
    }

    [Fact]
    public void A_company_that_is_not_the_callers_is_kept_when_it_is_sent_back_as_it_is()
    {
        var plan = Planned(Input(caller: Limited, currentAccess: [new ScopeAccess(40, null)], requestedCompanies: [All(40), All(10)]));

        plan.AccessToAdd.Select(row => row.CompanyId).ShouldBe([10]);
        plan.AccessToRemove.ShouldBeEmpty();
        Keys(plan.AccessAfter).ShouldBe("40/*,10/*");
    }

    [Fact]
    public void A_caller_with_only_some_branches_of_a_company_may_give_those_branches_and_no_more()
    {
        Keys(Planned(Input(caller: Limited, requestedCompanies: [Some(20, 201)])).AccessToAdd).ShouldBe("20/201");

        Refused(Input(caller: Limited, requestedCompanies: [Some(20, 201, 202)])).Code.ShouldBe("access.outside_your_scope");
        Refused(Input(caller: Limited, requestedCompanies: [All(20)])).Code.ShouldBe("access.outside_your_scope");
    }

    [Fact]
    public void A_caller_with_only_some_branches_cannot_take_away_a_branch_they_do_not_have_but_can_one_they_do()
    {
        var current = new[] { new ScopeAccess(20, 201), new ScopeAccess(20, 202) };

        Refused(Input(caller: Limited, currentAccess: current, requestedCompanies: [Some(20, 201)])).Code.ShouldBe("access.outside_your_scope");

        var plan = Planned(Input(caller: Limited, currentAccess: current, requestedCompanies: [Some(20, 202)]));
        Keys(plan.AccessToRemove).ShouldBe("20/201");
    }

    [Fact]
    public void A_caller_with_only_some_branches_cannot_trade_a_whole_company_for_a_branch()
    {
        Refused(Input(caller: Limited, currentAccess: [new ScopeAccess(20, null)], requestedCompanies: [Some(20, 201)])).Code.ShouldBe("access.outside_your_scope");
    }

    [Fact]
    public void A_caller_with_every_branch_of_a_company_may_give_any_branch_of_it_even_one_added_after_they_were_assigned()
    {
        Keys(Planned(Input(caller: Limited, requestedCompanies: [Some(10, 102)])).AccessToAdd).ShouldBe("10/102");
    }

    [Fact]
    public void The_request_is_judged_on_its_own_terms_before_what_the_caller_may_give()
    {
        // Both a company the caller does not have and a branch that does not exist: the second is wrong whoever asks.
        Refused(Input(caller: Limited, requestedCompanies: [All(40), Some(10, 999)])).Code.ShouldBe("access.branch_not_in_company");
    }

    // --- a person who has every company ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_companies_of_a_person_with_every_company_are_not_edited_whatever_is_sent()
    {
        var plan = Planned(Input(targetHasAll: true, requestedCompanies: [All(10), Some(20, 201)]));

        plan.AccessToAdd.ShouldBeEmpty();
        plan.AccessToRemove.ShouldBeEmpty();
        plan.AccessChanges.ShouldBeFalse();
    }

    [Fact]
    public void Their_roles_can_still_be_changed()
    {
        var plan = Planned(Input(targetHasAll: true, current: [Administrator], requested: [Administrator, Viewer]));

        plan.RolesToAdd.ShouldBe([Viewer]);
        plan.AccessChanges.ShouldBeFalse();
    }

    // --- where they start ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_defaults_must_be_among_what_the_person_has_after_the_change()
    {
        var plan = Planned(Input(requestedCompanies: [Some(10, 102), All(20)], defaultCompany: 10, defaultBranch: 102));

        plan.DefaultCompanyId.ShouldBe(10);
        plan.DefaultBranchId.ShouldBe(102);
        plan.DefaultsChange.ShouldBeTrue();
    }

    [Fact]
    public void A_default_company_may_be_a_company_that_is_switched_off()
    {
        Planned(Input(requestedCompanies: [All(40)], defaultCompany: 40, defaultBranch: 401)).DefaultCompanyId.ShouldBe(40);
    }

    [Fact]
    public void A_default_company_the_person_does_not_have_is_refused_on_the_default_company()
    {
        var error = Refused(Input(requestedCompanies: [All(10)], defaultCompany: 20));

        error.Code.ShouldBe("access.invalid_default");
        error.Type.ShouldBe(ErrorType.BusinessRule);
        error.FieldErrors!.Keys.ShouldBe(["defaultCompanyId"]);
    }

    [Fact]
    public void A_default_company_taken_away_in_the_same_save_is_refused()
    {
        Refused(Input(currentAccess: [new ScopeAccess(10, null)], currentDefaultCompany: 10, requestedCompanies: [All(20)], defaultCompany: 10)).Code.ShouldBe("access.invalid_default");
    }

    [Fact]
    public void A_default_branch_with_no_default_company_is_refused()
    {
        var error = Refused(Input(requestedCompanies: [All(10)], defaultBranch: 101));

        error.Code.ShouldBe("access.invalid_default");
        error.FieldErrors!.Keys.ShouldBe(["defaultBranchId"]);
    }

    [Fact]
    public void A_default_branch_must_be_one_the_person_has_in_that_company()
    {
        Refused(Input(requestedCompanies: [Some(10, 101)], defaultCompany: 10, defaultBranch: 102)).Code.ShouldBe("access.invalid_default");
        Refused(Input(requestedCompanies: [All(10), All(20)], defaultCompany: 10, defaultBranch: 201)).Code.ShouldBe("access.invalid_default");
        Planned(Input(requestedCompanies: [Some(10, 101)], defaultCompany: 10, defaultBranch: 101)).DefaultBranchId.ShouldBe(101);
    }

    [Fact]
    public void With_every_branch_of_the_company_any_branch_it_has_is_a_valid_default_but_not_one_that_does_not_exist()
    {
        Planned(Input(requestedCompanies: [All(10)], defaultCompany: 10, defaultBranch: 102)).DefaultBranchId.ShouldBe(102);
        Refused(Input(requestedCompanies: [All(10)], defaultCompany: 10, defaultBranch: 999)).Code.ShouldBe("access.invalid_default");
        Refused(Input(requestedCompanies: [All(10)], defaultCompany: 10, defaultBranch: 103)).Code.ShouldBe("access.invalid_default");
    }

    [Fact]
    public void Clearing_the_defaults_is_a_change_when_there_were_some()
    {
        var plan = Planned(Input(currentAccess: [new ScopeAccess(10, null)], currentDefaultCompany: 10, currentDefaultBranch: 101, defaultCompany: null, defaultBranch: null));

        plan.DefaultCompanyId.ShouldBeNull();
        plan.DefaultBranchId.ShouldBeNull();
        plan.DefaultsChange.ShouldBeTrue();
        plan.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public void The_defaults_of_a_person_with_every_company_are_checked_against_every_company()
    {
        Planned(Input(targetHasAll: true, defaultCompany: 20, defaultBranch: 201)).DefaultCompanyId.ShouldBe(20);
        Refused(Input(targetHasAll: true, defaultCompany: 30)).Code.ShouldBe("access.invalid_default");
        Refused(Input(targetHasAll: true, defaultCompany: 10, defaultBranch: 201)).Code.ShouldBe("access.invalid_default");
    }
}
