using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Contracts.Organization;
using Microsoft.Extensions.Configuration;

namespace CompanyERP.Persistence.Tests;

/// <summary>
/// Who is told about a change of a company, branch, financial year or financial period: the destinations that subscribe to that kind of record. Identity, which keeps a copy of
/// companies and branches only, is never sent a year or a period unless its configuration says it keeps a copy of them; the audit service is told about activity and nothing else.
/// </summary>
public sealed class OutboxSubscriptionTests
{
    private static OutboxOptions Bind(Dictionary<string, string?> settings)
    {
        var options = new OutboxOptions();
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build().GetSection(OutboxOptions.SectionName).Bind(options);
        return options;
    }

    private static readonly Dictionary<string, string?> TodaysConfiguration = new()
    {
        ["Outbox:Destinations:audit:BaseUrl"] = "http://localhost:7203",
        ["Outbox:Destinations:identity:BaseUrl"] = "http://localhost:7201",
        ["Outbox:Destinations:identity:Path"] = "/internal/v1/org-events",
    };

    [Fact]
    public void A_destination_that_says_nothing_is_told_about_companies_and_branches_and_nothing_else()
    {
        var options = Bind(TodaysConfiguration);

        options.OrgDestinationsFor(OrgEntities.Company).ShouldBe(["identity"]);
        options.OrgDestinationsFor(OrgEntities.Branch).ShouldBe(["identity"]);
        options.OrgDestinationsFor(OrgEntities.FinancialYear).ShouldBeEmpty("Identity keeps no copy of years");
        options.OrgDestinationsFor(OrgEntities.FinancialPeriod).ShouldBeEmpty("nor of periods");
        options.Destinations["identity"].Entities.ShouldBeNull();
    }

    [Fact]
    public void The_audit_service_is_never_a_destination_of_organizational_records_whatever_it_says()
    {
        var settings = new Dictionary<string, string?>(TodaysConfiguration)
        {
            ["Outbox:Destinations:audit:Entities:0"] = "company",
            ["Outbox:Destinations:audit:Entities:1"] = "financial-period",
        };
        var options = Bind(settings);

        options.OrgDestinationsFor(OrgEntities.Company).ShouldBe(["identity"]);
        options.OrgDestinationsFor(OrgEntities.FinancialPeriod).ShouldBeEmpty();
    }

    [Fact]
    public void A_service_that_keeps_a_copy_of_the_periods_says_so_and_is_told_about_exactly_what_it_named()
    {
        var settings = new Dictionary<string, string?>(TodaysConfiguration)
        {
            ["Outbox:Destinations:inventory:BaseUrl"] = "http://localhost:7301",
            ["Outbox:Destinations:inventory:Path"] = "/internal/v1/org-replica",
            ["Outbox:Destinations:inventory:Entities:0"] = "branch",
            ["Outbox:Destinations:inventory:Entities:1"] = "financial-period",
        };
        var options = Bind(settings);

        options.Destinations["inventory"].Entities.ShouldBe(["branch", "financial-period"], "what the configuration says, not that list added to the default one");
        options.OrgDestinationsFor(OrgEntities.FinancialPeriod).ShouldBe(["inventory"]);
        options.OrgDestinationsFor(OrgEntities.FinancialYear).ShouldBeEmpty();
        options.OrgDestinationsFor(OrgEntities.Branch).Order().ShouldBe(["identity", "inventory"]);
        options.OrgDestinationsFor(OrgEntities.Company).ShouldBe(["identity"], "it did not ask for companies, so it is not sent them");
    }

    [Fact]
    public void Names_are_not_case_sensitive_and_a_destination_may_name_nothing_at_all()
    {
        var options = new OutboxOptions
        {
            Destinations =
            {
                ["audit"] = new OutboxDestinationOptions(),
                ["Years"] = new OutboxDestinationOptions { Entities = ["Financial-Year"] },
                ["silent"] = new OutboxDestinationOptions { Entities = [] },
            },
        };

        options.OrgDestinationsFor(OrgEntities.FinancialYear).ShouldBe(["Years"]);
        options.OrgDestinationsFor(OrgEntities.Company).ShouldBeEmpty("neither the audit service nor a destination that named nothing");
        options.Destinations["silent"].Subscribes(OrgEntities.Company).ShouldBeFalse();
    }

    [Fact]
    public void The_default_subscription_is_the_companies_and_the_branches()
    {
        OrgEntities.DefaultSubscription.ShouldBe([OrgEntities.Company, OrgEntities.Branch]);
        new OutboxDestinationOptions().Subscribes(OrgEntities.Company).ShouldBeTrue();
        new OutboxDestinationOptions().Subscribes(OrgEntities.Branch).ShouldBeTrue();
        new OutboxDestinationOptions().Subscribes(OrgEntities.FinancialYear).ShouldBeFalse();
        new OutboxDestinationOptions().Subscribes(OrgEntities.FinancialPeriod).ShouldBeFalse();
    }
}
