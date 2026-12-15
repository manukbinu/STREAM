using CompanyERP.Administration.Domain.Operations;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>The bid of an RFQ (docs/adr/0059): what the entities themselves decide, before any request is made.</summary>
public sealed class RfqBidEntityTests
{
    private static Rfq NewRfq() => Rfq.Create("RFQ-26-00001", new RfqProfile(7), "Ada Lovelace");

    private static RfqBidAnswers Everything() => new(
        BiddingAs.Direct,
        "  Deliver in two lots  ",
        false,
        30,
        IcvSupplierType.GoodsManufacturer,
        70.3m,
        new DateOnly(2027, 6, 30),
        true,
        BidConfirmation.Partial,
        BidConfirmation.No);

    // ---- the words ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Every_choice_is_written_and_read_as_the_same_lower_case_word()
    {
        BidWords.Word(BiddingAs.Agent).ShouldBe("agent");
        BidWords.Word(BiddingAs.Direct).ShouldBe("direct");
        BidWords.Word(IcvSupplierType.ServiceProvider).ShouldBe("service_provider");
        BidWords.Word(IcvSupplierType.GoodsManufacturer).ShouldBe("goods_manufacturer");
        BidWords.Word(BidConfirmation.Yes).ShouldBe("yes");
        BidWords.Word(BidConfirmation.Partial).ShouldBe("partial");
        BidWords.Word(BidConfirmation.No).ShouldBe("no");
        BidWords.Word(PrincipalStructure.NotApplicable).ShouldBe("not_applicable");
        BidWords.Word(PrincipalStructure.Consortium).ShouldBe("consortium");
        BidWords.Word(PrincipalStructure.JointVenture).ShouldBe("joint_venture");

        BidWords.Word((BiddingAs?)null).ShouldBeNull();
        BidWords.Word((PrincipalStructure?)null).ShouldBeNull();

        foreach (var value in Enum.GetValues<BiddingAs>())
        {
            BidWords.BiddingAsOf(BidWords.Word(value)).ShouldBe(value);
        }

        foreach (var value in Enum.GetValues<IcvSupplierType>())
        {
            BidWords.SupplierTypeOf(BidWords.Word(value)).ShouldBe(value);
        }

        foreach (var value in Enum.GetValues<BidConfirmation>())
        {
            BidWords.ConfirmationOf(BidWords.Word(value)).ShouldBe(value);
        }

        foreach (var value in Enum.GetValues<PrincipalStructure>())
        {
            BidWords.StructureOf(BidWords.Word(value)).ShouldBe(value);
        }
    }

