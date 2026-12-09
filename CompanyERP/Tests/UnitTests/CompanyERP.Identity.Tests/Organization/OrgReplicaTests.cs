using System.Text.Json;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Organization;
using CompanyERP.Identity.Application.Organization;
using CompanyERP.Identity.Domain.Organization;
using Microsoft.Extensions.Time.Testing;

namespace CompanyERP.Identity.Tests.Organization;

/// <summary>Identity's copies of Administration's companies and branches: the newest change wins, a repeat or a late one changes nothing, whatever kind of change it was.</summary>
public sealed class OrgCopyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_copy_is_made_from_the_first_event_and_keeps_the_sources_id()
    {
        var company = OrgCompany.CreateCopy(42, "ACME", "Acme Ltd", isActive: true, isSourceDeleted: false, T0);

        company.Id.ShouldBe(42);
        company.Code.ShouldBe("ACME");
        company.Name.ShouldBe("Acme Ltd");
        company.IsUsable.ShouldBeTrue();
        company.SourceChangedAt.ShouldBe(T0);
    }

    [Fact]
    public void A_newer_change_replaces_everything_the_event_says()
    {
        var company = OrgCompany.CreateCopy(1, "A", "Old", true, false, T0);

        company.Apply("B", "New", isActive: false, isSourceDeleted: false, T0.AddSeconds(1)).ShouldBeTrue();

        company.Code.ShouldBe("B");
        company.Name.ShouldBe("New");
        company.IsActive.ShouldBeFalse();
        company.IsUsable.ShouldBeFalse();
        company.SourceChangedAt.ShouldBe(T0.AddSeconds(1));
    }

    [Fact]
    public void An_equal_or_older_change_is_ignored_and_changes_nothing()
    {
        var company = OrgCompany.CreateCopy(1, "A", "Name", true, false, T0);

        company.Apply("X", "Other", false, true, T0).ShouldBeFalse("the same moment: a repeat");
        company.Apply("X", "Other", false, true, T0.AddTicks(-1)).ShouldBeFalse("older");
        company.Apply("X", "Other", false, true, T0.AddDays(-1)).ShouldBeFalse("older");

        company.Code.ShouldBe("A");
        company.Name.ShouldBe("Name");
        company.IsActive.ShouldBeTrue();
        company.IsSourceDeleted.ShouldBeFalse();
        company.SourceChangedAt.ShouldBe(T0);
    }

    [Fact]
    public void Events_that_arrive_out_of_order_end_with_the_newest_state()
    {
        var company = OrgCompany.CreateCopy(1, "A", "Created", true, false, T0.AddSeconds(2));

        company.Apply("A", "Renamed", true, false, T0.AddSeconds(1)).ShouldBeFalse("the rename came before the state held, and arrived after it");
        company.Apply("A", "Newest", true, false, T0.AddSeconds(3)).ShouldBeTrue();

        company.Name.ShouldBe("Newest");
    }

    [Fact]
    public void A_deletion_is_kept_as_a_flag_and_a_restore_brings_the_company_back()
    {
        var company = OrgCompany.CreateCopy(1, "A", "Name", true, false, T0);

        company.Apply("A", "Name", true, isSourceDeleted: true, T0.AddSeconds(1)).ShouldBeTrue();
        company.IsSourceDeleted.ShouldBeTrue();
        company.IsUsable.ShouldBeFalse();
        company.IsDeleted.ShouldBeFalse("the copy itself is never soft-deleted: it is the source that deleted the company");

        company.Apply("A", "Name", true, isSourceDeleted: false, T0.AddSeconds(2)).ShouldBeTrue();
        company.IsUsable.ShouldBeTrue();
    }

    [Fact]
    public void A_company_switched_off_is_not_usable_and_switching_it_on_makes_it_usable()
    {
        var company = OrgCompany.CreateCopy(1, "A", "Name", isActive: false, false, T0);
        company.IsUsable.ShouldBeFalse();

        company.Apply("A", "Name", true, false, T0.AddSeconds(1));
        company.IsUsable.ShouldBeTrue();
    }

    [Fact]
    public void Times_are_compared_to_the_microsecond_in_utc_as_the_database_keeps_them()
    {
        var company = OrgCompany.CreateCopy(1, "A", "Name", true, false, T0.AddTicks(7));

        // What was stored is rounded down to a microsecond: the same event again, with its extra ticks, is not newer than what the copy holds.
        company.SourceChangedAt.ShouldBe(T0);
        company.Apply("A", "Name", true, false, T0.AddTicks(7)).ShouldBeFalse();
        company.Apply("A", "Name", true, false, T0.AddTicks(9)).ShouldBeFalse();

        // The same instant written with another offset is the same instant.
        company.Apply("B", "Name", true, false, T0.ToOffset(TimeSpan.FromHours(2))).ShouldBeFalse();
        company.Apply("B", "Name", true, false, T0.AddMilliseconds(1).ToOffset(TimeSpan.FromHours(2))).ShouldBeTrue();
        company.SourceChangedAt.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void A_branch_copy_follows_the_same_rules_and_keeps_its_company()
    {
        var branch = OrgBranch.CreateCopy(7, 1, "B1", "Main", true, false, T0);

        branch.Id.ShouldBe(7);
        branch.OrgCompanyId.ShouldBe(1);
        branch.Apply("B1", "Main office", true, false, T0).ShouldBeFalse();
        branch.Apply("B1", "Main office", isActive: false, isSourceDeleted: true, T0.AddSeconds(1)).ShouldBeTrue();

        branch.Name.ShouldBe("Main office");
        branch.IsUsable.ShouldBeFalse();
        branch.OrgCompanyId.ShouldBe(1);
    }

    [Fact]
    public void Access_rows_say_which_company_and_branch_they_give_and_are_not_the_platforms_scope_columns()
    {
        var company = UserOrgAccess.ToCompany(5, 10);
        var branch = UserOrgAccess.ToBranch(5, 10, 101);

        company.CoversAllBranches.ShouldBeTrue();
        company.OrgBranchId.ShouldBeNull();
        branch.CoversAllBranches.ShouldBeFalse();
        branch.OrgBranchId.ShouldBe(101);
        (company.UserId, company.OrgCompanyId, branch.OrgCompanyId).ShouldBe((5, 10, 10));
    }
}

