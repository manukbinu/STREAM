using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>A price comparison and what belongs to it (docs/adr/0069): what the entities themselves decide, before any request is made.</summary>
public sealed class PriceComparisonTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);
    private static readonly StatusChange Ada = new(Morning, 42, "Ada Lovelace");

    private static readonly QuotationLineAsked Gasket = new(1, 101, 201, "ITM-201", " Spiral gasket ", " ", null, null, 10, 7, "EA", new DateOnly(2027, 3, 1));

    private static PriceComparison NewOne() => PriceComparison.Create("PC-26-00001", Rfq.Create("RFQ-26-00012", new RfqProfile(7), "Ada Lovelace"), Ada);

    private static PriceComparisonLine Line() => PriceComparisonLine.Create(PriceComparisonRevision.FirstOf(NewOne(), "USD"), 1, "rfq-101", Gasket);

    [Fact]
    public void It_is_a_draft_with_the_companys_own_number()
    {
        DocumentNumbers.PriceComparison(2026, 1).ShouldBe("PC-26-00001");

        var comparison = NewOne();

        (comparison.Status, comparison.LatestRevision, comparison.CreatedByName, comparison.AuditLabel).ShouldBe((PriceComparisonStatus.Draft, 0, "Ada Lovelace", "PC-26-00001"));
        Should.Throw<DomainException>(() => PriceComparison.Create(" ", Rfq.Create("RFQ-26-00012", new RfqProfile(7), "Ada"), Ada));
    }

    [Fact]
    public void It_is_completed_once_and_taken_back_once_and_the_log_names_suppliers_by_their_ids()
    {
        var comparison = NewOne();
        comparison.Reopen().Error!.Code.ShouldBe("price_comparison.not_completed");

        comparison.Complete("RFQ-26-00012", new Dictionary<string, string> { ["SED-V011"] = "1, 3" }, "2", null).IsSuccess.ShouldBeTrue();
        (comparison.Status, comparison.Changes).ShouldBe((PriceComparisonStatus.Completed, 1));
        comparison.Complete("RFQ-26-00012", new Dictionary<string, string>(), null, null).Error!.Code.ShouldBe("price_comparison.completed");

        var raised = comparison.TakeRaisedActivities().Single();
        (raised.ActivityType, raised.Description).ShouldBe((ActivityNames.CompletePriceComparison, "Completed price comparison 'PC-26-00001' of RFQ 'RFQ-26-00012'"));
        raised.NewValues!.Value.GetProperty("selected").GetProperty("SED-V011").GetString().ShouldBe("1, 3");

        comparison.Reopen().IsSuccess.ShouldBeTrue();
        comparison.Status.ShouldBe(PriceComparisonStatus.Draft);
        comparison.TakeRaisedActivities().Single().ActivityType.ShouldBe(ActivityNames.ReopenPriceComparison);
    }

    [Fact]
    public void The_log_says_what_was_changed_and_whose_id_was_chosen()
    {
        var comparison = NewOne();

        comparison.RecordSaved(["the currency", "the exchange rates", "the choice for item 2"], new Dictionary<string, string> { ["2"] = "SED-V012" });

        var raised = comparison.TakeRaisedActivities().Single();
        raised.Description.ShouldBe("Changed the currency, the exchange rates and the choice for item 2 in price comparison 'PC-26-00001'");
        raised.NewValues!.Value.GetProperty("choices").GetProperty("2").GetString().ShouldBe("SED-V012");
        comparison.Changes.ShouldBe(1);
    }

    [Fact]
    public void Its_currency_and_rates_are_kept_tidy_and_only_what_changed_is_said()
    {
        var revision = PriceComparisonRevision.FirstOf(NewOne(), " usd ");
        revision.Currency.ShouldBe("USD");

        ComparisonRate[] rates = [new("GBP", 1.27m, true, null), new("EUR", 1.0859m, false, Morning)];
        revision.Change("USD", rates, "  First round \r\n").ShouldBe(["the exchange rates", "the remarks"]);
        revision.Rates().Select(rate => rate.Currency).ShouldBe(["EUR", "GBP"]);
        revision.Remarks.ShouldBe("First round");

        // The same in another order, and written with more zeros, is the same.
        revision.Change("USD", [new("EUR", 1.085900m, false, Morning), new("GBP", 1.27m, true, null)], "First round").ShouldBeEmpty();
        revision.Change("AED", [], null).ShouldBe(["the currency", "the exchange rates", "the remarks"]);
        Should.Throw<DomainException>(() => revision.Change("AED", [new("EUR", 0m, true, null)], null));
    }

    [Fact]
    public void What_it_said_when_it_was_completed_is_read_back_as_it_was_and_goes_when_it_is_taken_back()
    {
        var revision = PriceComparisonRevision.FirstOf(NewOne(), "USD");
        ComparedSupplier supplier = new(11, "SED-V011", 1100, "SQ-26-00011", 1, new DateOnly(2027, 1, 31), "FCA", 1, 130m, [new ComparisonNote("not_checked", "Not checked yet.")]);
        ComparisonNote confirmed = new("not_checked", "Supplier SED-V011, quotation SQ-26-00011: Not checked yet.");

        revision.Complete(new ComparisonResult([supplier], [], 2, 1, 130m, [], [confirmed], "stamp"), Ada);

        (revision.CompletedAt, revision.CompletedBy, revision.CompletedByName).ShouldBe((Morning, 42, "Ada Lovelace"));
        (revision.ItemCount, revision.OfferedCount, revision.SelectedTotal).ShouldBe((2, 1, 130m));
        var read = revision.Suppliers().Single();
        (read with { Notes = supplier.Notes }).ShouldBe(supplier);
        read.Notes.ShouldBe(supplier.Notes);
        revision.Notes().ShouldBe([confirmed]);

        revision.Reopen();
        (revision.CompletedAt, revision.CompletedByName, revision.ItemCount, revision.SelectedTotal).ShouldBe((null, null, null, null));
        revision.Suppliers().ShouldBeEmpty();
        revision.Notes().ShouldBeEmpty();
    }

    [Fact]
    public void An_item_starts_from_what_was_asked_and_keeps_what_a_person_says()
    {
        var line = Line();
        (line.Description, line.Specification, line.Quantity, line.UnitCode, line.Choice, line.Outcome).ShouldBe(("Spiral gasket", null, 10m, "EA", ComparisonChoice.Lowest, null));

        line.Decide(new ComparisonDecision(12, 8, " PC ", ComparisonChoice.Supplier, 11, "  Delivers\r\nin time ")).ShouldBeTrue();
        line.Decided().ShouldBe(new ComparisonDecision(12, 8, "PC", ComparisonChoice.Supplier, 11, "Delivers\nin time"));
        line.Decide(new ComparisonDecision(12.000m, 8, "PC", ComparisonChoice.Supplier, 11, "Delivers\nin time")).ShouldBeFalse();

        Should.Throw<DomainException>(() => line.Decide(new ComparisonDecision(0, 8, "PC", ComparisonChoice.Lowest, null, null)));
        Should.Throw<DomainException>(() => line.Decide(new ComparisonDecision(1, 8, "PC", ComparisonChoice.Supplier, null, null)));
        Should.Throw<DomainException>(() => line.Decide(new ComparisonDecision(1, 8, "PC", ComparisonChoice.LeftOut, 11, null)));
    }

    [Fact]
    public void An_offer_is_kept_as_it_stood()
    {
        ComparedOffer offer = new(
            11, 1100, 1, 4, 12.80m, "EUR", 1.0859m, 13.89952m, 139.00m, 21, new DateOnly(2027, 1, 31), "Italy", "Acme", "SG-50", "Ex stock", true, [new ComparisonNote("other_quantity", "Asked for 8 EA, not 10.")]);

        var kept = PriceComparisonOffer.Create(Line(), offer, isSelected: true);

        kept.IsSelected.ShouldBeTrue();
        var read = kept.Compared();
        (read with { Notes = offer.Notes }).ShouldBe(offer);
        read.Notes.ShouldBe(offer.Notes);
        read.CanBeSelected.ShouldBeTrue();
    }

    [Fact]
    public void Being_compared_moves_the_version_of_a_quotation_and_says_nothing()
    {
        var quotation = SupplierQuotation.ByPerson("SQ-26-00001", Rfq.Create("RFQ-26-00012", new RfqProfile(7), "Ada Lovelace"), 11, Ada);

        quotation.RecordCompared();

        quotation.Changes.ShouldBe(1);
        quotation.TakeRaisedActivities().ShouldBeEmpty();
    }
}
