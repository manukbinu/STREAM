using System.Reflection;
using CompanyERP.Audit.Application.Querying;
using CompanyERP.Audit.Domain.Activity;
using CompanyERP.Contracts.Security;

namespace CompanyERP.Audit.Tests;

/// <summary>
/// The one rule of who sees which entry of the activity log, from every side: the plain yes or no of <see cref="ActivityScopeRule.Allows"/>, and the condition a query is
/// given (<see cref="ActivityScopeRule.Visible"/>), which must say the same thing about every entry.
/// </summary>
public sealed class ActivityScopeRuleTests
{
    private const long Acme = 100;
    private const long Beta = 200;
    private const long Gamma = 300;

    private const long AcmeMain = 101;
    private const long AcmeNorth = 102;
    private const long BetaMain = 201;
    private const long BetaSouth = 202;

    private static CompanyScope Whole(long company, params long[] branches) =>
        new(company, IsUsable: true, AllBranches: true, [.. branches.Select(branch => new BranchScope(branch, true))]);

    private static CompanyScope Some(long company, params long[] branches) =>
        new(company, IsUsable: true, AllBranches: false, [.. branches.Select(branch => new BranchScope(branch, true))]);

    private static OrgScope Scope(params CompanyScope[] companies) => new(false, null, null, companies);

    private static readonly OrgScope Everything = new(true, null, null, [Whole(Acme, AcmeMain, AcmeNorth)]);

    // ---- The rule, case by case --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, AcmeMain)]
    public void An_entry_of_no_company_is_for_everybody_even_for_somebody_with_no_company(long? company, long? branch)
    {
        ActivityScopeRule.Allows(OrgScope.None, company, branch).ShouldBeTrue();
        ActivityScopeRule.Allows(Scope(Whole(Acme)), company, branch).ShouldBeTrue();
        ActivityScopeRule.Allows(Scope(Some(Acme, AcmeMain)), company, branch).ShouldBeTrue();
    }

    [Fact]
    public void Somebody_who_may_use_every_company_sees_every_entry_including_companies_they_do_not_list_yet()
    {
        ActivityScopeRule.Allows(Everything, Acme, AcmeMain).ShouldBeTrue();
        ActivityScopeRule.Allows(Everything, Acme, null).ShouldBeTrue();
        ActivityScopeRule.Allows(Everything, 999_999, 888_888).ShouldBeTrue("a company made a moment ago is not in the snapshot yet, and is theirs all the same");
        ActivityScopeRule.Allows(Everything, null, null).ShouldBeTrue();
    }

    [Fact]
    public void Somebody_with_no_company_sees_only_what_belongs_to_none()
    {
        ActivityScopeRule.Allows(OrgScope.None, Acme, null).ShouldBeFalse();
        ActivityScopeRule.Allows(OrgScope.None, Acme, AcmeMain).ShouldBeFalse();
    }

    [Fact]
    public void A_company_that_is_not_in_the_scope_is_not_seen_at_all()
    {
        var scope = Scope(Whole(Acme, AcmeMain), Some(Beta, BetaMain));

        ActivityScopeRule.Allows(scope, Gamma, null).ShouldBeFalse();
        ActivityScopeRule.Allows(scope, Gamma, 301).ShouldBeFalse();
    }

    [Fact]
    public void Every_branch_of_a_company_means_every_entry_of_it_whichever_branch_even_one_the_snapshot_has_not_heard_of()
    {
        var scope = Scope(Whole(Acme));

        ActivityScopeRule.Allows(scope, Acme, null).ShouldBeTrue();
        ActivityScopeRule.Allows(scope, Acme, AcmeMain).ShouldBeTrue();
        ActivityScopeRule.Allows(scope, Acme, 777).ShouldBeTrue("a branch added later is included by 'every branch'");
    }

    [Fact]
    public void A_list_of_branches_shows_the_branches_in_it_and_the_company_level_entries_and_nothing_else_of_the_company()
    {
        var scope = Scope(Some(Beta, BetaMain));

        ActivityScopeRule.Allows(scope, Beta, null).ShouldBeTrue("the company itself, a financial year: for everybody who has the company");
        ActivityScopeRule.Allows(scope, Beta, BetaMain).ShouldBeTrue();
        ActivityScopeRule.Allows(scope, Beta, BetaSouth).ShouldBeFalse("a branch they were not given");
    }

    [Fact]
    public void A_company_with_a_list_that_is_empty_shows_only_its_company_level_entries()
    {
        var scope = Scope(Some(Beta));

        ActivityScopeRule.Allows(scope, Beta, null).ShouldBeTrue();
        ActivityScopeRule.Allows(scope, Beta, BetaMain).ShouldBeFalse();
    }

