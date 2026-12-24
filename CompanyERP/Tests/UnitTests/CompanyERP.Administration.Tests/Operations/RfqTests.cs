using System.Reflection;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Notifications;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>An RFQ, its lines, and the number the company gives it: what the entities themselves decide, before any request is made.</summary>
public sealed class RfqTests
{
    private const string AdnocLike = "Elena Marsh";

    private static RfqProfile Profile(long customer = 7, string? currency = "usd") => new(
        customer,
        CustomerRfqNumber: " 6000158172 ",
        RfqDate: new DateOnly(2026, 11, 27),
        Title: "  Transformers  ",
        BuyerName: AdnocLike,
        BuyerEmail: "buyer@example.test",
        Currency: currency,
        Incoterm: "DDU",
        IncotermPlace: "Micco Store",
        ShipTo: "  Site 4  ",
        Remarks: "   ");

    private static Rfq NewRfq(string number = "RFQ-26-00001") => Rfq.Create(number, Profile(), "Ada Lovelace");

    private static void SetStatus(Rfq rfq, RfqStatus status) =>
        typeof(Rfq).GetProperty(nameof(Rfq.Status), BindingFlags.Public | BindingFlags.Instance)!.SetValue(rfq, status);

    // ---- the number ------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(2026, 1, "RFQ-26-00001")]
    [InlineData(2026, 42, "RFQ-26-00042")]
    [InlineData(2027, 99999, "RFQ-27-99999")]
    [InlineData(2026, 100000, "RFQ-26-100000")]
    [InlineData(2100, 7, "RFQ-00-00007")]
    public void The_number_of_an_RFQ_is_the_prefix_the_last_two_digits_of_the_year_and_the_running_number_to_five_digits(int year, int number, string expected) =>
        DocumentNumbers.Rfq(year, number).ShouldBe(expected);

    [Fact]
    public void The_widest_number_still_fits_the_column()
    {
        DocumentNumbers.Rfq(2026, int.MaxValue).Length.ShouldBeLessThanOrEqualTo(DocumentNumbers.MaxRfqNumberLength);
    }

    [Theory]
    [InlineData(2026, 0)]
    [InlineData(2026, -1)]
    [InlineData(1999, 1)]
    public void A_number_that_cannot_exist_is_refused(int year, int number) =>
        Should.Throw<ArgumentOutOfRangeException>(() => DocumentNumbers.Rfq(year, number));

    [Fact]
    public void A_sequence_gives_one_number_after_another_starting_at_one_and_remembers_the_last()
    {
        var sequence = DocumentSequence.Start(DocumentKinds.Rfq, 2026);

        sequence.LastNumber.ShouldBe(0);
        sequence.TakeNext().ShouldBe(1);
        sequence.TakeNext().ShouldBe(2);
        sequence.LastNumber.ShouldBe(2);
        sequence.Kind.ShouldBe("rfq");
        sequence.Year.ShouldBe(2026);
    }

    // ---- the RFQ ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_new_RFQ_is_a_draft_with_the_number_it_was_given_and_what_was_typed_tidied()
    {
        var rfq = NewRfq();

        rfq.Number.ShouldBe("RFQ-26-00001");
        rfq.Status.ShouldBe(RfqStatus.Draft);
        rfq.IsChangeable.ShouldBeTrue();
        rfq.CustomerId.ShouldBe(7);
        rfq.CustomerRfqNumber.ShouldBe("6000158172");
        rfq.RfqDate.ShouldBe(new DateOnly(2026, 11, 27));
        rfq.Title.ShouldBe("Transformers");
        rfq.BuyerName.ShouldBe(AdnocLike);
        rfq.Currency.ShouldBe("USD", "a currency is kept in capitals");
        rfq.ShipTo.ShouldBe("Site 4");
        rfq.Remarks.ShouldBeNull("blank text is nothing");
        rfq.CreatedByName.ShouldBe("Ada Lovelace");
        rfq.AuditLabel.ShouldBe("RFQ-26-00001");
    }

