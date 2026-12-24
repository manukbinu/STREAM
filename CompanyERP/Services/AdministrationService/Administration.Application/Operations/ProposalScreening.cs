using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Looks, before a proposal goes to the customer, for what the customer should not read in the words that people typed: the name or the ID of a supplier that was asked for the RFQ, and the company's own number of
/// the RFQ (docs/adr/0071). It is what <see cref="EnquiryScreening"/> does for a supplier's sheet, turned round: the person is told where, and decides. It never says which supplier: whoever prepares a proposal
/// may not know them. It is a courtesy and not a guarantee: a supplier that is written in another way is not found.
/// </summary>
internal sealed class ProposalScreening(IAdministrationDb db)
{
    public const string NamesSupplier = "names_supplier";
    public const string NamesRfq = "names_rfq";

    private const int LeastLetters = 3;

    /// <summary>What a company's name ends in that says what kind of company it is: people leave it out when they write about it.</summary>
    private static readonly HashSet<string> LegalForms = new(StringComparer.OrdinalIgnoreCase)
    {
        "llc", "l.l.c", "l.l.c.", "fze", "fzco", "fzc", "fz-llc", "dmcc", "wll", "w.l.l", "w.l.l.", "ltd", "ltd.", "limited", "pvt", "pvt.", "plc", "inc", "inc.", "corp", "corp.", "co", "co.",
        "gmbh", "ag", "kg", "sa", "s.a.", "sas", "srl", "s.r.l.", "spa", "s.p.a.", "bv", "b.v.", "nv", "n.v.", "est", "est.",
    };

    /// <param name="mailOnly">Only the mail is new: the document went out before, and what it says was confirmed then.</param>
    public async Task<IReadOnlyList<ProposalNote>> FindAsync(
        Proposal proposal,
        ProposalState state,
        ProposalResult result,
        IReadOnlySet<string> ownItems,
        bool mailOnly,
        CancellationToken cancellationToken)
    {
        var texts = mailOnly ? Mail(state) : [.. Mail(state), .. Document(state, result, ownItems)];
        texts = texts.FindAll(text => text.Text.Length > 0);
        if (texts.Count == 0)
        {
            return [];
        }

        var notes = new List<ProposalNote>();
        var makes = result.Items.Select(item => item.Manufacturer?.Trim()).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Where(texts, await SupplierNamesAsync(proposal.RfqId, makes, cancellationToken)) is { } named)
        {
            notes.Add(new ProposalNote(NamesSupplier, $"A supplier that was asked for this RFQ is named in {named}. The customer would read it."));
        }

        var rfq = await db.RfqsIncludingDeleted().AsNoTracking().Where(candidate => candidate.Id == proposal.RfqId).Select(candidate => new { candidate.Number, candidate.CustomerRfqNumber }).FirstAsync(cancellationToken);
        if (!string.Equals(rfq.Number, rfq.CustomerRfqNumber, StringComparison.OrdinalIgnoreCase) && Where(texts, [rfq.Number]) is { } numbered)
        {
            notes.Add(new ProposalNote(NamesRfq, $"Your own number of the RFQ stands in {numbered}. The customer knows its RFQ by its own number."));
        }

        return notes;
    }

    private static List<(string Where, string Text)> Mail(ProposalState state) => [("the subject", state.Content.Subject ?? string.Empty), ("the message", state.Content.Body ?? string.Empty)];

    private static IEnumerable<(string Where, string Text)> Document(ProposalState state, ProposalResult result, IReadOnlySet<string> ownItems)
    {
        yield return ("the payment terms", state.Content.PaymentTerms ?? string.Empty);
        yield return ("the delivery terms", state.Content.DeliveryTerms ?? string.Empty);
        foreach (var term in state.Terms)
        {
            yield return ($"the terms \"{term.Title}\"", $"{term.Title}\n{term.Body}");
        }

        var typed = result.Words.ToLookup(word => word.Key, StringComparer.Ordinal);
        foreach (var item in result.Items)
        {
            // What the customer wrote in its RFQ it may read again. An item that only a supplier's revision asks for is in the company's own words.
            var words = ownItems.Contains(item.Key) ? [item.Description, item.Specification, item.Manufacturer, item.PartNumber] : typed[item.Key].Select(word => word.Value).ToArray();
            yield return ($"the wording of item {item.Number}", string.Join('\n', words.OfType<string>()));
        }
    }

    /// <summary>
    /// The names to look for: those of the suppliers that were asked for the RFQ or have a quotation for it, with their IDs. A supplier whose own make is offered is left out: the customer reads that name as the
    /// make.
    /// </summary>
    private async Task<IReadOnlyList<string>> SupplierNamesAsync(long rfqId, HashSet<string> makes, CancellationToken cancellationToken)
    {
        var asked = await db.RfqEnquiries.AsNoTracking().Where(enquiry => enquiry.RfqId == rfqId).Select(enquiry => (long?)enquiry.SupplierId).ToListAsync(cancellationToken);
        var quoted = await db.SupplierQuotations.AsNoTracking().Where(quotation => quotation.RfqId == rfqId).Select(quotation => quotation.SupplierId).ToListAsync(cancellationToken);
        var ids = asked.Concat(quoted).OfType<long>().Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var suppliers = await RfqReads.SuppliersAsync(db, ids, cancellationToken);
        var aliases = (await db.ManufacturerAliases.AsNoTracking().Where(alias => ids.Contains(alias.ManufacturerId)).Select(alias => new { alias.ManufacturerId, alias.Alias }).ToListAsync(cancellationToken))
            .ToLookup(alias => alias.ManufacturerId, alias => alias.Alias);
        return
        [
            .. suppliers.Values
                .Where(supplier => !makes.Contains(supplier.Name.Trim()) && !aliases[supplier.Id].Any(name => makes.Contains(name.Trim())))
                .SelectMany(supplier => new[] { supplier.Code.Trim(), supplier.Name.Trim(), WithoutLegalForm(supplier.Name) })
                .OfType<string>()
                .Where(name => name.Count(char.IsLetterOrDigit) >= LeastLetters)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>"Gulf Valves Trading" for "Gulf Valves Trading L.L.C."; null when one word is left, which could be any word.</summary>
    internal static string? WithoutLegalForm(string name)
    {
        var words = name.Split([' ', ',', '(', ')'], StringSplitOptions.RemoveEmptyEntries).ToList();
        var all = words.Count;
        while (words.Count > 0 && LegalForms.Contains(words[^1]))
        {
            words.RemoveAt(words.Count - 1);
        }

        return words.Count >= 2 && words.Count < all ? string.Join(' ', words) : null;
    }

    /// <summary>Where one of these names stands, in words; null when none does.</summary>
    private static string? Where(List<(string Where, string Text)> texts, IReadOnlyList<string> names)
    {
        var found = texts.FindAll(text => names.Any(name => Holds(text.Text, name))).ConvertAll(text => text.Where);
        return found.Count switch
        {
            0 => null,
            1 => found[0],
            _ => $"{string.Join(", ", found.Take(found.Count - 1))} and {found[^1]}",
        };
    }

    /// <summary>Whether a text holds this name as words of its own, whatever the case: "ABB" is not in "cabbage".</summary>
    internal static bool Holds(string text, string name)
    {
        for (var at = text.IndexOf(name, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + name.Length;
            if ((at == 0 || !char.IsLetterOrDigit(text[at - 1])) && (end == text.Length || !char.IsLetterOrDigit(text[end])))
            {
                return true;
            }
        }

        return false;
    }
}
