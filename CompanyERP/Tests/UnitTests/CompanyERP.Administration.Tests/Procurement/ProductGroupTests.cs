using System.Reflection;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Procurement;

/// <summary>A product group is a main group or a sub group of a main group, in one list, with a number each; the third kind (product) is no longer made, though old rows and the value remain.</summary>
public sealed class ProductGroupTests
{
    private static readonly ProductGroupParent Main = new(10, ProductGroupLevel.Main);
    private static readonly ProductGroupParent Sub = new(20, ProductGroupLevel.Sub);
    private static readonly ProductGroupParent Product = new(30, ProductGroupLevel.Product);

    [Fact]
    public void A_main_group_sits_under_nothing_a_sub_group_under_a_main_group_and_a_product_group_under_a_sub_group()
    {
        var main = ProductGroup.Create(ProductGroupLevel.Main, "10", "Hand tools", null);
        var sub = ProductGroup.Create(ProductGroupLevel.Sub, "1010", "Wrenches", Main);
        var product = ProductGroup.Create(ProductGroupLevel.Product, "101010", "Spanners", Sub);

        main.ParentId.ShouldBeNull();
        sub.ParentId.ShouldBe(10);
        product.ParentId.ShouldBe(20);
        new[] { main, sub, product }.Select(group => group.Level).ShouldBe([ProductGroupLevel.Main, ProductGroupLevel.Sub, ProductGroupLevel.Product]);
        new[] { main, sub, product }.ShouldAllBe(group => group.IsActive);
    }

    [Fact]
    public void A_group_cannot_sit_under_the_wrong_kind_of_group()
    {
        Should.Throw<DomainException>(() => ProductGroup.Create(ProductGroupLevel.Main, "10", "Hand tools", Main)).Code.ShouldBe("product_group.invalid_parent");
        Should.Throw<DomainException>(() => ProductGroup.Create(ProductGroupLevel.Sub, "1010", "Wrenches", null)).Code.ShouldBe("product_group.invalid_parent");
        Should.Throw<DomainException>(() => ProductGroup.Create(ProductGroupLevel.Sub, "1010", "Wrenches", Sub)).Code.ShouldBe("product_group.invalid_parent");
        Should.Throw<DomainException>(() => ProductGroup.Create(ProductGroupLevel.Product, "101010", "Spanners", Main)).Code.ShouldBe("product_group.invalid_parent");
        Should.Throw<DomainException>(() => ProductGroup.Create(ProductGroupLevel.Product, "101010", "Spanners", Product)).Code.ShouldBe("product_group.invalid_parent");
    }

    [Fact]
    public void The_number_and_the_description_are_tidied_and_the_number_is_looked_up_in_capitals()
    {
        var group = ProductGroup.Create(ProductGroupLevel.Main, "  ab  12 ", "  Hand \t tools  ", null);

        group.Number.ShouldBe("ab 12");
        group.NormalizedNumber.ShouldBe("AB 12");
        group.Description.ShouldBe("Hand tools");
        group.AuditLabel.ShouldBe("ab 12 Hand tools");
    }

    [Theory]
    [InlineData("", "Hand tools", "product_group.invalid_number")]
    [InlineData("   ", "Hand tools", "product_group.invalid_number")]
    [InlineData("123456789012345678901", "Hand tools", "product_group.invalid_number")]
    [InlineData("10", "", "product_group.invalid_description")]
    [InlineData("10", "   ", "product_group.invalid_description")]
    public void A_group_needs_a_number_and_a_description_of_a_length_that_fits(string number, string description, string code) =>
        Should.Throw<DomainException>(() => ProductGroup.Create(ProductGroupLevel.Main, number, description, null)).Code.ShouldBe(code);

    [Fact]
    public void The_longest_number_and_description_are_taken()
    {
        var group = ProductGroup.Create(ProductGroupLevel.Main, new string('1', ProductGroup.MaxNumber), new string('x', ProductGroup.MaxDescription), null);

        group.Number.Length.ShouldBe(ProductGroup.MaxNumber);
        Should.Throw<DomainException>(() => group.Update("10", new string('x', ProductGroup.MaxDescription + 1))).Code.ShouldBe("product_group.invalid_description");
        group.Number.Length.ShouldBe(ProductGroup.MaxNumber, "a refused change leaves the group as it was");
    }

