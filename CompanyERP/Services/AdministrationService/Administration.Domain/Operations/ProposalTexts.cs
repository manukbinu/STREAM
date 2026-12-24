namespace CompanyERP.Administration.Domain.Operations;

/// <summary>What the words of a proposal's mail are filled in with.</summary>
/// <param name="CustomerRfqNumber">The number the customer gave its RFQ; null when it gave none.</param>
/// <param name="Contact">The person it goes to; null when nobody is named.</param>
/// <param name="Company">The company that makes the proposal, by its registered name.</param>
public sealed record ProposalMailNames(string Number, string? CustomerRfqNumber, string? Contact, string Company);

/// <summary>
/// The words the mail to a customer starts from, and how they are filled in. A company can write its own (Operations, RFQ Settings); a person then changes them on the proposal. The subject always holds the
/// proposal's number, which is how the customer's reply is found again. The company's own number of the RFQ is never among them: the customer knows its RFQ by its own.
/// </summary>
public static class ProposalTexts
{
    public const string NumberPlaceholder = "{number}";
    public const string CustomerRfqPlaceholder = "{yourRfq}";
    public const string ContactPlaceholder = "{contact}";
    public const string CompanyPlaceholder = "{company}";

    public const string DefaultSubject = "Proposal " + NumberPlaceholder + " for " + CustomerRfqPlaceholder;

    public const string DefaultBody =
        "Dear " + ContactPlaceholder + ",\n\n"
        + "Thank you for " + CustomerRfqPlaceholder + ". Please find our proposal " + NumberPlaceholder + " attached, as a PDF and as an Excel file with the same content.\n\n"
        + "If you would like anything changed, please reply to this mail and mention " + NumberPlaceholder + ".\n\n"
        + "Kind regards,\n" + CompanyPlaceholder;

    private const string RevisionBodyTemplate =
        "Dear " + ContactPlaceholder + ",\n\n"
        + "We have revised our proposal " + NumberPlaceholder + ". Please find {revision} attached, as a PDF and as an Excel file with the same content. It replaces what we sent you before.\n\n"
        + "If you would like anything else changed, please reply to this mail and mention " + NumberPlaceholder + ".\n\n"
        + "Kind regards,\n" + CompanyPlaceholder;

    /// <summary>What is said of a mail to a customer that could not be delivered, wherever that is shown. What the other mail system wrote is not repeated.</summary>
    public const string CameBack = "It came back from at least one of the addresses. Check them on the Message tab before you send it again.";

    /// <summary>What the mail of a revision starts from. It names the revision, so that both sides mean the same one.</summary>
    public static string RevisionSubject(int revision, ProposalMailNames names) =>
        Fill($"{SupplierQuotationRevision.NameOf(revision)} of proposal {NumberPlaceholder} for {CustomerRfqPlaceholder}", names);

    public static string RevisionBody(int revision, ProposalMailNames names) =>
        Fill(RevisionBodyTemplate.Replace("{revision}", SupplierQuotationRevision.NameOf(revision), StringComparison.Ordinal), names);

    /// <summary>The template with everything put in.</summary>
    public static string Fill(string template, ProposalMailNames names)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(names);
        return template
            .Replace(NumberPlaceholder, names.Number, StringComparison.OrdinalIgnoreCase)
            .Replace(CustomerRfqPlaceholder, names.CustomerRfqNumber is { } own ? $"your RFQ {own}" : "your request for quotation", StringComparison.OrdinalIgnoreCase)
            .Replace(ContactPlaceholder, names.Contact ?? "Sir or Madam", StringComparison.OrdinalIgnoreCase)
            .Replace(CompanyPlaceholder, names.Company, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a subject template carries the proposal's number, which a customer's reply is found by.</summary>
    public static bool SubjectHoldsTheNumber(string? subject) => subject?.Contains(NumberPlaceholder, StringComparison.OrdinalIgnoreCase) == true;
}
