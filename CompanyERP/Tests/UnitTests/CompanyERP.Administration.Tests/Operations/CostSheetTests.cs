using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>A cost sheet and what belongs to it (docs/adr/0070): what the entities themselves decide, before any request is made, and what of it reaches the log.</summary>
public sealed class CostSheetTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);
    private static readonly StatusChange Ada = new(Morning, 42, "Ada Lovelace");
    private static readonly StatusChange Grace = new(Morning.AddHours(1), 43, "Grace Hopper");

    private static PriceComparison Comparison() => PriceComparison.Create("PC-26-00001", Rfq.Create("RFQ-26-00012", new RfqProfile(7), "Ada Lovelace"), Ada);

    private static CostSheet NewOne() => CostSheet.Create("CS-26-00001", Comparison(), Ada);

    private static CostSheet Submitted()
    {
        var sheet = NewOne();
        sheet.Submit(9, "Managers", "RFQ-26-00012", Ada).IsSuccess.ShouldBeTrue();
        sheet.TakeRaisedActivities();
        return sheet;
    }

    private static CostSheetRevision Revision(string? currency = "USD") => CostSheetRevision.FirstOf(NewOne(), currency);

    private static CostingResult Worked()
    {
        var item = new CostBasisItem("rfq-101", new QuotationLineAsked(1, 101, 201, "ITM-201", "Spiral gasket", null, null, null, 10, 7, "EA", null), ComparisonOutcome.Offered, 11, 13m, 130m, NotLowest: true, Reason: "Sooner");
        var quiet = new CostBasisItem("rfq-102", new QuotationLineAsked(2, 102, 202, "ITM-202", "Ball valve", null, null, null, 2, 7, "EA", null), ComparisonOutcome.NotQuoted);
        return Costing.Work(
            new CostBasis("PC-26-00001", IsCompleted: true, "USD", [item, quiet]),
            new CostTerms(10, [new CostCharge(1, null, ChargeBasis.Amount, 13m, "USD")], new Dictionary<string, CostItemTerms>(), new Dictionary<string, decimal>()));
    }

    // ---- where it stands -------------------------------------------------------------------------------------------------------

    [Fact]
    public void It_is_a_draft_with_the_companys_own_number()
    {
        DocumentNumbers.CostSheet(2026, 1).ShouldBe("CS-26-00001");

        var sheet = NewOne();

        (sheet.Status, sheet.IsChangeable, sheet.LatestRevision, sheet.CreatedByName, sheet.AuditLabel).ShouldBe((CostSheetStatus.Draft, true, 0, "Ada Lovelace", "CS-26-00001"));
        Should.Throw<DomainException>(() => CostSheet.Create(" ", Comparison(), Ada));
    }

    [Fact]
    public void It_is_submitted_to_a_role_and_approved_once()
    {
        var sheet = NewOne();
        sheet.Approve(Grace).Error!.Code.ShouldBe("cost_sheet.not_waiting_for_approval");
        sheet.Reopen(Ada).Error!.Code.ShouldBe("cost_sheet.not_submitted");

        sheet.Submit(9, "Managers", "RFQ-26-00012", Ada).IsSuccess.ShouldBeTrue();

        (sheet.Status, sheet.IsChangeable, sheet.ApproverRoleId, sheet.ApproverRoleName, sheet.StatusChangedBy, sheet.StatusChangedByName).ShouldBe((CostSheetStatus.Submitted, false, 9L, "Managers", 42L, "Ada Lovelace"));
        sheet.Submit(9, "Managers", "RFQ-26-00012", Ada).Error!.Code.ShouldBe("cost_sheet.not_changeable");
        sheet.CanBeDeleted().Error!.Message.ShouldBe("Cost sheet CS-26-00001 is waiting for approval. Choose Change again before you delete it.");

        sheet.Approve(Grace).IsSuccess.ShouldBeTrue();

        (sheet.Status, sheet.IsChangeable, sheet.StatusChangedByName).ShouldBe((CostSheetStatus.Approved, false, "Grace Hopper"));
        sheet.Approve(Grace).Error!.Message.ShouldBe("Cost sheet CS-26-00001 is not waiting for approval: it is approved.");
        sheet.Return("Too late", Grace).Error!.Code.ShouldBe("cost_sheet.not_waiting_for_approval");
        sheet.TakeRaisedActivities().Select(raised => (raised.ActivityType, raised.Description)).ShouldBe(
        [
            (ActivityNames.SubmitCostSheet, "Submitted cost sheet 'CS-26-00001' of RFQ 'RFQ-26-00012' for approval"),
            (ActivityNames.ApproveCostSheet, "Approved cost sheet 'CS-26-00001'"),
        ]);
    }

    [Fact]
    public void Sent_back_it_can_be_changed_and_the_log_says_that_there_is_a_reason_but_not_which()
    {
        var sheet = Submitted();
        sheet.Return("  ", Grace).Error!.Code.ShouldBe("cost_sheet.return_reason_required");
        sheet.Return(new string('x', CostSheet.MaxReturnReason + 1), Grace).Error!.Code.ShouldBe("cost_sheet.return_reason_required");

        sheet.Return(" Take 12% profit,\r\nnot 10% ", Grace).IsSuccess.ShouldBeTrue();

        (sheet.Status, sheet.IsChangeable, sheet.ReturnReason, sheet.CanBeDeleted().IsSuccess).ShouldBe((CostSheetStatus.Returned, true, "Take 12% profit,\nnot 10%", true));
        var raised = sheet.TakeRaisedActivities().Single();
        (raised.ActivityType, raised.Description).ShouldBe((ActivityNames.ReturnCostSheet, "Returned cost sheet 'CS-26-00001' with a reason"));
        $"{raised.OldValues}{raised.NewValues}{raised.Details}".ShouldNotContain("12%");

        // Handed in again, the reason is answered.
        sheet.Submit(9, "Managers", "RFQ-26-00012", Ada).IsSuccess.ShouldBeTrue();
        sheet.ReturnReason.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_can_be_taken_back_whether_or_not_it_was_approved(bool approved)
    {
        var sheet = Submitted();
        if (approved)
        {
            sheet.Approve(Grace);
            sheet.TakeRaisedActivities();
        }

        sheet.Reopen(Ada).IsSuccess.ShouldBeTrue();

        (sheet.Status, sheet.IsChangeable).ShouldBe((CostSheetStatus.Draft, true));
        var raised = sheet.TakeRaisedActivities().Single();
        (raised.ActivityType, raised.Description).ShouldBe((ActivityNames.ReopenCostSheet, "Took back cost sheet 'CS-26-00001' to change it"));
        raised.OldValues!.Value.GetProperty("status").GetString().ShouldBe(approved ? "Approved" : "Submitted");
    }

    [Fact]
    public void Its_version_moves_with_what_belongs_to_it_and_the_log_says_which_parts()
    {
        var sheet = NewOne();
        var before = sheet.Changes;

        sheet.RecordSaved(["the profit percentage", "the charges for the whole RFQ", "the charges of items 2 and 3"]);

        sheet.Changes.ShouldBe(before + 1);
        sheet.TakeRaisedActivities().Single().Description.ShouldBe("Changed the profit percentage, the charges for the whole RFQ and the charges of items 2 and 3 in cost sheet 'CS-26-00001'");
    }

    [Fact]
    public void Its_comparison_moves_with_it_and_has_nothing_to_say_about_that()
    {
        var comparison = Comparison();
        var before = comparison.Changes;

        comparison.RecordCosted();

        comparison.Changes.ShouldBe(before + 1);
        comparison.TakeRaisedActivities().ShouldBeEmpty("making a cost sheet changes nothing on the comparison");
    }

    // ---- the version -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_version_says_which_of_its_parts_changed()
    {
        var revision = Revision();
        (revision.Number, revision.Currency, revision.ProfitPercent).ShouldBe((0, "USD", null));

        revision.Change("USD", 10, [new ComparisonRate("EUR", 1.08m, ByHand: false, Morning)], " For the shutdown ").ShouldBe(["the profit percentage", "the exchange rates", "the remarks"]);
        (revision.ProfitPercent, revision.Remarks, revision.Rates().Single().Currency).ShouldBe((10m, "For the shutdown", "EUR"));
        revision.Change("USD", 10, revision.Rates(), "For the shutdown").ShouldBeEmpty();

        // The currency is the comparison's: nobody chose it here, and what the log says is what a person did.
        revision.Change("AED", 10, [], "For the shutdown").ShouldBe(["the exchange rates"]);
        revision.Currency.ShouldBe("AED");
        revision.Change("USD", 10, [], "For the shutdown").ShouldBeEmpty();
        revision.Currency.ShouldBe("USD");

        Should.Throw<DomainException>(() => revision.Change("USD", -1, [], null));
        Should.Throw<DomainException>(() => revision.Change("USD", Costing.MaxPercent + 1, [], null));
        Should.Throw<DomainException>(() => revision.Change("USD", 10, [new ComparisonRate("EUR", 0, ByHand: true, null)], null));
    }

    [Fact]
    public void Single_items_keep_a_profit_of_their_own()
    {
        var revision = Revision();

        revision.ChangeItemProfits([new CostItemProfit("rfq-102", 5), new CostItemProfit("rfq-101", 0)]).ShouldBe(["rfq-102", "rfq-101"], ignoreOrder: true);
        revision.ItemProfits().ShouldBe([new CostItemProfit("rfq-101", 0), new CostItemProfit("rfq-102", 5)]);
        revision.ChangeItemProfits([new CostItemProfit("rfq-101", 0), new CostItemProfit("rfq-102", 6)]).ShouldBe(["rfq-102"]);
        revision.ChangeItemProfits([]).ShouldBe(["rfq-101", "rfq-102"], ignoreOrder: true);
        Should.Throw<DomainException>(() => revision.ChangeItemProfits([new CostItemProfit("rfq-101", -5)]));
    }

    [Fact]
    public void Submitting_keeps_what_it_came_to_and_taking_it_back_lets_go_of_it()
    {
        var revision = Revision();

        revision.Submit(Worked(), Ada);
        (revision.ItemCount, revision.OfferedCount, revision.CostTotal, revision.ChargesTotal, revision.ProfitTotal, revision.Total).ShouldBe((2, 1, 130m, 13m, 14.30m, 157.30m));
        (revision.SubmittedAt, revision.SubmittedBy, revision.SubmittedByName).ShouldBe((Morning, 42L, "Ada Lovelace"));
        revision.Notes().Select(note => note.Code).ShouldBe(["not_lowest", "not_quoted"]);

        revision.Approve(Grace);
        (revision.ApprovedBy, revision.ApprovedByName).ShouldBe((43L, "Grace Hopper"));

        revision.Reopen();
        new object?[] { revision.ItemCount, revision.OfferedCount, revision.CostTotal, revision.ChargesTotal, revision.ProfitTotal, revision.Total, revision.SubmittedAt, revision.SubmittedBy, revision.SubmittedByName, revision.ApprovedAt, revision.ApprovedBy, revision.ApprovedByName }
            .ShouldAllBe(kept => kept == null);
        revision.Notes().ShouldBeEmpty();
    }

    // ---- the items and the charges ---------------------------------------------------------------------------------------------

    [Fact]
    public void An_item_is_kept_with_everything_that_was_said_about_it()
    {
        var (offered, quiet) = (Worked().Items[0], Worked().Items[1]);

        var line = CostSheetLine.Create(Revision(), offered);
        line.Basis().ShouldBe(offered.Item);
        line.Price().ShouldBe(offered.Price);

        var none = CostSheetLine.Create(Revision(), quiet);
        none.Basis().ShouldBe(quiet.Item);
        (none.Price(), none.SupplierId, none.Outcome).ShouldBe((null, null, ComparisonOutcome.NotQuoted));

        Should.Throw<DomainException>(() => CostSheetLine.Create(Revision(), offered with { Price = null }));
        Should.Throw<DomainException>(() => CostSheetLine.Create(Revision(), quiet with { Item = quiet.Item with { Outcome = null } }));
    }

    [Fact]
    public void A_charge_is_an_amount_in_a_currency_or_a_percentage()
    {
        var charge = CostSheetCharge.Create(Revision(), null, 1, new CostCharge(3, " Sea freight ", ChargeBasis.Amount, 243m, " usd "));
        charge.Charge().ShouldBe(new CostCharge(3, "Sea freight", ChargeBasis.Amount, 243m, "USD"));
        charge.Change(new CostCharge(3, "Sea freight", ChargeBasis.Amount, 243.00m, "USD")).ShouldBeFalse("it says what is there");
        charge.Change(new CostCharge(3, "Sea freight", ChargeBasis.Percentage, 5, "USD")).ShouldBeTrue();
        charge.Charge().ShouldBe(new CostCharge(3, "Sea freight", ChargeBasis.Percentage, 5, null), "a percentage has no currency");

        charge.Settle("Shipping", null, 121.50m);
        (charge.TypeName, charge.Rate, charge.Amount).ShouldBe(("Shipping", null, 121.50m));
        charge.Unsettle();
        (charge.TypeName, charge.Rate, charge.Amount).ShouldBe((null, null, null));

        CostCharge[] wrong =
        [
            new(0, null, ChargeBasis.Amount, 1, "USD"),
            new(3, null, ChargeBasis.Amount, -1, "USD"),
            new(3, null, ChargeBasis.Amount, 1, null),
            new(3, null, ChargeBasis.Percentage, Costing.MaxPercent + 1, null),
            new(3, new string('x', CostSheetCharge.MaxDescription + 1), ChargeBasis.Amount, 1, "USD"),
        ];
        foreach (var one in wrong)
        {
            Should.Throw<DomainException>(() => CostSheetCharge.Create(Revision(), null, 1, one));
        }

        Should.Throw<DomainException>(() => CostSheetCharge.Create(Revision(), string.Empty, 1, charge.Charge()));
        Should.Throw<DomainException>(() => CostSheetCharge.Create(Revision(), null, 0, charge.Charge()));
    }
}