    [Fact]
    public void A_group_is_moved_under_another_of_the_right_kind_and_never_under_the_wrong_one()
    {
        var sub = ProductGroup.Create(ProductGroupLevel.Sub, "1010", "Wrenches", Main);

        sub.MoveUnder(new ProductGroupParent(11, ProductGroupLevel.Main));
        sub.ParentId.ShouldBe(11);

        sub.MoveUnder(new ProductGroupParent(11, ProductGroupLevel.Main));
        sub.ParentId.ShouldBe(11);

        Should.Throw<DomainException>(() => sub.MoveUnder(Sub)).Code.ShouldBe("product_group.invalid_parent");
        Should.Throw<DomainException>(() => sub.MoveUnder(null)).Code.ShouldBe("product_group.invalid_parent");
        sub.ParentId.ShouldBe(11, "a refused move leaves the group where it was");
    }

    [Fact]
    public void Switching_a_group_off_is_logged_under_the_name_of_its_kind_and_by_its_number_and_description()
    {
        var sub = ProductGroup.Create(ProductGroupLevel.Sub, "1010", "Wrenches", Main);

        sub.Deactivate().ShouldBeTrue();
        sub.Deactivate().ShouldBeFalse();

        var raised = sub.TakeRaisedActivities().ShouldHaveSingleItem();
        raised.ActivityType.ShouldBe(ActivityNames.ChangeStatus);
        raised.Description.ShouldBe("Deactivated Sub group '1010 Wrenches'");
    }

    [Fact]
    public void Product_groups_are_logged_under_procurement_basic_and_their_helper_column_stays_out_of_the_log()
    {
        var scope = typeof(ProductGroup).GetCustomAttribute<ActivityScopeAttribute>().ShouldNotBeNull();
        scope.Module.ShouldBe("Procurement");
        scope.Section.ShouldBe("Basic");
        typeof(ProductGroup).GetProperty(nameof(ProductGroup.NormalizedNumber))!.IsDefined(typeof(OperationalDataAttribute), inherit: true).ShouldBeTrue();
    }

    [Fact]
    public void The_kinds_have_their_words_their_names_and_what_they_sit_under()
    {
        ProductGroupLevels.Word(ProductGroupLevel.Main).ShouldBe("main");
        ProductGroupLevels.Word(ProductGroupLevel.Sub).ShouldBe("sub");
        ProductGroupLevels.Word(ProductGroupLevel.Product).ShouldBe("product");
        ProductGroupLevels.Name(ProductGroupLevel.Product).ShouldBe("Product group");

        ProductGroupLevels.TryParse(" Sub ", out var level).ShouldBeTrue();
        level.ShouldBe(ProductGroupLevel.Sub);
        ProductGroupLevels.TryParse("MAIN", out level).ShouldBeTrue();
        level.ShouldBe(ProductGroupLevel.Main);
        ProductGroupLevels.TryParse("all", out _).ShouldBeFalse();
        ProductGroupLevels.TryParse(null, out _).ShouldBeFalse();

        ProductGroupLevels.ParentOf(ProductGroupLevel.Main).ShouldBeNull();
        ProductGroupLevels.ParentOf(ProductGroupLevel.Sub).ShouldBe(ProductGroupLevel.Main);
        ProductGroupLevels.ParentOf(ProductGroupLevel.Product).ShouldBe(ProductGroupLevel.Sub);
    }

    [Fact]
    public void The_api_refuses_to_make_a_group_of_the_old_third_kind_whatever_it_is_given_to_sit_under()
    {
        var validator = new CreateProductGroupCommandValidator();
        foreach (var parentId in new long?[] { null, 20 })
        {
            var result = validator.Validate(new CreateProductGroupCommand(new ProductGroupInput { Level = "product", Number = "101010", Description = "Spanners", ParentId = parentId }));
            result.Errors.ShouldHaveSingleItem().ErrorMessage.ShouldBe("Choose main group or sub group.");
        }

        validator.Validate(new CreateProductGroupCommand(new ProductGroupInput { Level = "main", Number = "10", Description = "Hand tools" })).IsValid.ShouldBeTrue();
        validator.Validate(new CreateProductGroupCommand(new ProductGroupInput { Level = "sub", Number = "1010", Description = "Wrenches", ParentId = 10 })).IsValid.ShouldBeTrue();
    }
}
