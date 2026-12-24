using System.Globalization;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Contracts.Mail;
using FluentValidation;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>The wording of one item as a person puts it in.</summary>
internal sealed class ProposalWordsInputValidator : AbstractValidator<ProposalWordsInput>
{
    public ProposalWordsInputValidator()
    {
        RuleFor(word => word.Key).NotEmpty().WithMessage("Say which item it is.");
        RuleFor(word => word.Field).Must(field => ProposalWire.FieldOf(field) is not null).WithMessage("The field is description, specification, manufacturer, part_number or delivery_days.");
        RuleFor(word => word.Value).Must((word, value) => ProposalWire.FieldOf(word.Field) != ProposalItemField.Description || !string.IsNullOrWhiteSpace(value)).WithMessage("Enter the description.");
        RuleFor(word => word.Value)
            .Must((word, value) => ProposalWire.FieldOf(word.Field) is not { } field || field == ProposalItemField.DeliveryDays || Length(value) <= MostOf(field))
            .WithMessage(word => $"{Capital(Proposing.NameOf(ProposalWire.FieldOf(word.Field) ?? ProposalItemField.Description))} can have at most {MostOf(ProposalWire.FieldOf(word.Field) ?? ProposalItemField.Description)} characters.");
        RuleFor(word => word.Value)
            .Must((word, value) => ProposalWire.FieldOf(word.Field) != ProposalItemField.DeliveryDays || string.IsNullOrWhiteSpace(value) || IsDays(value))
            .WithMessage($"The delivery time is from 0 to {SupplierQuotationLine.MaxDeliveryDays} days.");
        RuleFor(word => word.Instead).Must(instead => Length(instead) <= RfqLine.MaxSpecification).WithMessage("Reload the proposal and try again.");
    }

    private static int MostOf(ProposalItemField field) => field switch
    {
        ProposalItemField.Description => RfqLine.MaxDescription,
        ProposalItemField.Specification => RfqLine.MaxSpecification,
        ProposalItemField.Manufacturer => RfqLine.MaxManufacturerName,
        _ => RfqLine.MaxPartNumber,
    };

    private static bool IsDays(string value) =>
        int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days <= SupplierQuotationLine.MaxDeliveryDays && days.ToString(CultureInfo.InvariantCulture) == value.Trim();

    private static int Length(string? text) => text?.Trim().Length ?? 0;

    private static string Capital(string words) => char.ToUpperInvariant(words[0]) + words[1..];
}

internal static class ProposalRules
{
    public static IRuleBuilderOptions<T, string?> AtMost<T>(this IRuleBuilder<T, string?> rule, int most, string what) =>
        rule.Must(text => (text?.ReplaceLineEndings("\n").Trim().Length ?? 0) <= most).WithMessage($"{what} can have at most {most} characters.");

    public static IRuleBuilderOptions<T, string?> OneLine<T>(this IRuleBuilder<T, string?> rule, string what) =>
        rule.Must(text => text is null || text.Trim().IndexOfAny(['\r', '\n']) < 0).WithMessage($"{what} is one line.");

    /// <summary>The version of the record that the person was looking at.</summary>
    public static IRuleBuilderOptions<T, uint?> IsSent<T>(this IRuleBuilder<T, uint?> rule, string doing) =>
        rule.NotNull().WithMessage($"Send the version of the proposal you are {doing}.").OverridePropertyName("version");
}

/// <summary>What a person puts into a proposal, whether it is looked at, saved or sent. Its errors name the fields of the window, without the "input" they travel in.</summary>
internal abstract class ProposalInputValidator<TCommand> : AbstractValidator<TCommand>
{
    /// <summary>The items of an RFQ, and as many again that only revisions ask for, each with its five fields.</summary>
    private const int MaxWords = SupplierQuotationLine.MaxLines * 2 * 5;

