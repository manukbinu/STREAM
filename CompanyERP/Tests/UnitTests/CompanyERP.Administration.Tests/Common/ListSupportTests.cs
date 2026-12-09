using CompanyERP.Administration.Application.Common;
using CompanyERP.SharedKernel.Paging;

namespace CompanyERP.Administration.Tests.Common;

public sealed class ListSupportTests
{
    [Theory]
    [InlineData(null, "All")]
    [InlineData("", "All")]
    [InlineData("  ", "All")]
    [InlineData("all", "All")]
    [InlineData("ALL", "All")]
    [InlineData("active", "Active")]
    [InlineData("Active", "Active")]
    [InlineData(" inactive ", "Inactive")]
    [InlineData("INACTIVE", "Inactive")]
    [InlineData("deleted", "Deleted")]
    public void A_status_is_one_of_four_words_in_any_case_and_nothing_means_everything_not_deleted(string? value, string expected)
    {
        StatusFilters.TryParse(value, out var filter).ShouldBeTrue();
        filter.ShouldBe(Enum.Parse<StatusFilter>(expected));
        StatusFilters.Of(value).ShouldBe(filter);
    }

    [Theory]
    [InlineData("everything")]
    [InlineData("0")]
    [InlineData("active,inactive")]
    public void Anything_else_is_not_a_status(string value)
    {
        StatusFilters.TryParse(value, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  ABC  ", "abc")]
    [InlineData("Mixed Case", "mixed case")]
    public void A_search_term_is_lower_case_and_trimmed_and_blank_is_no_search(string? typed, string? term)
    {
        ListSupport.SearchTerm(typed).ShouldBe(term);
    }

    [Fact]
    public void A_very_long_search_term_is_cut()
    {
        ListSupport.SearchTerm(new string('A', 500))!.Length.ShouldBe(100);
    }

    [Theory]
    [InlineData("abc", "%abc%")]
    [InlineData("50%", "%50\\%%")]
    [InlineData("a_b", "%a\\_b%")]
    [InlineData("a\\b", "%a\\\\b%")]
    public void What_is_typed_in_a_search_box_is_only_ever_text_never_a_pattern(string term, string pattern)
    {
        ListSupport.ContainsPattern(term).ShouldBe(pattern);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  Name ", "name")]
    [InlineData("legalName", "legalname")]
    public void A_sort_column_is_asked_for_in_any_case(string? typed, string key)
    {
        ListSupport.SortKey(typed).ShouldBe(key);
    }

    [Fact]
    public void The_page_asked_for_is_brought_into_range_not_refused()
    {
        new PageRequest(Page: -3, PageSize: 0).NormalizedPage.ShouldBe(1);
        new PageRequest(Page: -3, PageSize: 0).NormalizedPageSize.ShouldBe(PageRequest.DefaultPageSize);
        new PageRequest(PageSize: 100_000).NormalizedPageSize.ShouldBe(PageRequest.MaxPageSize);
    }
}
