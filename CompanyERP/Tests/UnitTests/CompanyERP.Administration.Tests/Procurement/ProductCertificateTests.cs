using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Procurement;

public sealed class ProductCertificateTests
{
    private const long Main = 12;
    private const long Sub = 1220;
    private const long OtherMain = 30;
    private const long OtherSub = 3010;

    [Fact]
    public void A_certificate_that_names_no_group_is_for_every_product()
    {
        CertificateCoverage.Covers([], Main, Sub).ShouldBeTrue();
        CertificateCoverage.Covers([], null, null).ShouldBeTrue();
    }

    [Theory]
    [InlineData(Main, true)]
    [InlineData(Sub, true)]
    [InlineData(OtherMain, false)]
    [InlineData(OtherSub, false)]
    public void A_certificate_is_for_a_product_under_a_group_it_names(long named, bool covered) =>
        CertificateCoverage.Covers([named], Main, Sub).ShouldBe(covered);

    [Fact]
    public void A_certificate_for_a_sub_group_is_not_for_the_rest_of_its_main_group()
    {
        CertificateCoverage.Covers([Sub], Main, null).ShouldBeFalse();
        CertificateCoverage.Covers([Sub], Main, OtherSub).ShouldBeFalse();
    }

    [Fact]
    public void A_product_under_no_group_is_offered_only_what_is_for_every_product() =>
        CertificateCoverage.Covers([Main, Sub], null, null).ShouldBeFalse();

    [Fact]
    public void Several_groups_are_each_enough_on_their_own()
    {
        CertificateCoverage.Covers([OtherMain, Sub], Main, Sub).ShouldBeTrue();
        CertificateCoverage.Covers([OtherMain, OtherSub], Main, Sub).ShouldBeFalse();
    }

    [Fact]
    public void What_a_person_typed_is_tidied()
    {
        var certificate = ProductCertificate.Create("  iso-9001 ", "  ISO   9001 ", " Quality\r\nmanagement ", "  ");

        certificate.Code.ShouldBe("iso-9001");
        certificate.NormalizedCode.ShouldBe("ISO-9001");
        certificate.Name.ShouldBe("ISO 9001");
        certificate.Description.ShouldBe("Quality\nmanagement");
        certificate.Remarks.ShouldBeNull();
        certificate.IsActive.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("A B")]
    [InlineData("A/B")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ-12345")]
    public void A_code_that_is_not_letters_digits_hyphens_or_underscores_is_refused(string code) =>
        Should.Throw<DomainException>(() => ProductCertificate.Create(code, "Name"));

    [Fact]
    public void A_name_is_required_and_long_texts_are_refused()
    {
        Should.Throw<DomainException>(() => ProductCertificate.Create("A", "  "));
        Should.Throw<DomainException>(() => ProductCertificate.Create("A", new string('n', ProductCertificate.MaxName + 1)));
        Should.Throw<DomainException>(() => ProductCertificate.Create("A", "A", new string('d', ProductCertificate.MaxDescription + 1)));
        Should.Throw<DomainException>(() => ProductCertificate.Create("A", "A", null, new string('r', ProductCertificate.MaxRemarks + 1)));
    }

    [Fact]
    public void Switching_it_off_and_on_is_said_once()
    {
        var certificate = ProductCertificate.Create("CE", "CE marking");

        certificate.Deactivate().ShouldBeTrue();
        certificate.Deactivate().ShouldBeFalse();
        certificate.Activate().ShouldBeTrue();
    }
}