    protected ProposalInputValidator(Func<TCommand, ProposalInput> input)
    {
        RuleFor(command => input(command).ValidityDays)
            .Must(days => days is null or (>= 1 and <= ProposalRevision.MaxValidityDays))
            .WithMessage($"The validity is from 1 to {ProposalRevision.MaxValidityDays} days.")
            .OverridePropertyName("validityDays");
        RuleFor(command => input(command).VatPercent).Cascade(CascadeMode.Stop).IsVat().OverridePropertyName("vatPercent");
        RuleFor(command => input(command).PaymentTerms).AtMost(ProposalRevision.MaxTermsLine, "The payment terms").OverridePropertyName("paymentTerms");
        RuleFor(command => input(command).DeliveryTerms).AtMost(ProposalRevision.MaxTermsLine, "The delivery terms").OverridePropertyName("deliveryTerms");
        RuleFor(command => input(command).ContactName).AtMost(ProposalRevision.MaxContactName, "The name").OneLine("The name").OverridePropertyName("contactName");
        RuleFor(command => input(command).Recipient)
            .Must(address => string.IsNullOrWhiteSpace(address) || OrgText.IsEmail(address))
            .WithMessage("Enter a valid email address.")
            .OverridePropertyName("recipient");
        RuleFor(command => input(command).Cc)
            .Must(addresses => addresses is null || addresses.All(address => string.IsNullOrWhiteSpace(address) || OrgText.IsEmail(address)))
            .WithMessage("Enter valid email addresses.")
            .Must(addresses => addresses is null || addresses.Count < MailLimits.MaxRecipients)
            .WithMessage($"A mail can go to at most {MailLimits.MaxRecipients} addresses.")
            .OverridePropertyName("cc");
        RuleFor(command => input(command).Subject).AtMost(ProposalRevision.MaxSubject, "The subject").OneLine("The subject").OverridePropertyName("subject");
        RuleFor(command => input(command).Body).AtMost(ProposalRevision.MaxBody, "The message").OverridePropertyName("body");

        RuleFor(command => input(command).Words).Cascade(CascadeMode.Stop)
            .Must(words => words is null || words.Count <= MaxWords)
            .WithMessage($"There can be at most {MaxWords} changes to the wording.")
            .Must(words => words is null || words.Select(word => (word.Key, word.Field)).Distinct().Count() == words.Count)
            .WithMessage("A field of an item can be worded once.")
            .OverridePropertyName("words");
        RuleForEach(command => input(command).Words).SetValidator(new ProposalWordsInputValidator()).OverridePropertyName("words");

        RuleFor(command => input(command).Terms)
            .Must(terms => terms is null || terms.Count <= ProposalTerm.MaxTerms)
            .WithMessage($"There can be at most {ProposalTerm.MaxTerms} sets of terms and conditions.")
            .OverridePropertyName("terms");
        RuleForEach(command => input(command).Terms).ChildRules(term =>
        {
            term.RuleFor(row => row.Title).Cascade(CascadeMode.Stop)
                .Must(title => !string.IsNullOrWhiteSpace(title)).WithMessage("Enter the title.")
                .AtMost(TermsAndConditions.MaxTitle, "The title");
            term.RuleFor(row => row.Body).Cascade(CascadeMode.Stop)
                .Must(body => !string.IsNullOrWhiteSpace(body)).WithMessage("Enter the wording.")
                .AtMost(TermsAndConditions.MaxBody, "The wording");
        }).OverridePropertyName("terms");
    }
}

internal static class VatRules
{
    /// <summary>A VAT percentage, or none: from 0 to 100, with no more decimals than are kept.</summary>
    public static IRuleBuilderOptions<T, decimal?> IsVat<T>(this IRuleBuilder<T, decimal?> rule) =>
        rule.Must(value => value is null or (>= 0 and <= Proposing.MaxVatPercent)).WithMessage($"The VAT is a percentage from 0 to {Proposing.MaxVatPercent:0}.")
            .Must(value => value is not { } percent || decimal.Round(percent, Proposing.VatDecimals) == percent).WithMessage($"The VAT can have at most {Proposing.VatDecimals} decimal places.");
}

internal sealed class PreviewProposalQueryValidator() : ProposalInputValidator<PreviewProposalQuery>(query => query.Input);

internal sealed class GetProposalDocumentQueryValidator() : ProposalInputValidator<GetProposalDocumentQuery>(query => query.Input ?? new ProposalInput());

internal sealed class SaveProposalCommandValidator : ProposalInputValidator<SaveProposalCommand>
{
    public SaveProposalCommandValidator()
        : base(command => command.Input) => RuleFor(command => command.Input.Version).IsSent("changing");
}

internal sealed class SendProposalCommandValidator : ProposalInputValidator<SendProposalCommand>
{
    public SendProposalCommandValidator()
        : base(command => command.Input)
    {
        RuleFor(command => command.Input.Version).IsSent("sending");

        // One that went out before has none: its prices can no longer change.
        RuleFor(command => command.Input.Stamp).NotNull().WithMessage("Send the stamp of what you were looking at.").OverridePropertyName("stamp");
    }
}

