using CompanyERP.Identity.Application.Shared;
using Direction = CompanyERP.SharedKernel.Paging.SortDirection;

namespace CompanyERP.Identity.Tests;

/// <summary>What every list shares: the words of the status filter, the sort whitelist and the search text.</summary>
public sealed class ListSupportTests
{
    private sealed record Row(long Id, string Name, int Rank);

    private static readonly Row[] Rows =
    [
        new(1, "Bravo", 2),
        new(2, "Alpha", 2),
        new(3, "Charlie", 1),
        new(4, "Alpha", 3),
    ];

    private static SortMap<Row> Map() => new SortMap<Row>("name", row => row.Id).Add("name", row => row.Name).Add("rank", row => row.Rank);

    private static long[] Ids(IQueryable<Row> rows) => [.. rows.Select(row => row.Id)];

    [Fact]
    public void A_column_of_the_whitelist_sorts_in_both_directions_and_ties_end_with_the_id_so_pages_never_overlap()
    {
        var map = Map();

        Ids(map.Apply(Rows.AsQueryable(), "name", Direction.Asc)).ShouldBe([2, 4, 1, 3]);
        Ids(map.Apply(Rows.AsQueryable(), "name", Direction.Desc)).ShouldBe([3, 1, 2, 4], "the two Alphas are still in id order");
        Ids(map.Apply(Rows.AsQueryable(), "rank", Direction.Asc)).ShouldBe([3, 1, 2, 4]);
    }

    [Theory]
    [InlineData("NAME")]
    [InlineData("  name  ")]
    public void The_name_of_the_column_is_not_case_sensitive_and_is_trimmed(string sortBy)
    {
        Ids(Map().Apply(Rows.AsQueryable(), sortBy, Direction.Asc)).ShouldBe([2, 4, 1, 3]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("name; drop table roles")]
    [InlineData("Rows.Id")]
    public void A_column_the_list_does_not_offer_is_the_default_and_never_an_error(string? sortBy)
    {
        Ids(Map().Apply(Rows.AsQueryable(), sortBy, Direction.Asc)).ShouldBe([2, 4, 1, 3]);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  Ada  ", "ada")]
    [InlineData("ÀDA", "àda")]
    public void The_search_text_is_trimmed_and_lower_cased_and_nothing_is_no_search(string? search, string? term)
    {
        ListSearch.Term(search).ShouldBe(term);
    }

    [Fact]
    public void A_very_long_search_is_cut()
    {
        ListSearch.Term(new string('A', 500))!.Length.ShouldBe(100);
    }

    [Theory]
    [InlineData("ada", "%ada%")]
    [InlineData("50%", "%50\\%%")]
    [InlineData("a_b", "%a\\_b%")]
    [InlineData("a\\b", "%a\\\\b%")]
    [InlineData("%_\\", "%\\%\\_\\\\%")]
    public void What_is_typed_in_a_search_box_is_only_text_to_the_pattern(string term, string pattern)
    {
        ListSearch.ContainsPattern(term).ShouldBe(pattern);
    }
}