    [Fact]
    public void A_branch_is_judged_with_its_own_company_not_with_any_company_the_person_has()
    {
        // They were given Acme's North branch and Beta's South branch. An entry that says Acme with Beta's South branch is somebody else's data.
        var scope = Scope(Some(Acme, AcmeNorth), Some(Beta, BetaSouth));

        ActivityScopeRule.Allows(scope, Acme, AcmeNorth).ShouldBeTrue();
        ActivityScopeRule.Allows(scope, Beta, BetaSouth).ShouldBeTrue();
        ActivityScopeRule.Allows(scope, Acme, BetaSouth).ShouldBeFalse();
        ActivityScopeRule.Allows(scope, Beta, AcmeNorth).ShouldBeFalse();
    }

    [Fact]
    public void A_company_that_is_switched_off_or_deleted_is_still_theirs_so_its_history_does_not_vanish()
    {
        var off = new CompanyScope(Acme, IsUsable: false, AllBranches: false, [new BranchScope(AcmeMain, IsUsable: false), new BranchScope(AcmeNorth, IsUsable: true)]);
        var scope = Scope(off);

        ActivityScopeRule.Allows(scope, Acme, null).ShouldBeTrue();
        ActivityScopeRule.Allows(scope, Acme, AcmeMain).ShouldBeTrue("a branch that is switched off is still in the list they were given");
        ActivityScopeRule.Allows(scope, Acme, BetaMain).ShouldBeFalse();
    }

    [Fact]
    public void Several_companies_of_both_kinds_are_each_judged_by_their_own_kind()
    {
        var scope = Scope(Whole(Acme), Some(Beta, BetaMain));

        ActivityScopeRule.Allows(scope, Acme, AcmeNorth).ShouldBeTrue();
        ActivityScopeRule.Allows(scope, Beta, BetaMain).ShouldBeTrue();
        ActivityScopeRule.Allows(scope, Beta, BetaSouth).ShouldBeFalse();
        ActivityScopeRule.Allows(scope, Gamma, null).ShouldBeFalse();
        ActivityScopeRule.Allows(scope, null, null).ShouldBeTrue();
    }

    // ---- The query's condition says what the rule says ----------------------------------------------------------------------

    private static readonly ConstructorInfo LogConstructor = typeof(ActivityLog).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!;

    private static ActivityLog Entry(long? company, long? branch)
    {
        var log = (ActivityLog)LogConstructor.Invoke(null);
        typeof(ActivityLog).GetProperty(nameof(ActivityLog.CompanyId))!.SetValue(log, company);
        typeof(ActivityLog).GetProperty(nameof(ActivityLog.BranchId))!.SetValue(log, branch);
        return log;
    }

    public static TheoryData<string, OrgScope> Scopes => new()
    {
        { "every company", Everything },
        { "no company", OrgScope.None },
        { "one company, every branch", Scope(Whole(Acme)) },
        { "one company, some branches", Scope(Some(Beta, BetaMain)) },
        { "one company, no branches", Scope(Some(Beta)) },
        { "two kinds of company", Scope(Whole(Acme), Some(Beta, BetaMain)) },
        { "two lists", Scope(Some(Acme, AcmeNorth), Some(Beta, BetaSouth)) },
        { "a company switched off", Scope(new CompanyScope(Acme, false, false, [new BranchScope(AcmeMain, false)])) },
    };

    [Theory]
    [MemberData(nameof(Scopes))]
    public void The_condition_a_query_is_given_agrees_with_the_rule_for_every_company_and_branch(string name, OrgScope scope)
    {
        long?[] companies = [null, Acme, Beta, Gamma, 999];
        long?[] branches = [null, AcmeMain, AcmeNorth, BetaMain, BetaSouth, 301, 777];

        var visible = ActivityScopeRule.Visible(scope).Compile();

        foreach (var company in companies)
        {
            foreach (var branch in branches)
            {
                visible(Entry(company, branch)).ShouldBe(ActivityScopeRule.Allows(scope, company, branch), $"{name}: company {company}, branch {branch}");
            }
        }
    }

    [Fact]
    public void The_same_scope_gives_the_same_answer_each_time_and_one_person_does_not_change_the_answer_for_another()
    {
        var a = Scope(Whole(Acme));
        var b = Scope(Some(Beta, BetaMain));

        ActivityScopeRule.Allows(a, Acme, AcmeNorth).ShouldBeTrue();
        ActivityScopeRule.Allows(b, Acme, AcmeNorth).ShouldBeFalse();
        ActivityScopeRule.Allows(a, Acme, AcmeNorth).ShouldBeTrue();
    }
}
