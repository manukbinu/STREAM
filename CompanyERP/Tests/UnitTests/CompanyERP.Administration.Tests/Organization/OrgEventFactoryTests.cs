using CompanyERP.Administration.Application.Organization;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Contracts.Organization;

namespace CompanyERP.Administration.Tests.Organization;

public sealed class OrgEventFactoryTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 9, 10, 15, 30, 123, TimeSpan.Zero);

    // ---- which kind of change ----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(RowChange.Added, false, false, OrgChangeKind.Created)]
    [InlineData(RowChange.Modified, false, false, OrgChangeKind.Updated)]
    [InlineData(RowChange.Modified, true, true, OrgChangeKind.Updated)]
    [InlineData(RowChange.Modified, false, true, OrgChangeKind.Deleted)]
    [InlineData(RowChange.Modified, true, false, OrgChangeKind.Restored)]
    [InlineData(RowChange.Removed, false, false, OrgChangeKind.Deleted)]
    [InlineData(RowChange.Removed, false, true, OrgChangeKind.Deleted)]
    public void Each_transition_of_a_row_is_one_kind_of_change(RowChange change, bool wasDeleted, bool isDeleted, OrgChangeKind expected)
    {
        OrgEventFactory.KindOf(change, wasDeleted, isDeleted).ShouldBe(expected);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void A_row_that_is_unchanged_is_not_news(bool wasDeleted, bool isDeleted)
    {
        OrgEventFactory.KindOf(RowChange.None, wasDeleted, isDeleted).ShouldBeNull();
    }

    [Fact]
    public void A_new_row_that_is_already_flagged_deleted_is_still_a_creation()
    {
        OrgEventFactory.KindOf(RowChange.Added, false, true).ShouldBe(OrgChangeKind.Created);
    }

    // ---- what the event says -----------------------------------------------------------------------------------------------------

    private static Company Company(string code = "ABC", string name = "ABC Company", bool active = true) =>
        Company_Create(code, name, active);

    private static Company Company_Create(string code, string name, bool active) =>
        CompanyERP.Administration.Domain.Companies.Company.Create(new CompanyProfile(code, name), active);

    [Fact]
    public void A_company_event_carries_the_company_as_it_is_after_the_change()
    {
        var company = Company("abc-1", "ABC Company", active: false);

        var evt = OrgEventFactory.ForCompany(company, OrgChangeKind.Updated, changedBy: 42, At);

        evt.Entity.ShouldBe(OrgEntities.Company);
        evt.Change.ShouldBe(OrgChangeKind.Updated);
        evt.Id.ShouldBe(company.Id);
        evt.CompanyId.ShouldBe(company.Id, "for a company the company is itself");
        evt.Code.ShouldBe("abc-1", "as typed: the copy shows what people see");
        evt.Name.ShouldBe("ABC Company");
        evt.IsActive.ShouldBeFalse();
        evt.IsDeleted.ShouldBeFalse();
        evt.ChangedBy.ShouldBe(42);
        evt.OccurredAt.ShouldBe(At);
        evt.EventId.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public void A_removed_company_is_deleted_whatever_its_flag_still_says()
    {
        var evt = OrgEventFactory.ForCompany(Company(), OrgChangeKind.Deleted, 1, At);

        evt.IsDeleted.ShouldBeTrue("the flag is set when the row is saved, which is after the event is made");
    }

    [Fact]
    public void Every_event_has_an_id_of_its_own()
    {
        var company = Company();

        var first = OrgEventFactory.ForCompany(company, OrgChangeKind.Created, 1, At);
        var second = OrgEventFactory.ForCompany(company, OrgChangeKind.Created, 1, At);

        first.EventId.ShouldNotBe(second.EventId, "the receiver recognises a repeated delivery by the id, so two changes must never share one");
    }

    [Fact]
    public void A_branch_event_names_the_company_it_belongs_to()
    {
        var branch = Branch.Create(new BranchProfile("DXB", "Dubai Branch"), isActive: true);

        var evt = OrgEventFactory.ForBranch(branch, workingCompanyId: 1001, OrgChangeKind.Created, changedBy: 7, At);

        evt.Entity.ShouldBe(OrgEntities.Branch);
        evt.Change.ShouldBe(OrgChangeKind.Created);
        evt.CompanyId.ShouldBe(1001, "a new branch is stamped with its company only when it is saved, so the company it is made in is what the event says");
        evt.Code.ShouldBe("DXB");
        evt.Name.ShouldBe("Dubai Branch");
        evt.IsActive.ShouldBeTrue();
        evt.IsDeleted.ShouldBeFalse();
        evt.ChangedBy.ShouldBe(7);
    }

    [Fact]
    public void A_removed_branch_is_deleted_whatever_its_flag_still_says()
    {
        var evt = OrgEventFactory.ForBranch(Branch.Create(new BranchProfile("DXB", "Dubai Branch")), 1001, OrgChangeKind.Deleted, 1, At);

        evt.IsDeleted.ShouldBeTrue();
    }

    [Fact]
    public void The_events_of_a_republish_are_synced_and_never_a_creation()
    {
        var evt = OrgEventFactory.ForCompany(Company(), OrgChangeKind.Synced, 1, At);

        evt.Change.ShouldBe(OrgChangeKind.Synced);
        evt.Change.ShouldNotBe(OrgChangeKind.Created, "only a creation gives its maker access, and a rebuild must never give anyone anything");
    }
}
