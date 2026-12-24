using System.Text.RegularExpressions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Contracts.Mail;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// What a mail says about where it belongs, and nothing else of it: the references and the numbers of RFQs and proposals it names, and where; our own sheets that came with it; who wrote it and to whom; and
/// what kind of mail it is.
/// </summary>
internal sealed record ReplyClues
{
    /// <summary>The most references and numbers that are looked up of one mail. A mail that names more is a list of something, not an answer.</summary>
    public const int MostNamed = 50;

    public string? From { get; init; }

    public IReadOnlyList<string> Recipients { get; init; } = [];

    /// <summary>It went to somebody beside the organization's mailbox.</summary>
    public bool WentToOthers { get; init; }

    /// <summary>The domain of the organization's mailbox: an address of it is a colleague's.</summary>
    public string? OwnDomain { get; init; }

    /// <summary>It was written from the organization's mailbox itself.</summary>
    public bool IsOwn { get; init; }

    /// <summary>Its sender's address is of the same domain as the organization's mailbox: a colleague. Not when the mail service could not confirm the sender: anybody can write such an address.</summary>
    public bool IsFromColleague { get; init; }

    public bool IsAutomatic { get; init; }

    public bool IsDeliveryFailure { get; init; }

    /// <summary>A document came with it, of a kind that a quotation keeps.</summary>
    public bool HasDocument { get; init; }

    /// <summary>Of a notice that a mail could not be delivered: the addresses it names, the organization's own left out.</summary>
    public IReadOnlyList<string> NamedAddresses { get; init; } = [];

    public IReadOnlyList<MailReference> SubjectReferences { get; init; } = [];

    /// <summary>In the names of the mails that hang on it: a notice that a mail could not be delivered often carries that mail.</summary>
    public IReadOnlyList<MailReference> AttachedReferences { get; init; } = [];

    public IReadOnlyList<MailReference> TextReferences { get; init; } = [];

    public IReadOnlyList<string> SubjectNumbers { get; init; } = [];

    public IReadOnlyList<string> TextNumbers { get; init; } = [];

    public IReadOnlyList<string> FileNumbers { get; init; } = [];

    /// <summary>The numbers of proposals it names, which a customer knows them by.</summary>
    public IReadOnlyList<string> SubjectProposals { get; init; } = [];

    public IReadOnlyList<string> TextProposals { get; init; } = [];

    public IReadOnlyList<string> FileProposals { get; init; } = [];

    public IReadOnlyList<AnsweredSheet> Sheets { get; init; } = [];

    public IReadOnlyList<long> References() => [.. SubjectReferences.Concat(AttachedReferences).Concat(TextReferences).Select(reference => reference.Id).Distinct().Take(MostNamed)];

    public IReadOnlyList<string> Numbers() => [.. SubjectNumbers.Concat(Sheets.Select(sheet => sheet.RfqNumber)).Concat(TextNumbers).Concat(FileNumbers).Distinct(StringComparer.Ordinal).Take(MostNamed)];

    public IReadOnlyList<string> Proposals() => [.. SubjectProposals.Concat(TextProposals).Concat(FileProposals).Distinct(StringComparer.Ordinal).Take(MostNamed)];

