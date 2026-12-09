using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Organization;

namespace CompanyERP.Identity.Tests.Organization;

/// <summary>What a caller may give and whom they may manage, in terms of their own scope: nobody gives or manages more than they have.</summary>
public sealed class ScopeRulesTests
{
    private static readonly OrgScope Everyone = new(true, null, null, []);

    // Company 10: every branch. Company 20: branches 201 and 202 only. Company 30: nothing in the list but the company is there (switched off).
    private static readonly OrgScope Limited = new(
        false,
        null,
        null,
        [
            new CompanyScope(10, true, true, [new BranchScope(101, true), new BranchScope(102, true)]),
            new CompanyScope(20, true, false, [new BranchScope(201, true), new BranchScope(202, false)]),
            new CompanyScope(30, false, false, []),
        ]);

    [Fact]
    public void A_caller_with_every_company_may_manage_anything()
    {
        ScopeRules.CanManageWholeCompany(Everyone, 999).ShouldBeTrue();
        ScopeRules.CanManageBranch(Everyone, 999, 1).ShouldBeTrue();
        ScopeRules.CanManage(Everyone, 5, null).ShouldBeTrue();
        ScopeRules.Covers(Everyone, targetHasAllCompanies: true, [new ScopeAccess(1, null)]).ShouldBeTrue();
    }

    [Fact]
    public void A_company_as_a_whole_is_managed_only_with_every_branch_of_it()
    {
        ScopeRules.CanManageWholeCompany(Limited, 10).ShouldBeTrue();
        ScopeRules.CanManageWholeCompany(Limited, 20).ShouldBeFalse("only some of its branches");
        ScopeRules.CanManageWholeCompany(Limited, 30).ShouldBeFalse();
        ScopeRules.CanManageWholeCompany(Limited, 99).ShouldBeFalse("not theirs at all");
    }

    [Theory]
    [InlineData(10, 101, true)]
    [InlineData(10, 555, true)] // every branch of the company, including ones the caller has not heard of (branches added later)
    [InlineData(20, 201, true)]
    [InlineData(20, 202, true)] // switched off, but still theirs
    [InlineData(20, 203, false)]
    [InlineData(30, 301, false)]
    [InlineData(99, 1, false)]
    public void A_branch_is_managed_if_the_caller_has_it_or_every_branch_of_its_company(long company, long branch, bool allowed)
    {
        ScopeRules.CanManageBranch(Limited, company, branch).ShouldBe(allowed);
    }

    [Fact]
    public void Managing_one_piece_of_access_is_the_branch_rule_or_the_whole_company_rule()
    {
        ScopeRules.CanManage(Limited, 20, null).ShouldBeFalse();
        ScopeRules.CanManage(Limited, 20, 201).ShouldBeTrue();
        ScopeRules.CanManage(Limited, 10, null).ShouldBeTrue();
    }

    [Fact]
    public void A_caller_with_a_limited_scope_manages_a_person_whose_access_lies_inside_it_and_nobody_else()
    {
        ScopeRules.Covers(Limited, false, [new ScopeAccess(10, null), new ScopeAccess(20, 201)]).ShouldBeTrue();
        ScopeRules.Covers(Limited, false, [new ScopeAccess(10, 101)]).ShouldBeTrue();
        ScopeRules.Covers(Limited, false, [new ScopeAccess(20, null)]).ShouldBeFalse("every branch of a company the caller has only some of");
        ScopeRules.Covers(Limited, false, [new ScopeAccess(20, 203)]).ShouldBeFalse("a branch the caller does not have");
        ScopeRules.Covers(Limited, false, [new ScopeAccess(10, null), new ScopeAccess(99, null)]).ShouldBeFalse("one company outside is enough");
    }

    [Fact]
    public void A_person_with_no_access_is_managed_by_anyone_even_by_someone_with_none()
    {
        ScopeRules.Covers(Limited, false, []).ShouldBeTrue();
        ScopeRules.Covers(OrgScope.None, false, []).ShouldBeTrue();
    }

    [Fact]
    public void A_person_with_every_company_is_managed_only_by_someone_who_has_every_company()
    {
        ScopeRules.Covers(Limited, targetHasAllCompanies: true, []).ShouldBeFalse();
        ScopeRules.Covers(OrgScope.None, targetHasAllCompanies: true, []).ShouldBeFalse();
        ScopeRules.Covers(Everyone, targetHasAllCompanies: true, []).ShouldBeTrue();
    }

    [Fact]
    public void A_caller_with_no_scope_manages_nobody_who_has_any_access()
    {
        ScopeRules.Covers(OrgScope.None, false, [new ScopeAccess(10, null)]).ShouldBeFalse();
    }
}
