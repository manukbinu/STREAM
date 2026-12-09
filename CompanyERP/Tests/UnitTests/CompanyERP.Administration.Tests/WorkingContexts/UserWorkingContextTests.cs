using System.Reflection;
using CompanyERP.Administration.Domain.WorkingContexts;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;

namespace CompanyERP.Administration.Tests.WorkingContexts;

public sealed class UserWorkingContextTests
{
    private static readonly DateTimeOffset First = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_row_remembers_one_choice_of_one_person_in_one_company()
    {
        var row = UserWorkingContext.Create(7, 1001, 1010, null, First);

        row.UserId.ShouldBe(7);
        row.WorkingCompanyId.ShouldBe(1001);
        row.LastBranchId.ShouldBe(1010);
        row.LastFinancialPeriodId.ShouldBeNull();
        row.UsedAt.ShouldBe(First);
    }

    [Fact]
    public void Remembering_again_replaces_the_branch_and_period_and_the_time()
    {
        var row = UserWorkingContext.Create(7, 1001, 1010, null, First);

        row.Remember(1011, 1052, First.AddHours(2));

        row.LastBranchId.ShouldBe(1011);
        row.LastFinancialPeriodId.ShouldBe(1052);
        row.UsedAt.ShouldBe(First.AddHours(2));
        row.WorkingCompanyId.ShouldBe(1001, "which company it is about never changes");
        row.UserId.ShouldBe(7);
    }

    [Fact]
    public void No_branch_chosen_is_remembered_as_none()
    {
        var row = UserWorkingContext.Create(7, 1001, 1010, null, First);

        row.Remember(null, null, First.AddMinutes(1));

        row.LastBranchId.ShouldBeNull();
    }

    [Fact]
    public void It_is_not_audited_because_the_choice_is_one_entry_the_handler_writes()
    {
        typeof(UserWorkingContext).IsDefined(typeof(NotAuditedAttribute), inherit: true).ShouldBeTrue();
    }

    [Fact]
    public void It_is_not_company_data_so_it_can_be_read_across_the_companies_a_person_has_used()
    {
        typeof(UserWorkingContext).IsAssignableTo(typeof(AuditableEntity)).ShouldBeTrue();
        typeof(UserWorkingContext).IsAssignableTo(typeof(ICompanyScoped)).ShouldBeFalse();

        // The table standard reserves these three names for rows the platform scopes; this row is about a person, and names its company otherwise.
        foreach (var reserved in new[] { "CompanyId", "BranchId", "FinancialPeriodId" })
        {
            typeof(UserWorkingContext).GetProperty(reserved, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).ShouldBeNull(reserved);
        }
    }
}