    public static ReplyClues Of(MailboxMessage message, string mailbox, IReadOnlyList<AnsweredSheet> sheets)
    {
        ArgumentNullException.ThrowIfNull(message);
        var names = message.Attachments.Select(file => file.Name).ToList();
        var from = message.FromAddress?.Trim();
        var domain = MailAddresses.DomainOf(mailbox);
        return new ReplyClues
        {
            From = from,
            Recipients = message.Recipients,
            WentToOthers = message.Recipients.Any(address => !string.Equals(address.Trim(), mailbox.Trim(), StringComparison.OrdinalIgnoreCase)),
            OwnDomain = domain,
            IsOwn = message.IsOwn,
            IsFromColleague = !message.SenderCheckFailed && MailAddresses.IsOf(from, domain),
            IsAutomatic = message.IsAutomatic,
            IsDeliveryFailure = message.IsDeliveryFailure,
            HasDocument = message.Attachments.Any(ReplyFiles.IsDocument),
            NamedAddresses = message.IsDeliveryFailure ? [.. MailAddresses.In(message.Text).Where(address => !MailAddresses.IsOf(address, domain))] : [],
            SubjectReferences = MailReferences.Find(message.Subject),
            AttachedReferences = [.. names.SelectMany(MailReferences.Find).Distinct()],
            TextReferences = MailReferences.Find(message.Text),
            SubjectNumbers = MailReferences.FindRfqNumbers(message.Subject),
            TextNumbers = MailReferences.FindRfqNumbers(message.Text),
            FileNumbers = [.. names.SelectMany(MailReferences.FindRfqNumbers).Distinct(StringComparer.Ordinal)],
            SubjectProposals = MailReferences.FindProposalNumbers(message.Subject),
            TextProposals = MailReferences.FindProposalNumbers(message.Text),
            FileProposals = [.. names.SelectMany(MailReferences.FindProposalNumbers).Distinct(StringComparer.Ordinal)],
            Sheets = [.. sheets.Select(ReplyMatcher.Numbered)],
        };
    }
}

/// <summary>An RFQ a mail may belong to: one that is there and has been approved, of whichever company, with the suppliers that were asked.</summary>
internal sealed record ReplyRfq(long Id, string Number, long CompanyId, long BranchId, IReadOnlyList<ReplySupplier> Suppliers)
{
    public ReplyCustomer Customer { get; init; } = ReplyCustomer.Unknown;

    /// <summary>What the customer is offered for it; null while nobody has made a proposal.</summary>
    public ReplyProposal? Proposal { get; init; }
}

/// <summary>The proposal of an RFQ.</summary>
/// <param name="WasSent">A version of it went to the customer, or may have.</param>
internal sealed record ReplyProposal(long Id, string Number, bool WasSent);

/// <summary>Somebody the company writes to about an RFQ, and what they are known by.</summary>
/// <param name="Addresses">The addresses they have on record.</param>
/// <param name="Writers">The addresses that mails which were filed as theirs came from, a colleague's never among them.</param>
internal abstract record ReplyParty(IReadOnlyList<string> Addresses, IReadOnlyList<string> Writers)
{
    public bool HasOnRecord(string? address) => Holds(Addresses, address);

    public bool IsKnownAs(string? address) => Holds(Addresses, address) || Holds(Writers, address);

    /// <summary>They are known by this address, or by another of the same domain: their own mail system passes a mail on to its people, and names them when that fails.</summary>
    public bool IsNear(string? address) => IsKnownAs(address) || Addresses.Any(known => MailAddresses.IsOf(address, MailAddresses.DomainOf(known)));

