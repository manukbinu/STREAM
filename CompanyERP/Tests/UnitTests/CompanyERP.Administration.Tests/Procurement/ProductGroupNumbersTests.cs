using CompanyERP.Administration.Domain.Procurement.Reading;

namespace CompanyERP.Administration.Tests.Procurement;

/// <summary>
/// Where a number belongs in a customer's list of product groups: under the longest leading part of it that is a group. The rule is written once and used by the load of the list of groups
/// and by the load of the approved vendor list, which places the items it adds.
/// </summary>
public sealed class ProductGroupNumbersTests
{
    private static string? Find(string number, params string[] groups)
    {
        var known = groups.ToHashSet(StringComparer.Ordinal);
        return ProductGroupNumbers.LongestLeadingGroup(number, known.Contains);
    }

    [Fact]
    public void The_longest_leading_part_that_is_a_group_is_the_one()
    {
        Find("160508", "16", "1605").ShouldBe("1605");
        Find("160508", "1", "16", "160").ShouldBe("160");
        Find("160508", "16050").ShouldBe("16050");
    }

    [Fact]
    public void A_shorter_group_is_the_one_when_no_longer_part_is_a_group()
    {
        Find("160508", "16", "1700").ShouldBe("16");
        Find("160508", "1").ShouldBe("1");
    }

    [Fact]
    public void A_number_that_starts_with_no_group_is_in_none()
    {
        Find("160508", "17", "26", "605").ShouldBeNull();
        Find("160508").ShouldBeNull();
    }

    [Fact]
    public void The_whole_number_is_not_a_leading_part_of_itself()
    {
        Find("1605", "1605").ShouldBeNull();
        Find("1605", "1605", "16").ShouldBe("16");
    }

    [Theory]
    [InlineData("")]
    [InlineData("1")]
    public void A_number_of_no_more_than_one_character_has_no_leading_part(string number)
    {
        Find(number, "1", number).ShouldBeNull();
    }

    [Fact]
    public void A_group_is_a_leading_part_only_at_the_start_of_the_number()
    {
        Find("160508", "605", "508", "0508").ShouldBeNull();
    }

    [Fact]
    public void The_caller_decides_which_numbers_are_groups()
    {
        // A group of the wrong kind is no group to this caller: the next shorter part is looked at.
        var mainGroups = new HashSet<string>(StringComparer.Ordinal) { "16" };
        var subGroups = new HashSet<string>(StringComparer.Ordinal) { "1605" };

        ProductGroupNumbers.LongestLeadingGroup("160508", mainGroups.Contains).ShouldBe("16");
        ProductGroupNumbers.LongestLeadingGroup("160508", subGroups.Contains).ShouldBe("1605");
        ProductGroupNumbers.LongestLeadingGroup("160508", _ => false).ShouldBeNull();
    }

    [Fact]
    public void The_parts_are_asked_about_longest_first_and_no_more_than_needed()
    {
        var asked = new List<string>();

        var found = ProductGroupNumbers.LongestLeadingGroup("1234", part =>
        {
            asked.Add(part);
            return part == "12";
        });

        found.ShouldBe("12");
        asked.ShouldBe(["123", "12"]);
    }

    [Fact]
    public void A_missing_number_or_question_is_refused_loudly()
    {
        Should.Throw<ArgumentNullException>(() => ProductGroupNumbers.LongestLeadingGroup(null!, _ => true));
        Should.Throw<ArgumentNullException>(() => ProductGroupNumbers.LongestLeadingGroup("1234", null!));
    }
}
