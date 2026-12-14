using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Administration.Domain.Procurement.Reading;

namespace CompanyERP.Administration.Tests.Procurement;

/// <summary>
/// What loading a customer's list of product groups does, row by row, against the groups the company has: a group is found by its number; a new one is added, one that differs is
/// changed, one that is the same is left alone; nothing is deleted. Made-up groups only.
/// </summary>
public sealed class ProductGroupImporterTests
{
    private static readonly string[] Header = ["MG", "SG", "PG No.", "PG DESCRIPTION", "PG"];

    private static string[] Row(string mainGroup, string subGroup, string number, string description, string kind) => [mainGroup, subGroup, number, description, kind];

    private static ProductGroupListReading Read(params string[][] rows) =>
        ProductGroupListReader.Read(SourceDocument.Workbook("list.xlsx", [SourceSheet.OfText("Sheet1", [Header, .. rows])]))!;

    private static ProductGroupImportPlan Plan(ProductGroupListReading reading, params ExistingProductGroup[] existing) => ProductGroupImporter.Plan(reading, existing);

    private static ExistingProductGroup Held(long id, ProductGroupLevel level, string number, string description, string? parent = null, bool active = true) =>
        new(id, level, number, number.ToUpperInvariant(), description, parent, active);

    private static string[][] Hand() =>
    [
        Row("10", "", "10", "Hand tools", "MG"),
        Row("10", "1010", "1010", "Wrenches", "SG"),
        Row("10", "1010", "101010", "Spanners", "PG"),
        Row("10", "1010", "101020", "Sockets", "PG"),
    ];

    [Fact]
    public void A_list_the_company_has_none_of_adds_every_row_main_groups_first_then_sub_groups_then_product_groups()
    {
        var plan = Plan(Read(Enumerable.Reverse(Hand()).ToArray()));

        plan.Groups.Select(group => (group.Row.Number, group.Action, group.ParentNormalizedNumber)).ShouldBe(
        [
            ("10", ProductGroupAction.Add, null),
            ("1010", ProductGroupAction.Add, "10"),
            ("101020", ProductGroupAction.Add, "1010"),
            ("101010", ProductGroupAction.Add, "1010"),
        ]);
        (plan.RowsRead, plan.Main, plan.Sub, plan.Product).ShouldBe((4, 1, 1, 2));
        (plan.Added, plan.Changed, plan.Unchanged, plan.Refused, plan.NotInFile).ShouldBe((4, 0, 0, 0, 0));
        plan.Remarks.ShouldBeEmpty();
        plan.ChangesExistingGroups.ShouldBeFalse();
    }

    [Fact]
    public void Loading_the_same_list_again_adds_nothing_and_changes_nothing()
    {
        var existing = new[]
        {
            Held(1, ProductGroupLevel.Main, "10", "Hand tools"),
            Held(2, ProductGroupLevel.Sub, "1010", "Wrenches", "10"),
            Held(3, ProductGroupLevel.Product, "101010", "Spanners", "1010"),
            Held(4, ProductGroupLevel.Product, "101020", "Sockets", "1010"),
        };

        var plan = Plan(Read(Hand()), existing);

        (plan.Added, plan.Changed, plan.Unchanged, plan.Refused).ShouldBe((0, 0, 4, 0));
        plan.Groups.ShouldAllBe(group => group.Action == ProductGroupAction.Unchanged);
        plan.Remarks.ShouldBeEmpty();
    }

    [Fact]
    public void A_group_the_company_has_is_changed_when_the_list_says_another_description_or_another_place()
    {
        var existing = new[]
        {
            Held(1, ProductGroupLevel.Main, "10", "Hand tools"),
            Held(5, ProductGroupLevel.Main, "11", "Power tools"),
            Held(2, ProductGroupLevel.Sub, "1010", "Spanners and wrenches", "10"),
            Held(3, ProductGroupLevel.Product, "101010", "Spanners", "1010", active: false),
        };

        var plan = Plan(
            Read(
                Row("10", "", "10", "Hand tools", "MG"),
                Row("10", "1010", "1010", "Wrenches", "SG"),
                Row("10", "1010", "101010", "Spanners", "PG")),
            existing);

        (plan.Added, plan.Changed, plan.Unchanged, plan.Refused, plan.NotInFile).ShouldBe((0, 1, 2, 0, 1));
        plan.ChangesExistingGroups.ShouldBeTrue();
        var renamed = plan.Groups.Single(group => group.Row.Number == "1010");
        (renamed.Action, renamed.ExistingId, renamed.DescriptionChanges, renamed.Moves).ShouldBe((ProductGroupAction.Change, 2L, true, false));
        plan.Remarks.ShouldContain(remark => remark.Code == "description_changes" && remark.Severity == ReadSeverity.Info && remark.Message.Contains("'Spanners and wrenches'") && remark.Message.Contains("'Wrenches'"));
        plan.Groups.Single(group => group.Row.Number == "101010").Action.ShouldBe(ProductGroupAction.Unchanged, "being switched off is not something a list changes");
    }

