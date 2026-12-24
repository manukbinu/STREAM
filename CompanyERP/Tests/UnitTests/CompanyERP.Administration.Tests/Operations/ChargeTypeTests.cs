using CompanyERP.Administration.Domain.Operations;
using CompanyERP.SharedKernel.Results;
using Shouldly;

namespace CompanyERP.Administration.Tests.Operations;

public sealed class ChargeTypeTests
{
    [Fact]
    public void A_type_keeps_its_code_name_and_description_tidied()
    {
        var type = ChargeType.Create("  ship ", "  Shipping ", "  By sea.  ");

        type.Code.ShouldBe("ship");
        type.NormalizedCode.ShouldBe("SHIP");
        type.Name.ShouldBe("Shipping");
        type.Description.ShouldBe("By sea.");
        type.IsActive.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("WAY-TOO-LONG-FOR-A-CODE-X")]
    public void A_code_is_letters_digits_hyphens_or_underscores(string code) =>
        Should.Throw<DomainException>(() => ChargeType.Create(code, "Name", null)).Code.ShouldBe("charge_type.invalid_code");

    [Fact]
    public void A_blank_description_is_nothing()
    {
        ChargeType.Create("HAND", "Handling", "   ").Description.ShouldBeNull();
    }

    [Fact]
    public void A_company_starts_with_six_types()
    {
        ChargeType.Defaults.Select(type => type.Name).ShouldBe(["Shipping", "Handling", "Customs duty", "Insurance", "Bank charges", "Other"]);
        ChargeType.Defaults.ShouldAllBe(type => ChargeType.IsCode(type.Code) && type.Name.Length <= ChargeType.MaxName && type.Description.Length <= ChargeType.MaxDescription);
        ChargeType.Defaults.Select(type => type.Code).Distinct().Count().ShouldBe(6);
    }

    [Fact]
    public void Switching_a_type_off_and_on_says_so_only_when_it_changes()
    {
        var type = ChargeType.Create("DUTY", "Customs duty", null);

        type.Activate().ShouldBeFalse();
        type.Deactivate().ShouldBeTrue();
        type.Deactivate().ShouldBeFalse();
        type.IsActive.ShouldBeFalse();
    }
}