    private static bool Holds(IReadOnlyList<string> addresses, string? address) => address is { Length: > 0 } && addresses.Contains(address.Trim(), StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// A supplier that was asked for an RFQ, or has a quotation for it. On record are its own address and its contacts'; a person may have said that a mail from an address nobody knew is from this supplier, which
/// makes it one it writes from.
/// </summary>
internal sealed record ReplySupplier(long Id, string Code, IReadOnlyList<string> Addresses, IReadOnlyList<string> Writers) : ReplyParty(Addresses, Writers);

/// <summary>The customer of an RFQ. On record are its own address, its contacts' and the buyer's, and whatever address its proposal was sent to.</summary>
internal sealed record ReplyCustomer(IReadOnlyList<string> Addresses, IReadOnlyList<string> Writers) : ReplyParty(Addresses, Writers)
{
    public static readonly ReplyCustomer Unknown = new([], []);
}

/// <summary>What the number in a reference stands for: an enquiry or a supplier quotation; or a proposal, and then no supplier is named.</summary>
internal sealed record ReplyTarget(long Reference, long RfqId, long? SupplierId);

/// <summary>What is known about what a mail names, in every company: the RFQs, with the suppliers asked and the customer, and what its references stand for.</summary>
internal sealed record ReplyFacts(IReadOnlyList<ReplyRfq> Rfqs, IReadOnlyList<ReplyTarget> Targets);

/// <summary>What came of looking for where a mail belongs.</summary>
internal enum ReplyPlace
{
    /// <summary>It is no business of ours: nothing of it is kept, and nobody is told.</summary>
    Nowhere,

    /// <summary>
    /// It names an RFQ, and it cannot be said which: the number stands for one in more than one company, or it names several. Or it is the customer's, and nothing has been sent to the customer that it could
    /// answer. It is counted, and a person looks in the mailbox.
    /// </summary>
    Unclear,

    /// <summary>It belongs to an RFQ, and to a supplier unless that cannot be said.</summary>
    Quotation,

    /// <summary>It belongs to the proposal of an RFQ, which the customer has.</summary>
    Proposal,
}

/// <param name="Supplier">Null when it cannot be said which supplier it is from, and a person chooses; and always with a proposal.</param>
/// <param name="Version">The version it names; null when it names none, and it then belongs to the latest.</param>
/// <param name="WentToThem">Of a mail of our own: whether it went to an address of that supplier, or of the customer.</param>
/// <param name="Between">When it is unclear: the RFQs it may be about.</param>
internal sealed record ReplyMatch(ReplyPlace Place, ReplyRfq? Rfq = null, ReplySupplier? Supplier = null, int? Version = null, bool WentToThem = false, IReadOnlyList<ReplyRfq>? Between = null)
{
    public static readonly ReplyMatch Nowhere = new(ReplyPlace.Nowhere);

    /// <summary>It is a mail of our own: written from the mailbox, or by a colleague to the supplier or the customer.</summary>
    public bool IsOurs { get; init; }

    /// <summary>
    /// Of a mail that came back: the notice names addresses, and none of them is this supplier's or customer's, or near one, as far as is known now. It is about a mail that somebody else was sent.
    /// </summary>
    public bool IsAboutAnother { get; init; }

    public static ReplyMatch Unclear(IReadOnlyList<ReplyRfq> between) => new(ReplyPlace.Unclear, Between: between);
}

/// <summary>
/// Decides which RFQ a mail of the organization's mailbox belongs to, and whether to a supplier's quotation (docs/adr/0066) or to the customer's proposal (docs/adr/0071), and to which version; from what it
/// says and what is known, and nothing else. In this order:
/// <list type="number">
/// <item>the reference that ends the subject of everything we send; it names the supplier's version, or the proposal's, whatever address the mail comes from;</item>
/// <item>our own sheet, which holds the RFQ number, the supplier's ID and the revision;</item>
/// <item>the number of the proposal, which only the customer was told, or of the RFQ (in the subject, else in the text, else in the name of a file), together with the address it comes from.</item>
/// </list>
/// A mail of an address that is known as the customer's never becomes a supplier's quotation by a number. When it cannot be said whose it is, it is never guessed: a person chooses, or looks in the mailbox.
/// </summary>
internal static class ReplyMatcher
{
    public static ReplyMatch Match(ReplyClues clues, ReplyFacts facts)
    {
        ArgumentNullException.ThrowIfNull(clues);
        ArgumentNullException.ThrowIfNull(facts);
        if (clues.IsDeliveryFailure)
        {
            return Undelivered(clues, facts);
        }

        if (clues.IsOwn)
        {
            return Own(clues, facts);
        }

        // An out-of-office reply says nothing about a quotation. Some suppliers' systems send their quotations by themselves, and those come with a document.
        if (clues.IsAutomatic && !clues.HasDocument)
        {
            return ReplyMatch.Nowhere;
        }

        // An address that is on record for the customer, or for a supplier that was asked, is theirs, whatever its domain.
        return clues.IsFromColleague && !facts.Rfqs.Any(rfq => rfq.Customer.HasOnRecord(clues.From) || rfq.Suppliers.Any(supplier => supplier.HasOnRecord(clues.From)))
            ? OfColleague(clues, facts)
            : ByReference(clues, facts) ?? BySheet(clues, facts) ?? ByNumber(clues, facts);
    }

    /// <summary>
    /// A mail that was written from the mailbox itself: the copy of one the application sent, or one a person wrote by hand. It is kept only if it went to the supplier, or to the customer; what colleagues say
    /// to each other about it is theirs. The copy of the application's own mail is known by its reference, wherever it went.
    /// </summary>
    private static ReplyMatch Own(ReplyClues clues, ReplyFacts facts)
    {
        bool WentTo(ReplyParty party) => clues.Recipients.Any(party.IsKnownAs);
        if (ByReference(clues, facts) is { Rfq: { } rfq } named)
        {
            return named with { WentToThem = WentTo((ReplyParty?)named.Supplier ?? rfq.Customer), IsOurs = true };
        }

        var rfqs = RfqsNamed(clues, facts).ConvertAll(one => one.Rfq);
        var suppliers = Pairs(rfqs, WentTo);
        var customers = rfqs.FindAll(candidate => candidate.Proposal is { WasSent: true } && WentTo(candidate.Customer));
        return (suppliers, customers) switch
        {
            ([var only], []) => new ReplyMatch(ReplyPlace.Quotation, only.Rfq, only.Supplier, WentToThem: true) { IsOurs = true },
            ([], [var only]) => new ReplyMatch(ReplyPlace.Proposal, only, WentToThem: true) { IsOurs = true },
            _ => ReplyMatch.Nowhere,
        };
    }

    /// <summary>
    /// A mail of a colleague from an address of their own, which the mailbox got too. To the supplier or the customer, it is a mail of ours like one that was written from the mailbox: a reminder is not an
    /// answer. To the mailbox alone, with the reference or our sheet, it hands in what they were answered. Everything else is what colleagues say to each other about it.
    /// </summary>
    private static ReplyMatch OfColleague(ReplyClues clues, ReplyFacts facts)
    {
        if (Own(clues, facts) is { WentToThem: true } ours)
        {
            return ours;
        }

        return clues.WentToOthers ? ReplyMatch.Nowhere : ByReference(clues, facts) ?? BySheet(clues, facts) ?? ReplyMatch.Nowhere;
    }

    /// <summary>
    /// The notice that a mail could not be delivered belongs to whatever that mail's subject names, which it repeats: in its own subject, in the name of the mail it carries, or in its text. Without a
    /// reference it is about some other mail of the mailbox, and is left alone. The reference also stands on a mail that a person forwarded to somebody else, so it is said when the notice names others only.
    /// </summary>
    private static ReplyMatch Undelivered(ReplyClues clues, ReplyFacts facts)
    {
        foreach (var references in new[] { clues.SubjectReferences, clues.AttachedReferences, clues.TextReferences })
        {
            if (Named(references, clues, facts) is { } found)
            {
                var party = (ReplyParty?)found.Supplier ?? found.Rfq.Customer;
                return new ReplyMatch(found.Supplier is null ? ReplyPlace.Proposal : ReplyPlace.Quotation, found.Rfq, found.Supplier, found.Versions[0])
                {
                    IsAboutAnother = clues.NamedAddresses.Count > 0 && !clues.NamedAddresses.Any(party.IsNear),
                };
            }
        }

        return ReplyMatch.Nowhere;
    }

    private static ReplyMatch? ByReference(ReplyClues clues, ReplyFacts facts)
    {
        // A number that was typed into the subject says more than a reference that was left standing from an older mail.
        bool Fits(Whose found)
        {
            var named = facts.Rfqs.Where(candidate => clues.SubjectNumbers.Contains(candidate.Number, StringComparer.Ordinal)).ToList();
            return (named.Count == 0 || named.Exists(candidate => candidate.Number == found.Rfq.Number))
                && (found.Supplier is null || !facts.Rfqs.Any(candidate => IsNamedBy(clues.SubjectProposals, candidate.Proposal)));
        }

        ReplyMatch Place(Whose found, int version) =>
            found.Supplier is { } supplier ? Of(found.Rfq, supplier, version, clues) : new ReplyMatch(ReplyPlace.Proposal, found.Rfq, Version: version);

        // Of several versions in a subject the last asked counts; in a text the first, because a reply repeats the newest mail first.
        if (Named(clues.SubjectReferences, clues, facts) is { } subject && Fits(subject))
        {
            return Place(subject, subject.Versions.Max());
        }

        return Named(clues.TextReferences, clues, facts) is { } text && Fits(text) ? Place(text, text.Versions[0]) : null;
    }

    private static ReplyMatch? BySheet(ReplyClues clues, ReplyFacts facts)
    {
        var named = clues.Sheets
            .Where(sheet => sheet.SupplierCode is not null)
            .SelectMany(sheet => Pairs(facts.Rfqs.Where(rfq => rfq.Number == sheet.RfqNumber), supplier => string.Equals(supplier.Code, sheet.SupplierCode, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(pair => (pair.Rfq.Id, pair.Supplier.Id))
            .ToList();
        return named is [var only] ? Of(only.Rfq, only.Supplier, null, clues) : null;
    }

    private static ReplyMatch ByNumber(ReplyClues clues, ReplyFacts facts)
    {
        var named = RfqsNamed(clues, facts);
        if (named.Count == 0)
        {
            return ReplyMatch.Nowhere;
        }

        var rfqs = named.ConvertAll(one => one.Rfq);
        var suppliers = Pairs(rfqs, supplier => supplier.IsKnownAs(clues.From));
        var customers = rfqs.FindAll(rfq => rfq.Customer.IsKnownAs(clues.From));
        if (customers.Count > 0)
        {
            // An address that both are known by says nothing about which of them wrote. And what the customer writes before it has been sent anything answers nothing that is here.
            return suppliers.Count == 0 && customers is [{ Proposal.WasSent: true } theirs] ? new ReplyMatch(ReplyPlace.Proposal, theirs) : ReplyMatch.Unclear(suppliers.Count == 0 ? customers : rfqs);
        }

        if (suppliers is [var only])
        {
            return Of(only.Rfq, only.Supplier, null, clues);
        }

        // Somebody who answers a reference that was never given here is not a supplier that nobody knows: that is the mail of another installation, which reads the same mailbox and has an RFQ of the same number.
        if (string.IsNullOrWhiteSpace(clues.From) || AnswersAnotherInstallation(clues, facts))
        {
            return ReplyMatch.Nowhere;
        }

        // Nobody knows the address. The number of an RFQ was told to suppliers only, and the number of a proposal to its customer only.
        return named switch
        {
            [{ ByProposal: false } one] => new ReplyMatch(ReplyPlace.Quotation, one.Rfq),
            [{ ByRfq: false, Rfq.Proposal.WasSent: true } one] => new ReplyMatch(ReplyPlace.Proposal, one.Rfq),
            _ => ReplyMatch.Unclear(rfqs),
        };
    }

    private static bool AnswersAnotherInstallation(ReplyClues clues, ReplyFacts facts)
    {
        var references = clues.References();
        return references.Count > 0 && !references.Any(reference => facts.Targets.Any(target => target.Reference == reference));
    }

    /// <summary>The version is the one the mail names, or a later one whose sheet came with it: a supplier may well answer the latest sheet in an older mail.</summary>
    private static ReplyMatch Of(ReplyRfq rfq, ReplySupplier supplier, int? version, ReplyClues clues)
    {
        var sheets = clues.Sheets.Where(sheet => IsOf(sheet, rfq.Number, supplier.Code)).ToList();
        var answered = sheets.Exists(sheet => sheet.HasPrices) ? sheets.FindAll(sheet => sheet.HasPrices) : sheets;
        int? made = answered.Count == 0 ? null : answered.Max(sheet => sheet.Revision);
        return new ReplyMatch(ReplyPlace.Quotation, rfq, supplier, version is null ? made : made is null ? version : Math.Max(version.Value, made.Value));
    }

    /// <summary>The sheet with its RFQ number written the way the company writes it, as numbers are read everywhere else: a space more, or another dash, is not another RFQ.</summary>
    public static AnsweredSheet Numbered(AnsweredSheet sheet) => MailReferences.FindRfqNumbers(sheet.RfqNumber) is [var number] ? sheet with { RfqNumber = number } : sheet;

    /// <summary>Whether a sheet is this supplier's, for this RFQ. One whose supplier's ID was taken out is judged by the RFQ alone.</summary>
    public static bool IsOf(AnsweredSheet sheet, string rfqNumber, string supplierCode) =>
        string.Equals(sheet.RfqNumber, rfqNumber, StringComparison.OrdinalIgnoreCase) && (sheet.SupplierCode is null || string.Equals(sheet.SupplierCode, supplierCode, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whose the references of a mail are: a supplier's quotation, or, with no supplier, the proposal of the RFQ; with the versions in the order they are named.</summary>
    private sealed record Whose(ReplyRfq Rfq, ReplySupplier? Supplier, List<int> Versions);

    /// <summary>
    /// What these references name; null when they name nothing that is known, or more than one thing. A subject that also names a proposal by its number has to name the same one: every mail with a proposal goes
    /// out with both.
    /// </summary>
    private static Whose? Named(IReadOnlyList<MailReference> references, ReplyClues clues, ReplyFacts facts)
    {
        var found = new List<(ReplyRfq Rfq, ReplySupplier? Supplier, int Version)>();
        foreach (var reference in references)
        {
            if (facts.Targets.FirstOrDefault(target => target.Reference == reference.Id) is not { } target || facts.Rfqs.FirstOrDefault(rfq => rfq.Id == target.RfqId) is not { } rfq)
            {
                continue;
            }

            if (target.SupplierId is not { } supplierId)
            {
                if (rfq.Proposal is { WasSent: true } proposal && (clues.SubjectProposals.Count == 0 || IsNamedBy(clues.SubjectProposals, proposal)))
                {
                    found.Add((rfq, null, reference.Revision));
                }
            }
            else if (rfq.Suppliers.FirstOrDefault(supplier => supplier.Id == supplierId) is { } supplier)
            {
                found.Add((rfq, supplier, reference.Revision));
            }
        }

        return found.Count > 0 && found.TrueForAll(one => one.Rfq.Id == found[0].Rfq.Id && one.Supplier?.Id == found[0].Supplier?.Id)
            ? new Whose(found[0].Rfq, found[0].Supplier, found.ConvertAll(one => one.Version))
            : null;
    }

    /// <summary>An RFQ that a mail names by its own number, by the one of its proposal, or by both.</summary>
    private sealed record NamedRfq(ReplyRfq Rfq, bool ByRfq, bool ByProposal);

    /// <summary>The RFQs the mail names by a number, where it says it most plainly: in the subject, else in the text, else in the names of its files.</summary>
    private static List<NamedRfq> RfqsNamed(ReplyClues clues, ReplyFacts facts)
    {
        foreach (var (numbers, proposals) in new[]
        {
            (clues.SubjectNumbers, clues.SubjectProposals),
            (clues.TextNumbers, clues.TextProposals),
            (clues.FileNumbers, clues.FileProposals),
        })
        {
            var named = facts.Rfqs
                .Select(rfq => new NamedRfq(rfq, numbers.Contains(rfq.Number, StringComparer.Ordinal), IsNamedBy(proposals, rfq.Proposal)))
                .Where(one => one.ByRfq || one.ByProposal)
                .ToList();
            if (named.Count > 0)
            {
                return named;
            }
        }

        // Our own sheet without the supplier's ID, or from a supplier that was not asked, still says which RFQ it is about.
        return [.. facts.Rfqs.Where(rfq => clues.Sheets.Any(sheet => sheet.RfqNumber == rfq.Number)).Select(rfq => new NamedRfq(rfq, ByRfq: true, ByProposal: false))];
    }

    private static bool IsNamedBy(IReadOnlyList<string> numbers, ReplyProposal? proposal) => proposal is not null && numbers.Contains(proposal.Number, StringComparer.Ordinal);

    private static List<(ReplyRfq Rfq, ReplySupplier Supplier)> Pairs(IEnumerable<ReplyRfq> rfqs, Func<ReplySupplier, bool> fits) =>
        [.. rfqs.SelectMany(rfq => rfq.Suppliers.Where(fits).Select(supplier => (rfq, supplier)))];
}

/// <summary>The addresses in a mail.</summary>
internal static partial class MailAddresses
{
    public static string? DomainOf(string? address) =>
        address is { } text && text.LastIndexOf('@') is >= 0 and var at && at < text.Length - 1 ? text[(at + 1)..].Trim() : null;

    public static bool IsOf(string? address, string? domain) => domain is not null && string.Equals(DomainOf(address), domain, StringComparison.OrdinalIgnoreCase);

    /// <summary>The addresses of people that a text names, each once. Those of the mail systems themselves are left out, and so are the ids that Microsoft 365 gives a mail, which look like addresses.</summary>
    public static IReadOnlyList<string> In(string text) =>
        [.. Address().Matches(text).Select(match => match.Value).Where(address => !IsOfASystem(address)).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static bool IsOfASystem(string address) =>
        address.StartsWith("postmaster@", StringComparison.OrdinalIgnoreCase)
        || address.StartsWith("mailer-daemon@", StringComparison.OrdinalIgnoreCase)
        || address.StartsWith("MicrosoftExchange", StringComparison.OrdinalIgnoreCase)
        || address.EndsWith(".prod.outlook.com", StringComparison.OrdinalIgnoreCase)
        || address.EndsWith(".prod.exchangelabs.com", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"(?<![\w.%+-])\w[\w.%+'-]{0,63}@(?:[A-Z0-9-]{1,63}\.){1,8}[A-Z]{2,24}(?![\w-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Address();
}

/// <summary>What is known of a file of a mail before it is opened.</summary>
internal static class ReplyFiles
{
    private static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".tif", ".tiff", ".ico", ".emf", ".wmf", ".heic"];

    // What a quotation keeps, pictures aside (RecordFileRules.SupplierQuotations).
    private static readonly string[] Documents = [".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".zip"];

    /// <summary>Whether it says it is a document: no picture, and nothing that mail programs add by themselves, such as a business card or a signature.</summary>
    public static bool IsDocument(MailboxAttachment file) =>
        file.Kind == MailboxAttachmentKinds.File
        && (Documents.Contains(Path.GetExtension(file.Name), StringComparer.OrdinalIgnoreCase)
            || (file.ContentType is { } type && Documents.Contains(DocumentInspector.ExtensionOf(type.Split(';')[0].Trim().ToLowerInvariant()))));

    public static bool IsPicture(MailboxAttachment file) =>
        file.ContentType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true || Pictures.Contains(Path.GetExtension(file.Name), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether it may be an Excel sheet, and so one of ours.</summary>
    public static bool IsWorkbook(MailboxAttachment file) =>
        file.Kind == MailboxAttachmentKinds.File
        && (Path.GetExtension(file.Name).ToUpperInvariant() is ".XLSX" or ".XLS"
            || (file.ContentType is { } type && (type.Contains("spreadsheetml", StringComparison.OrdinalIgnoreCase) || type.Contains("ms-excel", StringComparison.OrdinalIgnoreCase))));
}
