using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Tests.Support;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using static CompanyERP.Administration.Tests.Support.Calendars;

namespace CompanyERP.Administration.Tests.Financial;

/// <summary>Every rule on what the forms of a financial year and a financial period send, each reported against the field it is about.</summary>
public sealed class FinancialValidatorTests
{
    private static Dictionary<string, string[]> Failures<T>(IValidator<T> validator, T command) =>
        validator.Validate(command).Errors
            .GroupBy(failure => FieldKeys.Normalize(failure.PropertyName))
            .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorMessage).ToArray());

    // ---- a year -------------------------------------------------------------------------------------------------------------

    private static CreateFinancialYearInput ValidYear => new() { Code = "FY2026", Name = "2026", StartDate = D(2026, 1, 1), EndDate = D(2026, 12, 31) };

    private static Dictionary<string, string[]> CreateYear(CreateFinancialYearInput input) =>
        Failures<CreateFinancialYearCommand>(new CreateFinancialYearCommandValidator(), new CreateFinancialYearCommand(input));

    private static Dictionary<string, string[]> UpdateYear(FinancialYearInput input, uint? version = 1) =>
        Failures<UpdateFinancialYearCommand>(new UpdateFinancialYearCommandValidator(), new UpdateFinancialYearCommand(1, version, input));

    [Fact]
    public void A_year_with_a_code_a_name_and_its_days_is_valid_and_needs_no_pattern()
    {
        CreateYear(ValidYear).ShouldBeEmpty();
        CreateYear(ValidYear with { IsActive = false, PeriodPattern = "none" }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void The_year_code_is_required(string? code) => CreateYear(ValidYear with { Code = code }).ShouldFailWith("code", "Enter the financial year code.");

    [Theory]
    [InlineData("has space", "The code can use letters, digits, hyphens and underscores only.")]
    [InlineData("a.b", "The code can use letters, digits, hyphens and underscores only.")]
    public void The_year_code_is_letters_digits_hyphens_and_underscores(string code, string message) => CreateYear(ValidYear with { Code = code }).ShouldFailWith("code", message);

    [Fact]
    public void The_year_code_has_at_most_thirty_characters() =>
        CreateYear(ValidYear with { Code = new string('A', 31) }).ShouldFailWith("code", "The code can have at most 30 characters.");

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void The_year_name_is_required(string? name) => CreateYear(ValidYear with { Name = name }).ShouldFailWith("name", "Enter the financial year name.");

    [Fact]
    public void The_year_name_has_at_most_two_hundred_characters() =>
        CreateYear(ValidYear with { Name = new string('N', 201) }).ShouldFailWith("name", "The name can have at most 200 characters.");

    [Fact]
    public void Both_dates_of_a_year_are_required_and_each_is_reported_on_its_own_field()
    {
        var failures = CreateYear(ValidYear with { StartDate = null, EndDate = null });

        failures.ShouldFailWith("startDate", "Enter the start date.");
        failures.ShouldFailWith("endDate", "Enter the end date.");
    }

    [Theory]
    [InlineData("2026-12-31", "2026-12-31")]
    [InlineData("2026-12-31", "2026-01-01")]
    public void A_year_ends_after_it_starts_and_the_refusal_is_on_the_end_date(string start, string end)
    {
        var input = ValidYear with
        {
            StartDate = DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
            EndDate = DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture),
        };

        CreateYear(input).ShouldFailWith("endDate", "The end date must be after the start date.");
    }

    [Theory]
    [InlineData("weekly")]
    [InlineData("yearly")]
    public void A_pattern_that_is_not_one_is_refused_on_the_pattern(string pattern) =>
        CreateYear(ValidYear with { PeriodPattern = pattern }).ShouldFailWith("periodPattern", "The period pattern is monthly, quarterly or none.");

    [Fact]
    public void A_year_that_would_make_more_periods_than_there_may_be_is_refused_on_the_pattern_and_another_pattern_makes_it_valid()
    {
        var long_ = ValidYear with { EndDate = D(2040, 12, 31) };

        CreateYear(long_).ShouldFailWith("periodPattern", "That would make more than 120 periods. Choose quarterly or none, or shorter dates.");
        CreateYear(long_ with { PeriodPattern = "quarterly" }).ShouldBeEmpty();
        CreateYear(long_ with { PeriodPattern = "none" }).ShouldBeEmpty();
    }

    [Fact]
    public void A_save_of_a_year_has_the_same_rules_and_needs_the_version_it_was_based_on()
    {
        UpdateYear(ValidYear).ShouldBeEmpty();
        UpdateYear(ValidYear, version: null).ShouldFailWith("version", "Send the version of the financial year you are changing.");
        UpdateYear(ValidYear with { Code = "a b" }).ShouldFailWith("code", "The code can use letters, digits, hyphens and underscores only.");
    }

    // ---- a period -----------------------------------------------------------------------------------------------------------

    private static CreateFinancialPeriodInput ValidPeriod => new()
    {
        FinancialYearId = 1000,
        SequenceNumber = 6,
        Code = "2026-06",
        Name = "June 2026",
        StartDate = D(2026, 6, 1),
        EndDate = D(2026, 6, 30),
    };

    private static Dictionary<string, string[]> CreatePeriod(CreateFinancialPeriodInput input) =>
        Failures<CreateFinancialPeriodCommand>(new CreateFinancialPeriodCommandValidator(), new CreateFinancialPeriodCommand(input));

    private static Dictionary<string, string[]> UpdatePeriod(FinancialPeriodInput input, uint? version = 1) =>
        Failures<UpdateFinancialPeriodCommand>(new UpdateFinancialPeriodCommandValidator(), new UpdateFinancialPeriodCommand(1, version, input));

    [Fact]
    public void A_period_with_its_year_a_code_a_name_and_its_days_is_valid_and_a_number_is_optional_on_creation()
    {
        CreatePeriod(ValidPeriod).ShouldBeEmpty();
        CreatePeriod(ValidPeriod with { SequenceNumber = null }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(-4L)]
    public void A_period_needs_the_year_it_belongs_to(long? year) =>
        CreatePeriod(ValidPeriod with { FinancialYearId = year }).ShouldFailWith("financialYearId", "Choose the financial year the period belongs to.");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10_000)]
    public void The_number_of_a_period_is_between_one_and_nine_thousand_nine_hundred_and_ninety_nine(int number) =>
        CreatePeriod(ValidPeriod with { SequenceNumber = number }).ShouldFailWith("sequenceNumber", "The period number is between 1 and 9999.");

    [Fact]
    public void The_period_code_and_name_have_the_rules_of_every_code_and_name()
    {
        CreatePeriod(ValidPeriod with { Code = "" }).ShouldFailWith("code", "Enter the financial period code.");
        CreatePeriod(ValidPeriod with { Code = "a b" }).ShouldFailWith("code", "The code can use letters, digits, hyphens and underscores only.");
        CreatePeriod(ValidPeriod with { Name = " " }).ShouldFailWith("name", "Enter the financial period name.");
        CreatePeriod(ValidPeriod with { Name = new string('N', 201) }).ShouldFailWith("name", "The name can have at most 200 characters.");
    }

    [Fact]
    public void Both_dates_of_a_period_are_required_and_a_period_may_be_one_day_long_but_not_end_before_it_starts()
    {
        var missing = CreatePeriod(ValidPeriod with { StartDate = null, EndDate = null });
        missing.ShouldFailWith("startDate", "Enter the start date.");
        missing.ShouldFailWith("endDate", "Enter the end date.");

        CreatePeriod(ValidPeriod with { EndDate = D(2026, 6, 1) }).ShouldBeEmpty();
        CreatePeriod(ValidPeriod with { EndDate = D(2026, 5, 31) }).ShouldFailWith("endDate", "The end date cannot be before the start date.");
    }

    [Fact]
    public void A_save_of_a_period_has_the_same_rules_needs_the_version_and_the_number()
    {
        UpdatePeriod(ValidPeriod).ShouldBeEmpty();
        UpdatePeriod(ValidPeriod, version: null).ShouldFailWith("version", "Send the version of the financial period you are changing.");
        UpdatePeriod(ValidPeriod with { SequenceNumber = null }).ShouldFailWith("sequenceNumber", "Enter the period number.");
    }

    // ---- lists and reopenings ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("all")]
    [InlineData("Draft")]
    [InlineData("open")]
    [InlineData("CLOSED")]
    [InlineData("Locked")]
    public void A_list_may_be_narrowed_to_a_lifecycle_and_the_words_are_not_case_sensitive(string? lifecycle)
    {
        Failures<ListFinancialYearsQuery>(new ListFinancialYearsQueryValidator(), new ListFinancialYearsQuery(new PageRequest(), null, lifecycle)).ShouldBeEmpty();
        Failures<ListFinancialPeriodsQuery>(new ListFinancialPeriodsQueryValidator(), new ListFinancialPeriodsQuery(new PageRequest(), null, lifecycle, null)).ShouldBeEmpty();
    }

    [Fact]
    public void A_lifecycle_or_status_that_is_not_one_is_refused_on_its_field()
    {
        Failures<ListFinancialYearsQuery>(new ListFinancialYearsQueryValidator(), new ListFinancialYearsQuery(new PageRequest(), null, "archived"))
            .ShouldFailWith("lifecycle", "The lifecycle is Draft, Open, Closed or Locked.");
        Failures<ListFinancialPeriodsQuery>(new ListFinancialPeriodsQueryValidator(), new ListFinancialPeriodsQuery(new PageRequest(), "weird", null, null))
            .ShouldFailWith("status", "The status is all, active, inactive or deleted.");
    }

    [Fact]
    public void A_reason_may_be_missing_here_because_the_entity_says_it_is_required_but_not_too_long_to_keep()
    {
        Failures<ChangeFinancialYearStatusCommand>(new ChangeFinancialYearStatusCommandValidator(), new ChangeFinancialYearStatusCommand(1, FinancialAction.Reopen, null)).ShouldBeEmpty();
        Failures<ChangeFinancialYearStatusCommand>(new ChangeFinancialYearStatusCommandValidator(), new ChangeFinancialYearStatusCommand(1, FinancialAction.Reopen, new string('r', 500))).ShouldBeEmpty();
        Failures<ChangeFinancialYearStatusCommand>(new ChangeFinancialYearStatusCommandValidator(), new ChangeFinancialYearStatusCommand(1, FinancialAction.Reopen, new string('r', 501)))
            .ShouldFailWith("reason", "The reason can have at most 500 characters.");
        Failures<ChangeFinancialPeriodStatusCommand>(new ChangeFinancialPeriodStatusCommandValidator(), new ChangeFinancialPeriodStatusCommand(1, FinancialAction.Reopen, new string('r', 501)))
            .ShouldFailWith("reason", "The reason can have at most 500 characters.");
    }
}