internal sealed class MarkProposalSentCommandValidator : ProposalInputValidator<MarkProposalSentCommand>
{
    public MarkProposalSentCommandValidator()
        : base(command => command.Input)
    {
        RuleFor(command => command.Input.Version).IsSent("marking as sent");
        RuleFor(command => command.Input.Stamp).NotNull().WithMessage("Send the stamp of what you were looking at.").OverridePropertyName("stamp");
        RuleFor(command => command.Input.Way).Cascade(CascadeMode.Stop)
            .Must(way => !string.IsNullOrWhiteSpace(way)).WithMessage("Say how the proposal is sent.")
            .AtMost(ProposalRevision.MaxSentWay, "This").OneLine("This")
            .OverridePropertyName("way");
    }
}

internal sealed class AddProposalRevisionCommandValidator : AbstractValidator<AddProposalRevisionCommand>
{
    public AddProposalRevisionCommandValidator()
    {
        RuleFor(command => command.Version).IsSent("revising");
        RuleFor(command => command.ChangeNote).Cascade(CascadeMode.Stop)
            .Must(note => !string.IsNullOrWhiteSpace(note)).WithMessage("Say what the customer asked for.")
            .AtMost(ProposalRevision.MaxChangeNote, "The note");
    }
}

internal sealed class RemoveProposalRevisionCommandValidator : AbstractValidator<RemoveProposalRevisionCommand>
{
    public RemoveProposalRevisionCommandValidator() => RuleFor(command => command.Version).IsSent("changing");
}

internal sealed class FinaliseProposalCommandValidator : AbstractValidator<FinaliseProposalCommand>
{
    public FinaliseProposalCommandValidator()
    {
        RuleFor(command => command.Input.Version).IsSent("finalising");
        RuleFor(command => command.Input.CustomerOrderNumber)
            .AtMost(Proposal.MaxCustomerOrderNumber, "The order number").OneLine("The order number")
            .OverridePropertyName("customerOrderNumber");
    }
}

internal sealed class NotAcceptProposalCommandValidator : AbstractValidator<NotAcceptProposalCommand>
{
    public NotAcceptProposalCommandValidator()
    {
        RuleFor(command => command.Input.Version).IsSent("marking as not accepted");
        RuleFor(command => command.Input.Reason).Cascade(CascadeMode.Stop)
            .Must(reason => !string.IsNullOrWhiteSpace(reason)).WithMessage("Say why the proposal was not accepted.")
            .AtMost(Proposal.MaxReason, "The reason")
            .OverridePropertyName("reason");
    }
}

internal sealed class ReopenProposalCommandValidator : AbstractValidator<ReopenProposalCommand>
{
    public ReopenProposalCommandValidator()
    {
        RuleFor(command => command.Input.Version).IsSent("reopening");
        RuleFor(command => command.Input.Reason).Cascade(CascadeMode.Stop)
            .Must(reason => !string.IsNullOrWhiteSpace(reason)).WithMessage("Say why the proposal is reopened.")
            .AtMost(Proposal.MaxReason, "The reason")
            .OverridePropertyName("reason");
    }
}

internal sealed class AddProposalFilesCommandValidator : AbstractValidator<AddProposalFilesCommand>
{
    public AddProposalFilesCommandValidator() =>
        RuleFor(command => command.FileIds)
            .Must(ids => ids is { Count: > 0 }).WithMessage("Choose a file.")
            .Must(ids => ids is null || ids.Distinct().Count() <= ProposalFile.MaxFilesOfAPerson).WithMessage($"One version can have at most {ProposalFile.MaxFilesOfAPerson} files.");
}

internal sealed class CreateProposalCommandValidator : AbstractValidator<CreateProposalCommand>
{
    public CreateProposalCommandValidator() =>
        RuleFor(command => command.Input.RfqId).NotNull().GreaterThan(0).WithMessage("Choose the RFQ.").OverridePropertyName("rfqId");
}

internal sealed class ListProposalsQueryValidator : AbstractValidator<ListProposalsQuery>
{
    public ListProposalsQueryValidator() =>
        RuleFor(query => query.Status)
            .Must(status => ProposalStatusFilters.TryParse(status, out _))
            .WithMessage("The status is all, draft, sent, finalised, not_accepted or deleted.");
}