    [Theory]
    [InlineData("Agent", true)]
    [InlineData("  DIRECT ", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("both", false)]
    [InlineData("service_provider", false)]
    public void A_word_is_read_whatever_its_case_a_blank_one_is_no_answer_and_a_word_that_is_not_one_of_them_is_not_read(string? word, bool read)
    {
        BidWords.TryParse(word, out BiddingAs? value).ShouldBe(read);
        if (!read || string.IsNullOrWhiteSpace(word))
        {
            value.ShouldBeNull();
        }
    }

    // ---- the answers --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_bid_keeps_its_answers_tidied_and_knows_when_saving_them_again_changes_nothing()
    {
        var bid = RfqBid.Create(NewRfq());
        bid.Answers().ShouldBe(new RfqBidAnswers());
        bid.Says(new RfqBidAnswers()).ShouldBeTrue();

        bid.Apply(Everything());

        var kept = bid.Answers();
        kept.SpecialInstructions.ShouldBe("Deliver in two lots");
        (kept.BiddingAs, kept.HasTechnicalDeviation, kept.BidValidityDays, kept.BidderIcvType, kept.BidderIcvScore, kept.IcvCertificateExpiry, kept.IsLocalManufacturer, kept.Prequalification, kept.LocalSourcing)
            .ShouldBe((BiddingAs.Direct, false, 30, IcvSupplierType.GoodsManufacturer, 70.3m, new DateOnly(2027, 6, 30), true, BidConfirmation.Partial, BidConfirmation.No));

        bid.Says(Everything()).ShouldBeTrue("the same words with spaces around them say the same");
        bid.Says(Everything() with { BidValidityDays = 31 }).ShouldBeFalse();

        // A blank text is no text, and an answer that is left out clears the one there was.
        bid.Apply(new RfqBidAnswers(SpecialInstructions: "   "));
        bid.Answers().ShouldBe(new RfqBidAnswers());
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(999, true)]
    [InlineData(0, false)]
    [InlineData(1000, false)]
    [InlineData(-5, false)]
    public void The_bid_validity_is_a_whole_number_of_days_from_one_to_999(int days, bool acceptable)
    {
        var bid = RfqBid.Create(NewRfq());

        if (acceptable)
        {
            bid.Apply(new RfqBidAnswers(BidValidityDays: days));
            bid.BidValidityDays.ShouldBe(days);
        }
        else
        {
            Should.Throw<DomainException>(() => bid.Apply(new RfqBidAnswers(BidValidityDays: days))).Code.ShouldBe("rfq_bid.invalid_bid_validity");
        }
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("100", true)]
    [InlineData("70.3", true)]
    [InlineData("99.99", true)]
    [InlineData("-0.01", false)]
    [InlineData("100.01", false)]
    [InlineData("70.123", false)]
    public void A_score_is_a_percentage_from_zero_to_a_hundred_with_at_most_two_decimals(string score, bool acceptable)
    {
        var value = decimal.Parse(score, System.Globalization.CultureInfo.InvariantCulture);
        RfqBid.IsScore(value).ShouldBe(acceptable);

        if (acceptable)
        {
            var bid = RfqBid.Create(NewRfq());
            bid.Apply(new RfqBidAnswers(BidderIcvScore: value));
            bid.BidderIcvScore.ShouldBe(value);
            var principal = RfqPrincipal.Create(NewRfq());
            principal.Apply(new RfqPrincipalAnswers(IcvScore: value));
            principal.IcvScore.ShouldBe(value);
        }
        else
        {
            Should.Throw<DomainException>(() => RfqBid.Create(NewRfq()).Apply(new RfqBidAnswers(BidderIcvScore: value))).Code.ShouldBe("rfq_bid.invalid_icv_score");
            Should.Throw<DomainException>(() => RfqPrincipal.Create(NewRfq()).Apply(new RfqPrincipalAnswers(IcvScore: value))).Code.ShouldBe("rfq_principal.invalid_icv_score");
        }
    }

    [Fact]
    public void The_special_instructions_are_at_most_two_thousand_characters_after_they_are_tidied()
    {
        var bid = RfqBid.Create(NewRfq());

        bid.Apply(new RfqBidAnswers(SpecialInstructions: $"  {new string('x', RfqBid.MaxSpecialInstructions)}  "));
        bid.SpecialInstructions!.Length.ShouldBe(RfqBid.MaxSpecialInstructions);

        Should.Throw<DomainException>(() => bid.Apply(new RfqBidAnswers(SpecialInstructions: new string('x', RfqBid.MaxSpecialInstructions + 1))))
            .Code.ShouldBe("rfq_bid.invalid_special_instructions");
    }

    [Fact]
    public void The_special_instructions_cannot_hold_the_character_a_text_column_cannot_keep()
    {
        var bid = RfqBid.Create(NewRfq());

        RfqBid.HasNul("line one\0line two").ShouldBeTrue();
        RfqBid.HasNul("line one\nline two\ttabbed").ShouldBeFalse();
        RfqBid.HasNul(null).ShouldBeFalse();
        Should.Throw<DomainException>(() => bid.Apply(new RfqBidAnswers(SpecialInstructions: "line one\0line two"))).Code.ShouldBe("rfq_bid.invalid_special_instructions");

        bid.Apply(new RfqBidAnswers(SpecialInstructions: "line one\r\nline two"));
        bid.SpecialInstructions.ShouldBe("line one\r\nline two");
    }

    [Fact]
    public void The_principals_part_keeps_its_answers_and_knows_when_saving_them_again_changes_nothing()
    {
        var principal = RfqPrincipal.Create(NewRfq());
        principal.Says(new RfqPrincipalAnswers()).ShouldBeTrue();

        principal.Apply(new RfqPrincipalAnswers(IcvSupplierType.ServiceProvider, PrincipalStructure.JointVenture, 55.5m));

        principal.Answers().ShouldBe(new RfqPrincipalAnswers(IcvSupplierType.ServiceProvider, PrincipalStructure.JointVenture, 55.5m));
        principal.Says(new RfqPrincipalAnswers(IcvSupplierType.ServiceProvider, PrincipalStructure.JointVenture, 55.5m)).ShouldBeTrue();
        principal.Says(new RfqPrincipalAnswers(IcvSupplierType.ServiceProvider, PrincipalStructure.Consortium, 55.5m)).ShouldBeFalse();
    }

    [Fact]
    public void A_change_to_the_bid_moves_the_version_of_the_bid_and_never_of_the_RFQ()
    {
        var bid = RfqBid.Create(NewRfq());
        var principal = RfqPrincipal.Create(NewRfq());
        bid.Revision.ShouldBe(0);

        bid.Touch();
        principal.Touch();
        principal.Touch();

        bid.Revision.ShouldBe(1);
        principal.Revision.ShouldBe(2);

        // The log says what changed under the RFQ, and the RFQ's own revision (which its window's version follows) stays where it was.
        var rfq = NewRfq();
        rfq.RecordBidChange("Updated the technical details of RFQ 'RFQ-26-00001'", new { bidValidityDays = 7 }, new { bidValidityDays = 8 });

        rfq.Revision.ShouldBe(0);
        rfq.HasRaisedActivities.ShouldBeTrue();
        var raised = rfq.TakeRaisedActivities().ShouldHaveSingleItem();
        raised.ActivityType.ShouldBe("Update");
        raised.Description.ShouldBe("Updated the technical details of RFQ 'RFQ-26-00001'");
        raised.NewValues!.Value.GetProperty("bidValidityDays").GetInt32().ShouldBe(8);
    }

    // ---- the documents ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_kinds_of_document_are_the_entries_of_the_sheet_with_their_numbers_labels_and_words()
    {
        var rows = Enum.GetValues<RfqBidDocumentKind>().Select(kind => (RfqBidDocumentKinds.Number(kind), RfqBidDocumentKinds.Word(kind), RfqBidDocumentKinds.Label(kind))).ToList();

        // The additional documents are not entries of the sheet, so they have no number.
        rows.Select(row => row.Item1).ShouldBe(["3.3", "3.4", "3.7", "3.8", "3.9", "3.10", "3.11.3", "3.11.5", "3.12", "", ""]);
        rows.Select(row => row.Item2).ShouldBe(
        [
            "technical_bid", "catalogue", "taziz_document", "technical_qualification", "commercial_qualification", "power_of_attorney", "icv_certificate", "emiratization_report", "principal",
            "technical_additional", "icv_additional",
        ]);
        rows.Select(row => row.Item3).Distinct().Count().ShouldBe(rows.Count);

        foreach (var kind in Enum.GetValues<RfqBidDocumentKind>())
        {
            RfqBidDocumentKinds.TryParse($" {RfqBidDocumentKinds.Word(kind).ToUpperInvariant()} ", out var read).ShouldBeTrue();
            read.ShouldBe(kind);
        }

        RfqBidDocumentKinds.TryParse("passport", out _).ShouldBeFalse();
        RfqBidDocumentKinds.TryParse(null, out _).ShouldBeFalse();
        RfqBidDocumentKinds.TryParse("", out _).ShouldBeFalse();
    }

    private static RfqBidDocument Document(RfqBidDocumentKind kind, string name = "Quote.pdf", string contentType = "application/pdf") =>
        RfqBidDocument.Create(kind, name, contentType, 1234, new string('a', 64), new string('b', 32));

    [Fact]
    public void An_uploaded_document_belongs_to_nobody_until_a_save_names_it()
    {
        var document = Document(RfqBidDocumentKind.TechnicalBid, "Tech Bid.pdf");

        document.RfqId.ShouldBeNull();
        document.Kind.ShouldBe(RfqBidDocumentKind.TechnicalBid);
        document.FileName.ShouldBe("Tech Bid.pdf");
        document.ContentType.ShouldBe("application/pdf");
        document.SizeBytes.ShouldBe(1234);
        document.DocumentTypeId.ShouldBeNull();
    }

    private const string Excel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [Theory]
    [InlineData("Acme Corp Quotation.PDF", "application/pdf", "document.pdf")]
    [InlineData("quote.hta", "application/pdf", "document.pdf")]
    [InlineData("prices.xlsx", Excel, "document.xlsx")]
    [InlineData("prices.bat", Excel, "document.xlsx")]
    [InlineData("scan.png", "image/jpeg", "document.jpg")]
    [InlineData("bundle", "application/zip", "document.zip")]
    [InlineData("old.xls", "application/vnd.ms-excel", "document.xls")]
    [InlineData("something.pdf", "application/octet-stream", "document")]
    public void A_principals_document_never_keeps_the_name_it_was_uploaded_with_and_has_the_extension_of_what_it_is(string uploaded, string contentType, string kept)
    {
        var document = Document(RfqBidDocumentKind.Principal, uploaded, contentType);

        document.FileName.ShouldBe(kept);
        document.FileName.ShouldNotContain("Acme");
        RfqBidDocument.NeutralName(contentType).ShouldBe(kept);
        document.Extension().ShouldBe(Path.GetExtension(kept));
    }

    [Theory]
    [InlineData("Tech Bid.pdf", "application/pdf", "Tech Bid.pdf")]
    [InlineData("Tech Bid.PDF", "application/pdf", "Tech Bid.PDF")]
    [InlineData("Power of attorney.hta", "application/pdf", "Power of attorney.pdf")]
    [InlineData("datasheet", "image/png", "datasheet.png")]
    [InlineData("photo.jpeg", "image/jpeg", "photo.jpeg")]
    [InlineData("notes.txt", "application/octet-stream", "notes.txt")]
    public void Another_document_is_called_what_it_was_uploaded_as_with_the_extension_its_bytes_call_for(string uploaded, string contentType, string kept) =>
        Document(RfqBidDocumentKind.PowerOfAttorney, uploaded, contentType).FileName.ShouldBe(kept);

    [Fact]
    public void The_eight_entries_of_the_sheet_are_the_fixed_kinds_and_three_kinds_have_a_document_type()
    {
        RfqBidDocumentKinds.Fixed.ShouldBe(
        [
            RfqBidDocumentKind.TechnicalBid,
            RfqBidDocumentKind.Catalogue,
            RfqBidDocumentKind.TazizDocument,
            RfqBidDocumentKind.TechnicalQualification,
            RfqBidDocumentKind.CommercialQualification,
            RfqBidDocumentKind.PowerOfAttorney,
            RfqBidDocumentKind.IcvCertificate,
            RfqBidDocumentKind.EmiratizationReport,
        ]);
        RfqBidDocumentKinds.Additional.ShouldBe([RfqBidDocumentKind.TechnicalAdditional, RfqBidDocumentKind.IcvAdditional]);
        Enum.GetValues<RfqBidDocumentKind>().Where(RfqBidDocumentKinds.HasDocumentType).ShouldBe(
            [RfqBidDocumentKind.Principal, RfqBidDocumentKind.TechnicalAdditional, RfqBidDocumentKind.IcvAdditional]);

        // Every kind is exactly one of: fixed, the principal's, additional.
        foreach (var kind in Enum.GetValues<RfqBidDocumentKind>())
        {
            var sorts = new[] { RfqBidDocumentKinds.Fixed.Contains(kind), kind == RfqBidDocumentKind.Principal, RfqBidDocumentKinds.Additional.Contains(kind) };
            sorts.Count(sort => sort).ShouldBe(1, kind.ToString());
        }

        RfqBidDocumentKinds.TabOf(RfqBidDocumentKind.TechnicalAdditional).ShouldBe("Technical details");
        RfqBidDocumentKinds.TabOf(RfqBidDocumentKind.IcvAdditional).ShouldBe("Bidder ICV");
    }

    [Theory]
    [InlineData(RfqBidDocumentKind.TechnicalAdditional)]
    [InlineData(RfqBidDocumentKind.IcvAdditional)]
    public void An_additional_document_has_a_document_type_like_a_principals_and_keeps_the_name_it_was_uploaded_with(RfqBidDocumentKind kind)
    {
        var rfq = NewRfq();

        var document = Document(kind, "Datasheet.PDF");
        document.FileName.ShouldBe("Datasheet.PDF", "an additional document is told of by its file name, as a fixed one is");
        Should.Throw<DomainException>(() => document.Attach(rfq, null, 0)).Code.ShouldBe("rfq_bid_document.type_required");

        document.Attach(rfq, 5, 2);
        (document.DocumentTypeId, document.SortOrder).ShouldBe((5L, 2));
        document.Stands(5, 2).ShouldBeTrue();
        document.Stands(6, 2).ShouldBeFalse();
        document.Place(6, 0);
        (document.DocumentTypeId, document.SortOrder).ShouldBe((6L, 0));

        // Its name follows what its bytes are, as every bid document's does.
        Document(kind, "Datasheet.hta").FileName.ShouldBe("Datasheet.pdf");
    }

    [Fact]
    public void A_principals_document_needs_its_document_type_and_no_other_document_has_one()
    {
        var rfq = NewRfq();

        var principal = Document(RfqBidDocumentKind.Principal);
        Should.Throw<DomainException>(() => principal.Attach(rfq, null, 0)).Code.ShouldBe("rfq_bid_document.type_required");
        principal.Attach(rfq, 5, 2);
        (principal.DocumentTypeId, principal.SortOrder).ShouldBe((5L, 2));
        principal.Stands(5, 2).ShouldBeTrue();
        principal.Stands(6, 2).ShouldBeFalse();
        principal.Stands(5, 3).ShouldBeFalse();
        principal.Place(6, 0);
        (principal.DocumentTypeId, principal.SortOrder).ShouldBe((6L, 0));

        var fixedDocument = Document(RfqBidDocumentKind.PowerOfAttorney);
        fixedDocument.Attach(rfq, 5, 0);
        fixedDocument.DocumentTypeId.ShouldBeNull("only a principal's or an additional document has a document type");
        fixedDocument.Stands(5, 0).ShouldBeTrue();
    }
}
