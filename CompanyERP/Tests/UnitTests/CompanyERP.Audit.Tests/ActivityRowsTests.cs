using CompanyERP.Audit.Application.Querying;
using CompanyERP.Contracts.Activity;

namespace CompanyERP.Audit.Tests;

public sealed class ActivityRowsTests
{
    [Fact]
    public void An_update_changed_the_properties_it_recorded_and_a_create_all_of_them()
    {
        ActivityRows.ChangedPropertiesOf("""{"displayName":"Ada"}""", """{"displayName":"Ada L."}""").ShouldBe(["displayName"]);
        ActivityRows.ChangedPropertiesOf(null, """{"username":"ada","email":"a@x.test","isActive":true}""").ShouldBe(["email", "isActive", "username"]);
    }

    [Fact]
    public void A_removal_has_only_the_values_before_and_they_are_what_it_changed()
    {
        ActivityRows.ChangedPropertiesOf("""{"name":"Acme","code":"A"}""", null).ShouldBe(["code", "name"]);
    }

    [Fact]
    public void A_property_is_named_once_and_they_come_in_alphabetical_order()
    {
        ActivityRows.ChangedPropertiesOf("""{"b":1,"a":1,"c":1}""", """{"a":2,"d":1,"B":1}""").ShouldBe(["a", "B", "b", "c", "d"]);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("not json", "[1,2]")]
    [InlineData("\"text\"", "42")]
    public void An_entry_that_recorded_no_values_changed_no_properties(string? oldValues, string? newValues)
    {
        ActivityRows.ChangedPropertiesOf(oldValues, newValues).ShouldBeEmpty();
    }

    [Fact]
    public void The_names_a_writer_gave_are_read_from_the_labels_and_only_from_there()
    {
        var names = ActivityLabels.Read("""{"label":"Linus","labels":{"record":"Linus Other","company":"Acme","branch":"Main","financialPeriod":"December 2026","values":{"roleId":{"3":"Accountant"}}}}""");

        names.ShouldBe(new ActivityLabels.Names("Acme", "Main", "December 2026"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("""{"label":"Linus"}""")]
    [InlineData("""{"labels":"not an object"}""")]
    [InlineData("""{"labels":{"company":7,"branch":null}}""")]
    [InlineData("[1]")]
    [InlineData("not json")]
    public void Metadata_without_the_names_names_nothing(string? metadata)
    {
        ActivityLabels.Read(metadata).ShouldBe(default);
    }

    [Fact]
    public void The_types_the_screen_offers_are_the_constants_each_once_in_order()
    {
        var all = ActivityTypes.All;

        // unique, and in order
        all.ToList().ShouldBe([.. all.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
        all.ShouldContain(ActivityTypes.Login);
        all.ShouldContain(ActivityTypes.FailedLogin);
        all.ShouldContain(ActivityTypes.GrantPermission);
        all.ShouldContain(ActivityTypes.ChangeActiveFinancialPeriod);
        all.ShouldContain(ActivityTypes.ReopenFinancialYear);
        all.ShouldContain(ActivityTypes.SecurityAlert);
        all.ShouldNotContain("audit", StringComparer.OrdinalIgnoreCase, "the destination names are not activity types");
        all.Count.ShouldBe(
            typeof(ActivityTypes).GetFields().Count(field => field is { IsLiteral: true } && field.FieldType == typeof(string)),
            "one for every constant: a new one cannot be forgotten");
    }
}
