using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Operations;

public sealed class SupplierTests
{
    private static SupplierProfile Profile(string? country = null, string? emirate = null) =>
        new("SED-S001", "Falcon Fittings", new DateOnly(2026, 3, 1), CountryCode: country, EmirateCode: emirate);

    [Fact]
    public void A_supplier_keeps_an_emirate_only_in_the_Emirates()
    {
        Supplier.Create(Profile("ae", "dxb")).EmirateCode.ShouldBe("DXB");
        Supplier.Create(Profile("GB", "DXB")).EmirateCode.ShouldBeNull();
        Supplier.Create(Profile(emirate: "DXB")).EmirateCode.ShouldBeNull();
    }

    [Fact]
    public void A_supplier_that_is_switched_off_says_why_and_forgets_it_when_switched_on()
    {
        var supplier = Supplier.Create(Profile());

        supplier.Deactivate(" No longer trading ").ShouldBeTrue();
        supplier.InactiveReason.ShouldBe("No longer trading");
        supplier.Activate().ShouldBeTrue();
        supplier.InactiveReason.ShouldBeNull();
        Should.Throw<DomainException>(() => supplier.Deactivate("  "));
        Should.Throw<DomainException>(() => Supplier.Create(Profile(), isActive: false));
    }

    [Theory]
    [InlineData("AE070331234567890123456")]
    [InlineData("GB82WEST12345698765432")]
    [InlineData("DE89370400440532013000")]
    [InlineData("SA0380000000608010167519")]
    [InlineData("QA58DOHB00001234567890ABCDEFG")]
    [InlineData("KW81CBKU0000000000001234560101")]
    [InlineData("FR1420041010050500013M02606")]
    [InlineData("NO9386011117947")]
    [InlineData("ZZ96ABCDEFGHIJK1")] // A country that is not listed is judged by its check digits and a sensible length.
    public void A_real_iban_passes(string iban) => IbanFormat.IsValid(iban).ShouldBeTrue();

    [Theory]
    [InlineData("AE070331234567890123457")] // one digit mistyped
    [InlineData("DE89370400440532013001")]
    [InlineData("AE0703312345678901234")] // too short for the Emirates
    [InlineData("070331234567890123456AE")]
    [InlineData("AE07")]
    [InlineData("AE07-0331-2345-6789-0123-456")]
    [InlineData("")]
    public void A_wrong_iban_does_not(string iban) => IbanFormat.IsValid(iban).ShouldBeFalse();

    [Fact]
    public void An_iban_is_stored_without_spaces_and_in_capitals()
    {
        IbanFormat.Normalize(" ae07 0331 2345 6789 0123 456 ").ShouldBe("AE070331234567890123456");
        IbanFormat.Normalize("   ").ShouldBeNull();
        IbanFormat.Normalize(null).ShouldBeNull();
    }

    [Theory]
    [InlineData("EBILAEAD", true)]
    [InlineData("DEUTDEFF500", true)]
    [InlineData("EBILAEA", false)]
    [InlineData("EBILAEADXX", false)]
    [InlineData("EB1LAEAD", false)]
    [InlineData("EBILA1AD", false)]
    [InlineData("EBILAE-D", false)]
    public void A_swift_code_is_eight_or_eleven_characters_of_the_right_kind(string code, bool valid) => SwiftFormat.IsValid(code).ShouldBe(valid);

    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "ACME", "GULF" }, null)]
    [InlineData(new[] { "SED-S012" }, "SED-S013")]
    [InlineData(new[] { "SED-S099" }, "SED-S100")]
    [InlineData(new[] { "SED-S012", "SED-S009" }, "SED-S013")] // past the highest, whichever came last
    [InlineData(new[] { "OLD-7", "SED-S004" }, "SED-S005")] // the pattern is the latest one's
    [InlineData(new[] { "sed-s002", "SED-S001" }, "SED-S003")]
    [InlineData(new[] { "SED-S004", "ACME" }, "SED-S005")]
    [InlineData(new[] { "1001" }, "1002")]
    public void The_next_supplier_id_follows_the_pattern_in_use(string[] used, string? next) => RecordCodes.Next(used).ShouldBe(next);

    [Theory]
    [InlineData(new bool[0], 0)]
    [InlineData(new[] { false, false }, 0)]
    [InlineData(new[] { false, true }, 1)]
    [InlineData(new[] { true, true }, null)]
    public void Exactly_one_bank_account_is_the_default(bool[] marked, int? chosen) => SupplierBankAccount.DefaultAmong(marked).ShouldBe(chosen);

    [Fact]
    public void A_bank_account_is_stored_tidied()
    {
        var tidy = new BankAccountDetails(" Falcon ", " ENBD ", Iban: "ae07 0331 2345 6789 0123 456", SwiftCode: "ebil aead", CurrencyCode: "aed", CountryCode: "gb", EmirateCode: "dxb").Tidied();

        tidy.ShouldBe(new BankAccountDetails("Falcon", "ENBD", Iban: "AE070331234567890123456", SwiftCode: "EBILAEAD", CurrencyCode: "AED", CountryCode: "GB"));
    }
}