/// <summary>The person who creates a company or a branch is given access to it, once, and only as much as it makes sense to give.</summary>
public sealed class CreatorAccessTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private static OrgChangedEvent Company(OrgChangeKind kind = OrgChangeKind.Created, long id = 10, long changedBy = 5) =>
        new(Guid.NewGuid(), T0, OrgEntities.Company, kind, id, id, "C", "Company", true, false, changedBy);

    private static OrgChangedEvent Branch(OrgChangeKind kind = OrgChangeKind.Created, long id = 101, long company = 10, long changedBy = 5) =>
        new(Guid.NewGuid(), T0, OrgEntities.Branch, kind, id, company, "B", "Branch", true, false, changedBy);

    private static CreatorState Person(params ScopeAccess[] rows) => new(5, false, false, rows);

    private static string Keys(IEnumerable<ScopeAccess> rows) => string.Join(",", rows.Select(row => $"{row.CompanyId}/{(row.BranchId is { } branch ? branch.ToString(System.Globalization.CultureInfo.InvariantCulture) : "*")}"));

    [Fact]
    public void The_creator_of_a_company_is_given_every_branch_of_it()
    {
        var plan = CreatorAccess.Plan(Company(), Person());

        Keys(plan.Add).ShouldBe("10/*");
        plan.Remove.ShouldBeEmpty();
    }

    [Fact]
    public void A_creator_who_already_has_the_whole_company_gets_nothing_so_receiving_the_event_again_changes_nothing()
    {
        CreatorAccess.Plan(Company(), Person(new ScopeAccess(10, null))).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Stray_branch_rows_for_a_brand_new_company_are_replaced_by_the_whole_company()
    {
        var plan = CreatorAccess.Plan(Company(), Person(new ScopeAccess(10, 101)));

        Keys(plan.Add).ShouldBe("10/*");
        Keys(plan.Remove).ShouldBe("10/101");
    }

    [Fact]
    public void The_creator_of_a_branch_is_given_it_when_they_have_a_list_of_branches_in_that_company()
    {
        var plan = CreatorAccess.Plan(Branch(id: 103), Person(new ScopeAccess(10, 101), new ScopeAccess(10, 102)));

        Keys(plan.Add).ShouldBe("10/103");
        plan.Remove.ShouldBeEmpty();
    }

    [Fact]
    public void A_creator_with_every_branch_of_the_company_needs_nothing_for_a_new_one()
    {
        CreatorAccess.Plan(Branch(), Person(new ScopeAccess(10, null))).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_creator_with_no_access_to_the_company_is_given_no_branch_of_it()
    {
        CreatorAccess.Plan(Branch(), Person()).IsEmpty.ShouldBeTrue();
        CreatorAccess.Plan(Branch(), Person(new ScopeAccess(20, null))).IsEmpty.ShouldBeTrue("access to another company is not access to this one");
    }

    [Fact]
    public void A_creator_who_has_the_branch_already_gets_nothing_more()
    {
        CreatorAccess.Plan(Branch(id: 101), Person(new ScopeAccess(10, 101), new ScopeAccess(10, 102))).IsEmpty.ShouldBeTrue();
    }

    [Theory]
    [InlineData(OrgChangeKind.Updated)]
    [InlineData(OrgChangeKind.Deleted)]
    [InlineData(OrgChangeKind.Restored)]
    [InlineData(OrgChangeKind.Synced)]
    public void Only_a_creation_gives_access_whatever_else_happens_to_the_company_or_branch(OrgChangeKind kind)
    {
        CreatorAccess.Plan(Company(kind), Person()).IsEmpty.ShouldBeTrue();
        CreatorAccess.Plan(Branch(kind), Person(new ScopeAccess(10, 101))).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void The_system_and_people_with_every_company_are_never_given_rows()
    {
        CreatorAccess.Plan(Company(), new CreatorState(1, IsSystem: true, false, [])).IsEmpty.ShouldBeTrue();
        CreatorAccess.Plan(Company(), new CreatorState(5, false, HasAllCompaniesAccess: true, [])).IsEmpty.ShouldBeTrue();
        CreatorAccess.Plan(Branch(), new CreatorState(5, false, HasAllCompaniesAccess: true, [new ScopeAccess(10, 101)])).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Nobody_to_give_it_to_is_not_an_error()
    {
        CreatorAccess.Plan(Company(), null).IsEmpty.ShouldBeTrue();
    }
}

/// <summary>What one event must satisfy to be applied, and what a batch may hold. A bad event is rejected alone.</summary>
public sealed class OrgChangedEventValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private static readonly OrgChangedEventValidator Validator = new(new FakeTimeProvider(Now));

    private static OrgChangedEvent Good() =>
        new(Guid.NewGuid(), Now.AddMinutes(-1), OrgEntities.Branch, OrgChangeKind.Updated, 101, 10, "B1", "Main", true, false, 5);

    private static string[] Problems(OrgChangedEvent change) => [.. Validator.Validate(change).Errors.Select(error => error.ErrorMessage)];

    [Fact]
    public void A_good_event_has_no_problems()
    {
        Problems(Good()).ShouldBeEmpty();
        Problems(Good() with { Entity = OrgEntities.Company, Id = 10, CompanyId = 10 }).ShouldBeEmpty();
    }

    [Fact]
    public void Each_field_has_its_rule()
    {
        Problems(Good() with { EventId = Guid.Empty }).ShouldContain("eventId is required.");
        Problems(Good() with { Entity = "branchy" }).ShouldContain(problem => problem.StartsWith("entity must be", StringComparison.Ordinal));
        Problems(Good() with { Change = (OrgChangeKind)99 }).ShouldContain("change is not a known kind of change.");
        Problems(Good() with { Id = 0 }).ShouldContain("id must be a positive id.");
        Problems(Good() with { CompanyId = -1 }).ShouldContain("companyId must be a positive id.");
        Problems(Good() with { Code = " " }).ShouldContain("code is required.");
        Problems(Good() with { Code = new string('c', 51) }).ShouldContain("code is at most 50 characters.");
        Problems(Good() with { Name = "" }).ShouldContain("name is required.");
        Problems(Good() with { Name = new string('n', 201) }).ShouldContain("name is at most 200 characters.");
        Problems(Good() with { ChangedBy = 0 }).ShouldContain("changedBy must be a positive id.");
        Problems(Good() with { OccurredAt = default }).ShouldContain("occurredAt is required.");
    }

    [Fact]
    public void The_longest_code_and_name_are_allowed_and_spaces_around_them_do_not_count()
    {
        Problems(Good() with { Code = new string('c', 50), Name = new string('n', 200) }).ShouldBeEmpty();
        Problems(Good() with { Code = "  " + new string('c', 50) + "  " }).ShouldBeEmpty();
    }

    [Fact]
    public void For_a_company_the_company_id_is_its_own_id()
    {
        Problems(Good() with { Entity = OrgEntities.Company, Id = 10, CompanyId = 11 }).ShouldContain("For a company, companyId is its own id.");
    }

    [Fact]
    public void An_event_from_the_future_is_refused_so_it_cannot_freeze_a_copy_against_every_later_change()
    {
        Problems(Good() with { OccurredAt = Now.AddMinutes(4) }).ShouldBeEmpty("a little clock difference is normal");
        Problems(Good() with { OccurredAt = Now.AddMinutes(6) }).ShouldContain("occurredAt is in the future.");
    }

    [Fact]
    public void A_batch_holds_at_most_five_hundred_events()
    {
        var validator = new ApplyOrgChangesValidator();

        static ApplyOrgChangesCommand Batch(int events) => new(new ActivityEventBatch([.. Enumerable.Repeat(JsonDocument.Parse("{}").RootElement, events)]));

        validator.Validate(Batch(500)).IsValid.ShouldBeTrue();
        validator.Validate(Batch(501)).IsValid.ShouldBeFalse();
        validator.Validate(Batch(0)).IsValid.ShouldBeTrue();
    }
}

/// <summary>The receiver reads what the sender writes: one JSON shape, camelCase with enums as words, from the platform's own settings.</summary>
public sealed class OrgEventJsonTests
{
    [Fact]
    public void An_event_written_with_the_platforms_activity_settings_is_read_back_by_the_receiver()
    {
        var sent = new OrgChangedEvent(Guid.NewGuid(), new DateTimeOffset(2026, 12, 9, 10, 15, 30, 123, TimeSpan.Zero), OrgEntities.Branch, OrgChangeKind.Restored, 101, 10, "B1", "Main", true, true, 5);

        var json = JsonSerializer.Serialize(sent, ActivityJson.Options);
        var received = JsonSerializer.Deserialize<OrgChangedEvent>(json, ApplyOrgChangesHandler.JsonOptions);

        received.ShouldBe(sent);
        json.ShouldContain("\"change\":\"Restored\"", Case.Sensitive, "enums travel as words");
        json.ShouldContain("\"companyId\":10", Case.Sensitive, "names are camelCase");
    }

    [Fact]
    public void The_receivers_settings_are_the_senders_settings()
    {
        ApplyOrgChangesHandler.JsonOptions.PropertyNamingPolicy.ShouldBe(ActivityJson.Options.PropertyNamingPolicy);
        ApplyOrgChangesHandler.JsonOptions.PropertyNameCaseInsensitive.ShouldBe(ActivityJson.Options.PropertyNameCaseInsensitive);
        ApplyOrgChangesHandler.JsonOptions.NumberHandling.ShouldBe(ActivityJson.Options.NumberHandling);
        ApplyOrgChangesHandler.JsonOptions.Converters.Select(converter => converter.GetType()).ShouldBe(ActivityJson.Options.Converters.Select(converter => converter.GetType()));
    }
}
