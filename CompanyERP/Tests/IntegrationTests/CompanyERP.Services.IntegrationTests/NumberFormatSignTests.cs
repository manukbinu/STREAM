using CompanyERP.Administration.Infrastructure.Documents;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>What a number format of Excel shows beside the number (docs/adr/0067): the currency a supplier typed into the price, the percent sign that makes 0.15 of 15%, and nothing in all the formats that show a number alone.</summary>
public sealed class NumberFormatSignTests
{
    [Theory]
    [InlineData("[$\u20AC-2]\\ #,##0.00", "\u20AC")]
    [InlineData("#,##0.00\\ \"\u20AC\"", "\u20AC")]
    [InlineData("#,##0.00 [$\u20AC-407];[Red]-#,##0.00 [$\u20AC-407]", "\u20AC")]
    [InlineData("\"$\"#,##0.00_);[Red]\\(\"$\"#,##0.00\\)", "$")]
    [InlineData("_(\"$\"* #,##0.00_);_(\"$\"* (#,##0.00);_(\"$\"* \"-\"??_);_(@_)", "$")]
    [InlineData("[$$-409]#,##0.00", "$")]
    [InlineData("$#,##0", "$")]
    [InlineData("_-[$\u00A3-809]* #,##0.00_-;\\-[$\u00A3-809]* #,##0.00_-", "\u00A3")]
    [InlineData("[$AED]\\ #,##0.00", "AED")]
    [InlineData("_-\"AED\"\\ * #,##0.00_-;\\-\"AED\"\\ * #,##0.00_-", "AED")]
    [InlineData("[$AED-3801]\\ #,##0.00", "AED")]
    [InlineData("General\\ \"USD\"", "USD")]
    [InlineData("\"USD  \" 0.00\" / pc\"", "USD / pc")]
    [InlineData("0.00\" per unit\"", "per unit")]
    [InlineData("[$EUR 0.00", "EUR 0.00")]
    [InlineData("\"EUR", "EUR")]
    public void What_stands_beside_the_number_is_read(string format, string sign) => NumberFormatSign.Of(format).ShouldBe(sign);

    [Theory]
    [InlineData("0%")]
    [InlineData("0.00%")]
    [InlineData("#,##0.0 %;[Red]-#,##0.0 %")]
    public void A_percentage_is_one(string format) => NumberFormatSign.Of(format).ShouldBe("%");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("General")]
    [InlineData("GENERAL")]
    [InlineData("0")]
    [InlineData("#,##0.00")]
    [InlineData("#,##0.00_);[Red]\\(#,##0.00\\)")]
    [InlineData("_(* #,##0.00_);_(* \\(#,##0.00\\);_(* \"-\"??_);_(@_)")]
    [InlineData("_-* #,##0.00_-;\\-* #,##0.00_-;_-* \"-\"??_-;_-@_-")]
    [InlineData("0.00E+00")]
    [InlineData("##0.0e-0")]
    [InlineData("@")]
    [InlineData("# ?/?")]
    [InlineData("[Red][>=1000]#,##0;[Blue]0.00")]
    [InlineData("[$-409]#,##0.00")]
    [InlineData("0.00;\"USD\" 0.00")] // Only a number below zero would be shown so.
    [InlineData("0.00_")]
    [InlineData("0.00\\")]
    [InlineData("[")]
    public void A_number_that_stands_alone_has_none(string? format) => NumberFormatSign.Of(format).ShouldBeNull();

    [Fact]
    public void A_format_no_person_made_is_not_read() => NumberFormatSign.Of("\"USD\"" + new string('0', 300)).ShouldBeNull();
}
