using System.Globalization;
using CompanyERP.Administration.Application.Exports;

namespace CompanyERP.Administration.Tests.Exports;

/// <summary>How an amount is written in a printed page or an exported file: as the screens write it, whatever the language of the server.</summary>
public sealed class ExportTextTests
{
    [Theory]
    [InlineData("2430", 2, "2,430.00")]
    [InlineData("48900", 0, "48,900")]
    [InlineData("1250.5", 3, "1,250.500")]
    public void An_amount_has_the_decimals_of_its_currency(string amount, int decimals, string written) => ExportText.Amount(Of(amount), decimals).ShouldBe(written);

    [Theory]
    [InlineData("12.5", 2, "12.50")]
    [InlineData("0.0135", 2, "0.0135")]
    [InlineData("12.1234", 2, "12.1234")]
    [InlineData("7900", 0, "7,900")]
    [InlineData("7900.5", 0, "7,900.5")]
    [InlineData("1.25", 3, "1.250")]
    [InlineData("0", 2, "0.00")]
    public void A_price_a_supplier_gave_keeps_the_digits_the_supplier_gave(string price, int decimals, string written) =>
        ExportText.Price(Of(price), decimals, isConverted: false).ShouldBe(written);

    [Theory]
    [InlineData("13.699084", 2, "13.70")]
    [InlineData("0.013499", 2, "0.0135")]
    [InlineData("179.4889", 0, "179")]
    [InlineData("0", 2, "0.00")]
    [InlineData("0", 0, "0")]
    public void A_converted_price_has_the_decimals_of_the_currency_and_four_when_it_is_very_small(string price, int decimals, string written) =>
        ExportText.Price(Of(price), decimals, isConverted: true).ShouldBe(written);

    private static decimal Of(string number) => decimal.Parse(number, CultureInfo.InvariantCulture);
}
