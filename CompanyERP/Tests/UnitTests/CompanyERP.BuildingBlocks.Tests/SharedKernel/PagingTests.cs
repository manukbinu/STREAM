using CompanyERP.SharedKernel.Paging;

namespace CompanyERP.BuildingBlocks.Tests.SharedKernel;

public sealed class PagingTests
{
    [Theory]
    [InlineData(0, 25, 1, 25, 0)]
    [InlineData(-5, 25, 1, 25, 0)]
    [InlineData(1, 0, 1, 25, 0)]
    [InlineData(1, -1, 1, 25, 0)]
    [InlineData(3, 10, 3, 10, 20)]
    [InlineData(2, 5000, 2, 200, 200)]
    public void Out_of_range_values_are_clamped_not_rejected(int page, int pageSize, int expectedPage, int expectedSize, int expectedSkip)
    {
        var request = new PageRequest(page, pageSize);

        request.NormalizedPage.ShouldBe(expectedPage);
        request.NormalizedPageSize.ShouldBe(expectedSize);
        request.Skip.ShouldBe(expectedSkip);
    }

    [Fact]
    public void Paged_result_reports_page_counts()
    {
        var result = PagedResult.Create(["a", "b"], new PageRequest(2, 2), totalCount: 5);

        result.Page.ShouldBe(2);
        result.PageSize.ShouldBe(2);
        result.TotalPages.ShouldBe(3);
        result.HasPrevious.ShouldBeTrue();
        result.HasNext.ShouldBeTrue();
    }

    [Fact]
    public void Last_page_has_no_next()
    {
        var result = PagedResult.Create(["e"], new PageRequest(3, 2), totalCount: 5);

        result.HasNext.ShouldBeFalse();
    }

    [Fact]
    public void Empty_result_has_no_pages()
    {
        var result = PagedResult.Create<string>([], new PageRequest(), totalCount: 0);

        result.TotalPages.ShouldBe(0);
        result.HasNext.ShouldBeFalse();
        result.HasPrevious.ShouldBeFalse();
    }

    [Fact]
    public void Map_keeps_the_paging_metadata()
    {
        var source = PagedResult.Create([1, 2, 3], new PageRequest(1, 3), totalCount: 9);

        var mapped = source.Map(number => number * 10);

        mapped.Items.ShouldBe([10, 20, 30]);
        mapped.TotalCount.ShouldBe(9);
        mapped.TotalPages.ShouldBe(3);
    }
}
