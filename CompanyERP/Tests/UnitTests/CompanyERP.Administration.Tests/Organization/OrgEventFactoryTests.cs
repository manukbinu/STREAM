using CompanyERP.Administration.Application.Organization;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Tests.Support;
using CompanyERP.Contracts.Organization;

namespace CompanyERP.Administration.Tests.Organization;

public sealed class OrgEventFactoryTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 9, 10, 15, 30, 123, TimeSpan.Zero);

    private static readonly System.Text.Json.JsonSerializerOptions Web = new(System.Text.Json.JsonSerializerDefaults.Web);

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

    // ---- a financial year or period ----------------------------------------------------------------------------------------------

    [Fact]
    public void A_year_event_carries_the_year_as_it_is_after_the_change_with_its_days_and_status_and_the_company_it_is_being_made_in()
    {
        var year = Calendars.Year("FY2026", "Twenty twenty-six").WithCompany(0);

        var evt = OrgEventFactory.ForFinancialYear(year, workingCompanyId: 1001, OrgChangeKind.Created, changedBy: 42, At);

        evt.Entity.ShouldBe(OrgEntities.FinancialYear);
        evt.Entity.ShouldBe("financial-year");
        evt.Change.ShouldBe(OrgChangeKind.Created);
        evt.Id.ShouldBe(year.Id);
        evt.CompanyId.ShouldBe(1001, "a new year has not been stamped with its company yet");
        evt.Code.ShouldBe("FY2026");
        evt.Name.ShouldBe("Twenty twenty-six");
        evt.IsActive.ShouldBeTrue();
        evt.IsDeleted.ShouldBeFalse();
        evt.ChangedBy.ShouldBe(42);
        evt.OccurredAt.ShouldBe(At);
        evt.StartDate.ShouldBe(Calendars.D(2026, 1, 1));
        evt.EndDate.ShouldBe(Calendars.D(2026, 12, 31));
        evt.Status.ShouldBe("Draft");
        evt.SequenceNumber.ShouldBeNull();
        evt.FinancialYearId.ShouldBeNull();
    }

    [Fact]
    public void A_year_that_has_its_company_says_that_one_and_a_deleted_one_is_deleted_whatever_its_flag_still_says()
    {
        var year = Calendars.Year().InCompany(7);

        var evt = OrgEventFactory.ForFinancialYear(year, workingCompanyId: 1001, OrgChangeKind.Deleted, changedBy: 1, At);

        evt.CompanyId.ShouldBe(7);
        evt.IsDeleted.ShouldBeTrue();
        evt.Status.ShouldBe("Draft");

        var (opened, periods) = Calendars.Opened();
        OrgEventFactory.ForFinancialYear(opened, 1001, OrgChangeKind.Updated, 1, At).Status.ShouldBe("Open");
        _ = periods;
    }

    [Fact]
    public void A_period_event_carries_its_days_status_number_and_the_year_it_belongs_to()
    {
        var (year, periods) = Calendars.Draft();
        var december = periods[11];

        var evt = OrgEventFactory.ForFinancialPeriod(december, workingCompanyId: 1001, OrgChangeKind.Updated, changedBy: 9, At);

        evt.Entity.ShouldBe(OrgEntities.FinancialPeriod);
        evt.Entity.ShouldBe("financial-period");
        evt.Id.ShouldBe(december.Id);
        evt.CompanyId.ShouldBe(1001);
        evt.Code.ShouldBe("2026-12");
        evt.Name.ShouldBe("December 2026");
        evt.StartDate.ShouldBe(Calendars.D(2026, 12, 1));
        evt.EndDate.ShouldBe(Calendars.D(2026, 12, 31));
        evt.Status.ShouldBe("Draft");
        evt.SequenceNumber.ShouldBe(12);
        evt.FinancialYearId.ShouldBe(year.Id);
    }

    [Fact]
    public void The_new_members_are_left_out_of_a_company_or_branch_event_so_what_those_say_is_exactly_what_it_always_said()
    {
        var company = Company();
        var json = System.Text.Json.JsonSerializer.Serialize(OrgEventFactory.ForCompany(company, OrgChangeKind.Created, 1, At), Web);

        System.Text.Json.JsonDocument.Parse(json).RootElement.EnumerateObject().Select(property => property.Name).Order().ShouldBe(
            ["change", "changedBy", "code", "companyId", "entity", "eventId", "id", "isActive", "isDeleted", "name", "occurredAt"]);

        var (_, periods) = Calendars.Draft();
        var periodJson = System.Text.Json.JsonSerializer.Serialize(OrgEventFactory.ForFinancialPeriod(periods[0], 1, OrgChangeKind.Created, 1, At), Web);
        System.Text.Json.JsonDocument.Parse(periodJson).RootElement.GetProperty("startDate").GetString().ShouldBe("2026-01-01", "a calendar date is written as one");
    }
}
