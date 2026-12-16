using CompanyERP.Administration.Domain.Operations;
using CompanyERP.SharedKernel.Results;
using Shouldly;

namespace CompanyERP.Administration.Tests.Operations;

public sealed class RfqTypeTests
{
    [Fact]
    public void A_type_keeps_its_code_name_and_description_tidied()
    {
        var type = RfqType.Create("  eoi ", "  Expression of Interest ", "  A request.  ");

        type.Code.ShouldBe("eoi");
        type.NormalizedCode.ShouldBe("EOI");
        type.Name.ShouldBe("Expression of Interest");
        type.Description.ShouldBe("A request.");
        type.IsActive.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("WAY-TOO-LONG-FOR-A-CODE-X")]
    public void A_code_is_letters_digits_hyphens_or_underscores(string code) =>
        Should.Throw<DomainException>(() => RfqType.Create(code, "Name", null)).Code.ShouldBe("rfq_type.invalid_code");

    [Fact]
    public void A_blank_description_is_nothing()
    {
        RfqType.Create("RFQ", "Request for Quotation", "   ").Description.ShouldBeNull();
    }

    [Fact]
    public void A_company_starts_with_four_types()
    {
        RfqType.Defaults.Select(type => type.Code).ShouldBe(["EOI", "RFQ", "LTPA", "FWA"]);
        RfqType.Defaults.ShouldAllBe(type => RfqType.IsCode(type.Code) && type.Name.Length <= RfqType.MaxName);
    }

    [Fact]
    public void Switching_a_type_off_and_on_says_so_only_when_it_changes()
    {
        var type = RfqType.Create("FWA", "Framework Agreement", null);

        type.Activate().ShouldBeFalse();
        type.Deactivate().ShouldBeTrue();
        type.Deactivate().ShouldBeFalse();
        type.IsActive.ShouldBeFalse();
    }
}
