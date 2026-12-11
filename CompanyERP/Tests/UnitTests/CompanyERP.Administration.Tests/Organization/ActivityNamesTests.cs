using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Contracts.Activity;

namespace CompanyERP.Administration.Tests.Organization;

public sealed class ActivityNamesTests
{
    [Fact]
    public void The_names_the_domain_raises_are_the_well_known_activity_types_the_log_filters_on()
    {
        // A domain project may not reference Contracts, so it repeats the string; this is what keeps the two from drifting apart.
        ActivityNames.ChangeStatus.ShouldBe(ActivityTypes.ChangeStatus);
        ActivityNames.Update.ShouldBe(ActivityTypes.Update);
        ActivityNames.OpenFinancialYear.ShouldBe(ActivityTypes.OpenFinancialYear);
        ActivityNames.CloseFinancialYear.ShouldBe(ActivityTypes.CloseFinancialYear);
        ActivityNames.LockFinancialYear.ShouldBe(ActivityTypes.LockFinancialYear);
        ActivityNames.ReopenFinancialYear.ShouldBe(ActivityTypes.ReopenFinancialYear);
        ActivityNames.OpenFinancialPeriod.ShouldBe(ActivityTypes.OpenFinancialPeriod);
        ActivityNames.CloseFinancialPeriod.ShouldBe(ActivityTypes.CloseFinancialPeriod);
        ActivityNames.LockFinancialPeriod.ShouldBe(ActivityTypes.LockFinancialPeriod);
        ActivityNames.ReopenFinancialPeriod.ShouldBe(ActivityTypes.ReopenFinancialPeriod);
    }

    [Fact]
    public void Every_name_the_domain_raises_is_one_of_the_well_known_types_and_the_eight_of_the_life_cycle_are_the_ones_the_plan_names()
    {
        var names = typeof(ActivityNames).GetFields().Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!).ToList();
        var known = typeof(ActivityTypes).GetFields().Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!).ToHashSet();

        names.ShouldAllBe(name => known.Contains(name), "a name the activity log does not know cannot be filtered on");
        names.Count(name => name.EndsWith("FinancialYear", StringComparison.Ordinal) || name.EndsWith("FinancialPeriod", StringComparison.Ordinal)).ShouldBe(8);
    }

    [Fact]
    public void The_change_of_the_working_context_is_one_of_three_types_named_after_the_outermost_value_that_changed()
    {
        ActivityTypes.ChangeActiveCompany.ShouldBe("ChangeActiveCompany");
        ActivityTypes.ChangeActiveBranch.ShouldBe("ChangeActiveBranch");
        ActivityTypes.ChangeActiveFinancialPeriod.ShouldBe("ChangeActiveFinancialPeriod");
        typeof(ActivityTypes).GetField("ChangeWorkingContext").ShouldBeNull("the single type of Stage 5 is replaced by the three");
    }
}
