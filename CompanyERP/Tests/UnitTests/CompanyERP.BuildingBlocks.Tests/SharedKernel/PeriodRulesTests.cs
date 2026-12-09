using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.BuildingBlocks.Tests.SharedKernel;

/// <summary>The posting checks of a financial period, as pure rules: the status, the dates, the words, the codes.</summary>
public sealed class PeriodRulesTests
{
    private static FinancialPeriodInfo Period(
        FinancialPeriodStatus status = FinancialPeriodStatus.Open,
        bool active = true,
        long company = 1,
        string start = "2026-12-01",
        string end = "2026-12-31") =>
        new(1052, company, "2026-12", "December 2026", DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture), status, active);

    [Fact]
    public void An_open_active_period_of_the_company_accepts_transactions()
    {
        PeriodRules.CheckStatus(Period(), companyId: 1).ShouldBeNull();
    }

    [Theory]
    [InlineData(FinancialPeriodStatus.Draft, true, PeriodCodes.NotOpen)]
    [InlineData(FinancialPeriodStatus.Open, false, PeriodCodes.NotOpen)]
    [InlineData(FinancialPeriodStatus.Closed, true, PeriodCodes.Closed)]
    [InlineData(FinancialPeriodStatus.Locked, true, PeriodCodes.Locked)]
    public void Only_an_open_active_period_accepts_transactions_and_each_refusal_has_its_own_code(FinancialPeriodStatus status, bool active, string code)
    {
        var failure = PeriodRules.CheckStatus(Period(status, active), companyId: 1);

        failure.ShouldNotBeNull();
        failure.Code.ShouldBe(code);
        failure.Type.ShouldBe(ErrorType.BusinessRule);
        failure.Message.ShouldStartWith("December 2026 is ", Case.Sensitive, "a person is told which period, in words they know");
    }

    [Fact]
    public void A_closed_period_says_so_in_the_words_the_plan_promised()
    {
        PeriodRules.CheckStatus(Period(FinancialPeriodStatus.Closed), 1)!.Message
            .ShouldBe("December 2026 is closed. Transactions cannot be created or changed in a closed period.");
    }

    [Fact]
    public void A_period_that_is_missing_or_belongs_to_another_company_is_unavailable()
    {
        PeriodRules.CheckStatus(null, 1)!.Code.ShouldBe(ContextCodes.PeriodUnavailable);
        PeriodRules.CheckStatus(Period(company: 2), companyId: 1)!.Code.ShouldBe(ContextCodes.PeriodUnavailable);
    }

    [Theory]
    [InlineData("2026-12-01", true)]
    [InlineData("2026-12-31", true)]
    [InlineData("2026-12-15", true)]
    [InlineData("2026-11-30", false)]
    [InlineData("2027-01-01", false)]
    public void A_date_is_inside_a_period_from_its_first_day_to_its_last_inclusive(string date, bool inside)
    {
        var failure = PeriodRules.CheckDate(Period(), DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture));

        (failure is null).ShouldBe(inside);
        Period().Contains(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(inside);
    }

    [Fact]
    public void A_date_outside_the_period_is_reported_on_the_date_field_with_the_dates_of_the_period()
    {
        var failure = PeriodRules.CheckDate(Period(), new DateOnly(2027, 1, 15))!;

        failure.Code.ShouldBe(PeriodCodes.DateOutOfRange);
        failure.Type.ShouldBe(ErrorType.BusinessRule);
        failure.FieldErrors.ShouldNotBeNull().ShouldContainKey("transactionDate");
        failure.Message.ShouldBe("15 January 2027 is outside December 2026 (1 December 2026 to 31 December 2026). Choose a date inside the period.");

        PeriodRules.CheckDate(Period(), new DateOnly(2027, 1, 15), field: "invoiceDate")!.FieldErrors!.Keys.ShouldBe(["invoiceDate"]);
    }

    [Fact]
    public void The_codes_the_application_switches_on_do_not_change()
    {
        // These strings are a contract with the Angular app and with the activity log: renaming one is a breaking change.
        new[] { PeriodCodes.NotOpen, PeriodCodes.Closed, PeriodCodes.Locked, PeriodCodes.DateOutOfRange }
            .ShouldBe(["period.not_open", "period.closed", "period.locked", "period.date_out_of_range"]);

        new[]
        {
            ContextCodes.Malformed, ContextCodes.CompanyNotAuthorized, ContextCodes.BranchNotAuthorized, ContextCodes.PeriodUnavailable,
            ContextCodes.CompanyRequired, ContextCodes.BranchRequired, ContextCodes.PeriodRequired,
        }.ShouldBe([
            "context.malformed", "context.company_not_authorized", "context.branch_not_authorized", "context.period_unavailable",
            "context.company_required", "context.branch_required", "context.period_required",
        ]);
    }
}