    [Fact]
    public void The_name_of_the_person_who_made_it_is_kept_as_far_as_the_column_holds()
    {
        Rfq.Create("RFQ-26-00001", Profile(), new string('x', 500)).CreatedByName.Length.ShouldBe(Rfq.MaxCreatedByName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("RFQ-26-000000000000000001")]
    public void An_RFQ_needs_a_number_that_fits(string number) =>
        Should.Throw<DomainException>(() => Rfq.Create(number, Profile(), "Ada")).Code.ShouldBe("rfq.invalid_number");

    [Fact]
    public void An_RFQ_is_from_a_customer()
    {
        Should.Throw<DomainException>(() => Rfq.Create("RFQ-26-00001", Profile(customer: 0), "Ada")).Code.ShouldBe("rfq.invalid_customer");
    }

    [Theory]
    [InlineData("US")]
    [InlineData("USDD")]
    [InlineData("U5D")]
    public void A_currency_is_three_letters(string currency) =>
        Should.Throw<DomainException>(() => Rfq.Create("RFQ-26-00001", Profile(currency: currency), "Ada")).Code.ShouldBe("rfq.invalid_currency");

    [Fact]
    public void An_RFQ_without_a_currency_is_fine()
    {
        Rfq.Create("RFQ-26-00001", Profile(currency: null), "Ada").Currency.ShouldBeNull();
        Rfq.Create("RFQ-26-00001", Profile(currency: "  "), "Ada").Currency.ShouldBeNull();
    }

    [Fact]
    public void A_draft_can_be_changed_but_its_number_and_its_maker_stay()
    {
        var rfq = NewRfq();

        var result = rfq.Update(Profile(customer: 9) with { Title = "Switchgear", Currency = "aed" });

        result.IsSuccess.ShouldBeTrue();
        rfq.CustomerId.ShouldBe(9);
        rfq.Title.ShouldBe("Switchgear");
        rfq.Currency.ShouldBe("AED");
        rfq.Number.ShouldBe("RFQ-26-00001");
        rfq.CreatedByName.ShouldBe("Ada Lovelace");
    }

    [Theory]
    [InlineData(RfqStatus.Draft, true)]
    [InlineData(RfqStatus.Returned, true)]
    [InlineData(RfqStatus.Submitted, false)]
    [InlineData(RfqStatus.Approved, false)]
    [InlineData(RfqStatus.Sent, false)]
    public void An_RFQ_can_be_changed_and_deleted_only_while_nobody_is_relying_on_it(RfqStatus status, bool changeable)
    {
        var rfq = NewRfq();
        SetStatus(rfq, status);

        rfq.IsChangeable.ShouldBe(changeable);
        rfq.CanBeDeleted().IsSuccess.ShouldBe(changeable);

        var result = rfq.Update(Profile() with { Title = "Something else" });
        result.IsSuccess.ShouldBe(changeable);
        rfq.Title.ShouldBe(changeable ? "Something else" : "Transformers", "a refusal changes nothing");
    }

    [Theory]
    [InlineData(RfqStatus.Submitted, "waiting for approval")]
    [InlineData(RfqStatus.Approved, "approved")]
    [InlineData(RfqStatus.Sent, "sent to the suppliers")]
    public void The_refusal_says_where_the_RFQ_stands_and_is_a_conflict(RfqStatus status, string words)
    {
        var rfq = NewRfq();
        SetStatus(rfq, status);

        var error = rfq.CanBeDeleted().Error;

        error.Code.ShouldBe("rfq.not_changeable");
        error.Type.ShouldBe(ErrorType.Conflict);
        error.Message.ShouldContain("RFQ-26-00001");
        error.Message.ShouldContain(words);
    }

    [Fact]
    public void A_change_to_the_rows_that_belong_to_the_RFQ_moves_its_version()
    {
        var rfq = NewRfq();

        rfq.RecordRelatedChange("Updated the lines of RFQ 'RFQ-26-00001'", null, null);

        rfq.Revision.ShouldBe(1);
        rfq.HasRaisedActivities.ShouldBeTrue();
    }

    // ---- where it stands: submitted, approved, returned -------------------------------------------------------------------------

    private static StatusChange By(string name = "Grace Hopper", long id = 9) => new(new DateTimeOffset(2027, 2, 3, 8, 0, 0, TimeSpan.Zero), id, name);

    [Fact]
    public void A_draft_is_submitted_keeping_the_role_that_approves_it_and_who_did_it_and_it_is_frozen()
    {
        var rfq = NewRfq();

        var result = rfq.Submit(41, "  Purchasing approvers ", By());

        result.IsSuccess.ShouldBeTrue();
        rfq.Status.ShouldBe(RfqStatus.Submitted);
        rfq.IsChangeable.ShouldBeFalse();
        (rfq.ApproverRoleId, rfq.ApproverRoleName).ShouldBe((41, "Purchasing approvers"));
        (rfq.StatusChangedBy, rfq.StatusChangedByName, rfq.StatusChangedAt).ShouldBe((9, "Grace Hopper", By().At));
        rfq.HasRaisedActivities.ShouldBeTrue();
        rfq.Update(Profile()).Error.Code.ShouldBe("rfq.not_changeable");
        rfq.CanBeDeleted().Error.Code.ShouldBe("rfq.not_changeable");
    }

    [Theory]
    [InlineData(RfqStatus.Submitted)]
    [InlineData(RfqStatus.Approved)]
    [InlineData(RfqStatus.Sent)]
    public void An_RFQ_that_others_rely_on_cannot_be_submitted_again(RfqStatus status)
    {
        var rfq = NewRfq();
        SetStatus(rfq, status);

        rfq.Submit(41, "Approvers", By()).Error.Code.ShouldBe("rfq.not_changeable");

        rfq.Status.ShouldBe(status);
        rfq.ApproverRoleId.ShouldBeNull();
    }

    [Fact]
    public void Only_a_waiting_RFQ_is_approved_and_nothing_else_changes_when_it_is_not()
    {
        var rfq = NewRfq();
        rfq.Approve(By()).Error.Code.ShouldBe("rfq.not_waiting_for_approval");
        rfq.Status.ShouldBe(RfqStatus.Draft);

        rfq.Submit(41, "Approvers", By("Submitter", 1));
        var result = rfq.Approve(By("Approver", 2));

        result.IsSuccess.ShouldBeTrue();
        rfq.Status.ShouldBe(RfqStatus.Approved);
        (rfq.StatusChangedBy, rfq.StatusChangedByName).ShouldBe((2, "Approver"));
        rfq.Approve(By()).Error.Code.ShouldBe("rfq.not_waiting_for_approval");
        rfq.Return("Why not", By()).Error.Code.ShouldBe("rfq.not_waiting_for_approval");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_RFQ_is_not_returned_without_saying_why(string? reason)
    {
        var rfq = NewRfq();
        rfq.Submit(41, "Approvers", By());

        var error = rfq.Return(reason, By()).Error;

        error.Code.ShouldBe("rfq.return_reason_required");
        error.Type.ShouldBe(ErrorType.Validation);
        error.FieldErrors!.Keys.ShouldBe(["reason"]);
        rfq.Status.ShouldBe(RfqStatus.Submitted);
        rfq.Return(new string('x', Rfq.MaxReturnReason + 1), By()).Error.Code.ShouldBe("rfq.return_reason_required");
    }

    [Fact]
    public void A_returned_RFQ_keeps_the_reason_can_be_changed_and_submitted_again_which_forgets_the_reason()
    {
        var rfq = NewRfq();
        rfq.Submit(41, "Approvers", By());

        rfq.Return("  Add the delivery date.  ", By("Approver", 2)).IsSuccess.ShouldBeTrue();

        (rfq.Status, rfq.ReturnReason, rfq.IsChangeable).ShouldBe((RfqStatus.Returned, "Add the delivery date.", true));
        rfq.Update(Profile() with { Title = "Better" }).IsSuccess.ShouldBeTrue();
        rfq.CanBeDeleted().IsSuccess.ShouldBeTrue();

        rfq.Submit(42, "Other approvers", By("Maker", 1)).IsSuccess.ShouldBeTrue();

        (rfq.Status, rfq.ReturnReason, rfq.ApproverRoleId, rfq.ApproverRoleName).ShouldBe((RfqStatus.Submitted, null, 42, "Other approvers"));
    }

    // ---- what a person is told ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_request_for_a_role_is_answered_once_and_a_notice_to_a_person_never_is()
    {
        var request = Notification.ForRole(41, 3, 5, NotificationKinds.RfqSubmitted, "RFQ-26-00001 is waiting for your approval", "From Gulf Gas.", "/operations/rfqs?view=12", "Rfq", 12);
        var notice = Notification.ForUser(9, 3, 5, NotificationKinds.RfqApproved, "RFQ-26-00001 was approved", null, "/operations/rfqs?view=12", "Rfq", 12);

        request.RoleIds.ShouldBe([41]);
        (request.UserId, request.TargetCompanyId, request.TargetBranchId, request.ResolvedAt).ShouldBe((null, 3, 5, null));
        (notice.UserId, notice.RoleIds).ShouldBe((9, null));

        var at = new DateTimeOffset(2027, 2, 3, 9, 0, 0, TimeSpan.Zero);
        request.Resolve(at).ShouldBeTrue();
        request.ResolvedAt.ShouldBe(at);
        request.Resolve(at.AddHours(1)).ShouldBeFalse("it is answered once");
        request.ResolvedAt.ShouldBe(at);
        notice.Resolve(at).ShouldBeFalse();
        notice.ResolvedAt.ShouldBeNull();
    }

    [Fact]
    public void A_notice_can_be_for_a_person_and_a_few_roles_together_and_with_no_role_is_for_the_person_alone()
    {
        var both = Notification.ForUserAndRoles(9, [42, 41, 42], 3, 5, NotificationKinds.QuotationReceived, "A quotation arrived", null, "/operations/supplier-quotations?view=7", "SupplierQuotation", 7);
        both.UserId.ShouldBe(9);
        both.RoleIds.ShouldBe([41, 42]);

        var alone = Notification.ForUserAndRoles(9, [], 3, 5, NotificationKinds.QuotationReceived, "A quotation arrived", null, "/operations/supplier-quotations?view=7", "SupplierQuotation", 7);
        (alone.UserId, alone.RoleIds).ShouldBe((9, null));
    }

    [Fact]
    public void What_a_notification_says_is_cut_to_what_the_columns_hold()
    {
        var notification = Notification.ForUser(9, 3, null, new string('k', 100), new string('t', 500), new string('b', 5000), new string('l', 900), new string('r', 100), 1);

        (notification.Kind.Length, notification.Title.Length, notification.Body!.Length, notification.Link!.Length, notification.RecordType!.Length)
            .ShouldBe((Notification.MaxKind, Notification.MaxTitle, Notification.MaxBody, Notification.MaxLink, Notification.MaxRecordType));
        notification.TargetBranchId.ShouldBeNull("a notice may be about the company as a whole");
    }

    [Fact]
    public void The_role_that_approves_is_chosen_by_its_id_and_the_name_it_has_and_nobody_clears_both()
    {
        var settings = RfqSettings.Create();
        settings.ApproverRoleId.ShouldBeNull();

        settings.ChooseApprover(41, "  Purchasing approvers  ");
        (settings.ApproverRoleId, settings.ApproverRoleName).ShouldBe((41, "Purchasing approvers"));

        settings.ChooseApprover(null, "left over");
        (settings.ApproverRoleId, settings.ApproverRoleName).ShouldBe((null, null));

        settings.ChooseApprover(7, new string('n', 500));
        settings.ApproverRoleName!.Length.ShouldBe(RfqSettings.MaxRoleName);
    }

    // ---- a line ----------------------------------------------------------------------------------------------------------------

    private static RfqLineProfile Line(
        string description = "BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR",
        decimal quantity = 2,
        IReadOnlyList<RfqLineExtra>? extras = null) => new(
        description,
        quantity,
        CustomerLineReference: " 00010 ",
        ItemId: 5,
        CustomerMaterialNumber: " 120013161910 ",
        UnitId: 3,
        RequiredDate: new DateOnly(2027, 1, 15),
        Specification: "  Class: BREATHER  ",
        ManufacturerName: "COMEM",
        PartNumber: " EC2DA ",
        Extras: extras);

    private static RfqLine NewLine(RfqLineProfile? profile = null, int sortOrder = 0)
    {
        var rfq = NewRfq();
        return RfqLine.Create(rfq, profile ?? Line(), sortOrder);
    }

    [Fact]
    public void A_line_keeps_what_the_customer_asked_for_tidied()
    {
        var line = NewLine(sortOrder: 3);

        line.SortOrder.ShouldBe(3);
        line.CustomerLineReference.ShouldBe("00010");
        line.ItemId.ShouldBe(5);
        line.CustomerMaterialNumber.ShouldBe("120013161910");
        line.Description.ShouldBe("BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR");
        line.Quantity.ShouldBe(2m);
        line.UnitId.ShouldBe(3);
        line.RequiredDate.ShouldBe(new DateOnly(2027, 1, 15));
        line.Specification.ShouldBe("Class: BREATHER");
        line.ManufacturerName.ShouldBe("COMEM");
        line.PartNumber.ShouldBe("EC2DA");
        line.Extras().ShouldBeEmpty();
    }

    [Fact]
    public void A_line_with_no_item_yet_is_fine_and_an_item_can_be_matched_later_or_taken_away()
    {
        var line = NewLine(Line() with { ItemId = null });
        line.ItemId.ShouldBeNull();

        line.SetItem(11);
        line.ItemId.ShouldBe(11);

        line.SetItem(null);
        line.ItemId.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_line_needs_a_description(string description) =>
        Should.Throw<DomainException>(() => NewLine(Line(description))).Code.ShouldBe("rfq_line.invalid_description");

    [Fact]
    public void A_description_that_is_too_long_is_refused()
    {
        Should.Throw<DomainException>(() => NewLine(Line(new string('x', RfqLine.MaxDescription + 1)))).Code.ShouldBe("rfq_line.invalid_description");
        NewLine(Line(new string('x', RfqLine.MaxDescription))).Description.Length.ShouldBe(RfqLine.MaxDescription);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-0.001)]
    public void A_line_needs_a_quantity_greater_than_zero(double quantity) =>
        Should.Throw<DomainException>(() => NewLine(Line(quantity: (decimal)quantity))).Code.ShouldBe("rfq_line.invalid_quantity");

    [Fact]
    public void A_quantity_can_have_three_decimals_and_is_kept_as_it_is_and_the_largest_is_the_column_s()
    {
        NewLine(Line(quantity: 0.001m)).Quantity.ShouldBe(0.001m);
        NewLine(Line(quantity: 12.5m)).Quantity.ShouldBe(12.5m);
        NewLine(Line(quantity: RfqLine.MaxQuantity)).Quantity.ShouldBe(RfqLine.MaxQuantity);
        Should.Throw<DomainException>(() => NewLine(Line(quantity: RfqLine.MaxQuantity + 1))).Code.ShouldBe("rfq_line.invalid_quantity");
    }

    [Fact]
    public void The_extra_facts_are_kept_in_order_with_blank_ones_dropped_and_read_back_as_they_were()
    {
        var line = NewLine(Line(extras:
        [
            new RfqLineExtra(" Tag ", " T-101 "),
            new RfqLineExtra("", ""),
            new RfqLineExtra("Plant", "Habshan"),
            new RfqLineExtra("   ", "   "),
            new RfqLineExtra("OEM", "ABB \"Ability\" & Co"),
        ]));

        line.Extras().ShouldBe([new RfqLineExtra("Tag", "T-101"), new RfqLineExtra("Plant", "Habshan"), new RfqLineExtra("OEM", "ABB \"Ability\" & Co")]);
        line.DetailsJson.ShouldStartWith("[");
    }

    [Fact]
    public void A_line_with_no_extra_facts_keeps_an_empty_list_which_is_what_the_column_requires()
    {
        NewLine(Line(extras: null)).DetailsJson.ShouldBe("[]");
        NewLine(Line(extras: [])).DetailsJson.ShouldBe("[]");
    }

    [Fact]
    public void Saving_a_line_as_it_is_says_nothing_changed_and_any_difference_says_it_did()
    {
        var extras = new[] { new RfqLineExtra("Tag", "T-101") };
        var line = NewLine(Line(extras: extras));

        line.Says(Line(extras: extras)).ShouldBeTrue();
        line.Says(Line("  BREATHER, OLTC,PWR XFMR,SILICAGEL,AIR  ", extras: extras)).ShouldBeTrue("spaces around the text are not a change");
        line.Says(Line(quantity: 3, extras: extras)).ShouldBeFalse();
        line.Says(Line(extras: [new RfqLineExtra("Tag", "T-102")])).ShouldBeFalse();
        line.Says(Line(extras: extras) with { ItemId = null }).ShouldBeFalse();
        line.Says(Line(extras: extras) with { UnitId = null }).ShouldBeFalse();
        line.Says(Line(extras: extras) with { RequiredDate = null }).ShouldBeFalse();
        line.Says(Line(extras: extras) with { PartNumber = "OTHER" }).ShouldBeFalse();
    }

    [Fact]
    public void A_line_can_be_changed_and_moved()
    {
        var line = NewLine();

        line.Update(Line("Gasket", 10), 4);

        line.Description.ShouldBe("Gasket");
        line.Quantity.ShouldBe(10m);
        line.SortOrder.ShouldBe(4);
    }

    // ---- a file ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void An_uploaded_file_belongs_to_nobody_until_an_RFQ_takes_it()
    {
        var file = RfqFile.Create("rfq.pdf", "application/pdf", 1234, new string('a', 64), new string('b', 32));

        file.RfqId.ShouldBeNull();
        file.FileName.ShouldBe("rfq.pdf");
        file.ContentType.ShouldBe("application/pdf");
        file.SizeBytes.ShouldBe(1234);
    }
}
