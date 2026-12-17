using CompanyERP.Administration.Domain.Operations;
using CompanyERP.SharedKernel.Results;
using Shouldly;

namespace CompanyERP.Administration.Tests.Operations;

public sealed class SupplierCategoryTests
{
    [Fact]
    public void A_category_keeps_its_code_name_and_remarks_tidied()
    {
        var type = SupplierCategory.Create("  eoi ", "  Expression of Interest ", "  A request.  ");

        type.Code.ShouldBe("eoi");
        type.NormalizedCode.ShouldBe("EOI");
        type.Name.ShouldBe("Expression of Interest");
        type.Remarks.ShouldBe("A request.");
        type.IsActive.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("WAY-TOO-LONG-FOR-A-CODE-X")]
    public void A_code_is_letters_digits_hyphens_or_underscores(string code) =>
        Should.Throw<DomainException>(() => SupplierCategory.Create(code, "Name", null)).Code.ShouldBe("supplier_category.invalid_code");

    [Fact]
    public void A_blank_remarks_is_nothing()
    {
        SupplierCategory.Create("STOCKIST", "Stockist", "   ").Remarks.ShouldBeNull();
    }

    [Fact]
    public void A_company_starts_with_five_categories()
    {
        SupplierCategory.Defaults.Select(type => type.Code).ShouldBe(["MANUFACTURER", "EXCLUSIVE", "STOCKIST", "DISTRIBUTOR", "LOCAL"]);
        SupplierCategory.Defaults.ShouldAllBe(type => SupplierCategory.IsCode(type.Code) && type.Name.Length <= SupplierCategory.MaxName);
    }

    [Theory]
    [InlineData("MANUFACTURER", true)]
    [InlineData("manufacturer", true)]
    [InlineData("  Manufacturer ", true)]
    [InlineData("MANUFACTURERS", false)]
    [InlineData("MAKER", false)]
    [InlineData("LOCAL", false)]
    public void The_Manufacturer_category_is_the_one_whose_code_is_MANUFACTURER_in_whatever_letters(string code, bool isManufacturer)
    {
        SupplierCategory.Create(code, "Whatever", null).IsManufacturer.ShouldBe(isManufacturer);
        SupplierCategory.ManufacturerCode.ShouldBe("MANUFACTURER");
        SupplierCategory.Defaults[0].Code.ShouldBe(SupplierCategory.ManufacturerCode, "the code is written once");
        SupplierCategory.Defaults.Count(type => SupplierCategory.Create(type.Code, type.Name, null).IsManufacturer).ShouldBe(1, "exactly one of the five a company starts with");
    }

    [Fact]
    public void Switching_a_category_off_and_on_says_so_only_when_it_changes()
    {
        var type = SupplierCategory.Create("LOCAL", "Local supplier", null);

        type.Activate().ShouldBeFalse();
        type.Deactivate().ShouldBeTrue();
        type.Deactivate().ShouldBeFalse();
        type.IsActive.ShouldBeFalse();
    }
}