    [Fact]
    public void A_group_is_moved_when_the_list_puts_it_under_another_group_of_the_right_kind()
    {
        var existing = new[]
        {
            Held(1, ProductGroupLevel.Main, "10", "Hand tools"),
            Held(2, ProductGroupLevel.Main, "11", "Power tools"),
            Held(3, ProductGroupLevel.Sub, "1010", "Wrenches", "10"),
        };

        var plan = Plan(Read(Row("11", "", "11", "Power tools", "MG"), Row("11", "", "1010", "Wrenches", "SG")), existing);

        var moved = plan.Groups.Single(group => group.Row.Number == "1010");
        (moved.Action, moved.Moves, moved.DescriptionChanges, moved.ParentNormalizedNumber).ShouldBe((ProductGroupAction.Change, true, false, "11"));
        plan.Remarks.Single(remark => remark.Code == "moves").Message.ShouldContain("from under 10 to under 11");
        plan.NotInFile.ShouldBe(1, "the company's main group 10 is not in the list, and is left alone");
    }

    [Fact]
    public void A_number_the_company_holds_as_another_kind_is_left_out()
    {
        var plan = Plan(Read(Row("10", "", "10", "Hand tools", "MG")), Held(1, ProductGroupLevel.Product, "10", "Odd one", "1010"));

        var refused = plan.Remarks.Single(remark => remark.Code == "number_other_kind");
        (refused.Row, refused.Severity).ShouldBe((2, ReadSeverity.Warning));
        refused.Message.ShouldContain("product group");
        plan.Groups.ShouldBeEmpty();
        plan.Refused.ShouldBe(1);
    }

    [Fact]
    public void A_number_the_list_has_twice_is_read_once_when_it_says_the_same_and_left_out_when_it_does_not()
    {
        var plan = Plan(
            Read(
                Row("10", "", "10", "Hand tools", "MG"),
                Row("10", "", "10", "Hand tools", "MG"),
                Row("10", "", "11", "Power tools", "MG"),
                Row("10", "", "11", "Something else", "MG")));

        (plan.RowsRead, plan.Added, plan.Unchanged, plan.Refused).ShouldBe((4, 2, 1, 1));
        plan.Remarks.Single(remark => remark.Code == "number_repeated").Severity.ShouldBe(ReadSeverity.Info);
        var twice = plan.Remarks.Single(remark => remark.Code == "number_twice");
        (twice.Row, twice.Severity).ShouldBe((5, ReadSeverity.Warning));
        plan.Groups.Single(group => group.Row.Number == "11").Row.Description.ShouldBe("Power tools");
    }

    [Fact]
    public void A_group_whose_row_names_nothing_that_exists_is_put_under_the_longest_leading_part_of_its_own_number_that_is_one_and_marked_to_check()
    {
        var plan = Plan(
            Read(
                Row("10", "", "10", "Hand tools", "MG"),
                Row("10", "", "1010", "Wrenches", "SG"),
                Row("10", "", "1020", "Pliers", "SG"),
                Row("10", "1099", "102030", "Cutters", "PG")));

        plan.Groups.Single(group => group.Row.Number == "102030").ParentNormalizedNumber.ShouldBe("1020");
        var check = plan.Remarks.Single(remark => remark.Code == "parent_from_number");
        (check.Row, check.Severity).ShouldBe((5, ReadSeverity.Check));
        check.Message.ShouldContain("1099");
        check.Message.ShouldContain("1020");
        plan.Refused.ShouldBe(0);
    }

    [Fact]
    public void A_group_whose_row_names_no_group_at_all_is_placed_by_its_number_the_same_way()
    {
        var plan = Plan(Read(Row("", "", "10", "Hand tools", "MG"), Row("", "", "1010", "Wrenches", "SG")));

        plan.Groups.Single(group => group.Row.Number == "1010").ParentNormalizedNumber.ShouldBe("10");
        plan.Remarks.Single().Code.ShouldBe("parent_from_number");
        plan.Remarks.Single().Message.ShouldContain("names no main group");
    }

    [Fact]
    public void A_row_that_names_a_group_of_the_wrong_kind_is_placed_by_its_number_too()
    {
        // Its sub group column names a main group, which cannot be what a product group sits under.
        var plan = Plan(Read(Row("10", "", "10", "Hand tools", "MG"), Row("10", "", "1010", "Wrenches", "SG"), Row("10", "10", "101010", "Spanners", "PG")));

        plan.Groups.Single(group => group.Row.Number == "101010").ParentNormalizedNumber.ShouldBe("1010");
        plan.Remarks.Single().Code.ShouldBe("parent_from_number");
    }

    [Fact]
    public void A_group_with_no_group_to_sit_under_is_left_out_and_so_is_what_would_have_sat_under_it()
    {
        var plan = Plan(
            Read(
                Row("10", "", "10", "Hand tools", "MG"),
                Row("20", "", "2010", "Orphan sub group", "SG"),
                Row("20", "2010", "201010", "Under the orphan", "PG"),
                Row("10", "1010", "101010", "Under nothing", "PG")));

        plan.Added.ShouldBe(1);
        plan.Refused.ShouldBe(3);
        plan.Remarks.Where(remark => remark.Code == "parent_missing").Select(remark => remark.Row).ShouldBe([3, 4, 5]);
        plan.Groups.Select(group => group.Row.Number).ShouldBe(["10"]);
    }

    [Fact]
    public void A_group_the_company_has_is_still_somewhere_to_sit_under_when_the_list_leaves_its_own_row_out()
    {
        var plan = Plan(
            Read(Row("10", "", "10", "", "MG"), Row("10", "10", "1010", "Wrenches", "SG")),
            Held(1, ProductGroupLevel.Main, "10", "Hand tools"));

        plan.Groups.Single().ParentNormalizedNumber.ShouldBe("10");
        (plan.Added, plan.Refused).ShouldBe((1, 1));
    }

    [Fact]
    public void A_list_that_names_another_main_group_than_the_sub_group_sits_under_is_marked_to_check()
    {
        var plan = Plan(
            Read(
                Row("10", "", "10", "Hand tools", "MG"),
                Row("20", "", "20", "Power tools", "MG"),
                Row("10", "1010", "1010", "Wrenches", "SG"),
                Row("20", "1010", "101010", "Spanners", "PG")));

        var check = plan.Remarks.Single(remark => remark.Code == "main_group_differs");
        (check.Row, check.Severity).ShouldBe((5, ReadSeverity.Check));
        plan.Groups.Single(group => group.Row.Number == "101010").ParentNormalizedNumber.ShouldBe("1010");
    }

    [Fact]
    public void A_new_group_under_a_group_that_is_switched_off_is_loaded_and_marked_to_check()
    {
        var plan = Plan(Read(Row("10", "", "1010", "Wrenches", "SG")), Held(1, ProductGroupLevel.Main, "10", "Hand tools", active: false));

        plan.Added.ShouldBe(1);
        plan.Remarks.Single(remark => remark.Code == "parent_inactive").Severity.ShouldBe(ReadSeverity.Check);
    }

    [Fact]
    public void The_groups_the_company_has_that_the_list_does_not_name_are_counted_and_left_alone()
    {
        var plan = Plan(
            Read(Row("10", "", "10", "Hand tools", "MG")),
            Held(1, ProductGroupLevel.Main, "10", "Hand tools"),
            Held(2, ProductGroupLevel.Main, "11", "Power tools"),
            Held(3, ProductGroupLevel.Sub, "1110", "Drills", "11"));

        plan.NotInFile.ShouldBe(2);
        plan.Unchanged.ShouldBe(1);
    }

    [Fact]
    public void A_number_is_found_whatever_its_case_and_a_difference_in_case_alone_is_not_a_change()
    {
        var plan = Plan(Read(Row("", "", "ab1", "Hand tools", "MG")), Held(1, ProductGroupLevel.Main, "AB1", "Hand tools"));

        plan.Groups.ShouldHaveSingleItem().Action.ShouldBe(ProductGroupAction.Unchanged);
    }

    [Fact]
    public void The_rows_are_all_accounted_for_whatever_becomes_of_them_and_the_remarks_come_most_urgent_first()
    {
        var reading = Read(
            Row("10", "", "10", "Hand tools", "MG"),
            Row("10", "", "11", "Power tools", "MG"),
            Row("10", "", "11", "Another", "MG"),
            Row("10", "", "12", "", "MG"),
            Row("10", "1010", "1010", "Wrenches", "SG"),
            Row("30", "", "3010", "Orphan", "SG"));
        var plan = Plan(reading, Held(1, ProductGroupLevel.Main, "10", "Old name"));

        (plan.Added + plan.Changed + plan.Unchanged + plan.Refused).ShouldBe(plan.RowsRead);
        plan.Remarks.Select(remark => remark.Severity).ShouldBe(plan.Remarks.Select(remark => remark.Severity).OrderByDescending(severity => severity));
        plan.Remarks[0].Severity.ShouldBe(ReadSeverity.Warning);
    }
}
