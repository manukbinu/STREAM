using System.Net.Mail;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What the enquiries of an RFQ need to know about a supplier. The addresses are read here and go no further than the mail that is sent: they are never part of an answer.</summary>
internal sealed record SupplierFacts(long Id, string Code, string Name, bool IsActive, IReadOnlyList<string> Recipients);

/// <summary>Everything about an RFQ that its enquiries are made from, read once.</summary>
internal sealed record EnquiryContext(
    Rfq Rfq,
    IReadOnlyList<RfqLine> Lines,
    IReadOnlyDictionary<long, string> ItemCodes,
    IReadOnlyDictionary<long, string> UnitCodes,
    IReadOnlyDictionary<long, IReadOnlyList<EnquirySheetCertificate>> Certificates,
    IReadOnlyDictionary<long, ItemSupplierResolution> Resolved,
    List<RfqEnquiry> Enquiries,
    List<RfqEnquiryLine> EnquiryLines,
    List<RfqEnquiryFile> EnquiryFiles,
    IReadOnlyDictionary<long, SupplierFacts> Suppliers,
    IReadOnlyDictionary<long, EnquiryQuotation> Quotations,
    RfqSettings? Settings,
    string CustomerName,
    string CustomerCode)
{
    /// <summary>The line's number among the RFQ's lines, from 1: the number the screens show.</summary>
    public int NumberOf(RfqLine line) => Lines.ToList().FindIndex(candidate => candidate.Id == line.Id) + 1;

    public IEnumerable<long> LineIdsOf(RfqEnquiry enquiry) => EnquiryLines.Where(line => line.EnquiryId == enquiry.Id).Select(line => line.RfqLineId);

    /// <summary>The certificates a line asks for, by code; none for a line that asks for none.</summary>
    public IReadOnlyList<EnquirySheetCertificate> CertificatesOf(RfqLine line) => Certificates.GetValueOrDefault(line.Id, []);
}

/// <summary>
/// Works out who an RFQ can be sent to and what each is sent: for every line, the suppliers that supply its item (the item's own manufacturers that can be written to, with the suppliers the item names,
/// else the ones that deal in its manufacturers; only when that leaves nobody its sub group's, else its main group's, see <see cref="SupplierResolution"/>), grouped by supplier; merged with what has been saved, so that the person can leave items out, give a supplier its own words, and see what has been sent.
/// </summary>
internal sealed class EnquiryPlanner(IAdministrationDb db, SupplierResolver resolver, BranchReach reach, EnquiryLetterhead letterhead, ICallerSecurity caller)
{
    public async Task<EnquiryContext> LoadAsync(Rfq rfq, CancellationToken cancellationToken)
    {
        var lines = await db.RfqLines.AsNoTracking()
            .Where(line => line.RfqId == rfq.Id)
            .OrderBy(line => line.SortOrder).ThenBy(line => line.Id)
            .ToListAsync(cancellationToken);

        // Items and units are named whether or not they are still offered, and read apart from the lines: "including deleted" applies to a whole query.
        var itemIds = lines.Select(line => line.ItemId).OfType<long>().Distinct().ToList();
        var items = itemIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.ItemsIncludingDeleted().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Code, cancellationToken);
        var unitIds = lines.Select(line => line.UnitId).OfType<long>().Distinct().ToList();
        var units = unitIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.UnitsOfMeasureIncludingDeleted().AsNoTracking().Where(unit => unitIds.Contains(unit.Id)).ToDictionaryAsync(unit => unit.Id, unit => unit.Code, cancellationToken);
        var resolved = await resolver.ResolveAsync(itemIds, cancellationToken);
        var certificates = await CertificatesAsync([.. lines.Select(line => line.Id)], cancellationToken);

        var enquiries = await db.RfqEnquiries.Where(enquiry => enquiry.RfqId == rfq.Id).OrderBy(enquiry => enquiry.Id).ToListAsync(cancellationToken);
        var enquiryIds = enquiries.Select(enquiry => enquiry.Id).ToList();
        var enquiryLines = enquiryIds.Count == 0 ? [] : await db.RfqEnquiryLines.Where(line => enquiryIds.Contains(line.EnquiryId)).ToListAsync(cancellationToken);
        var enquiryFiles = enquiryIds.Count == 0 ? [] : await db.RfqEnquiryFiles.Where(file => enquiryIds.Contains(file.EnquiryId)).OrderBy(file => file.Id).ToListAsync(cancellationToken);

        var supplierIds = resolved.Values.SelectMany(resolution => resolution.Suppliers.Select(supplier => supplier.Id)).Concat(enquiries.Select(enquiry => enquiry.SupplierId)).Distinct().ToList();
        var suppliers = await SuppliersAsync(supplierIds, cancellationToken);

        var quotations = await QuotationsAsync(rfq.Id, cancellationToken);
        var settings = await db.RfqSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var customer = (await RfqReads.CustomersAsync(db, [rfq.CustomerId], cancellationToken)).GetValueOrDefault(rfq.CustomerId);

        return new EnquiryContext(
            rfq, lines, items, units, certificates, resolved, enquiries, enquiryLines, enquiryFiles, suppliers, quotations, settings, customer?.Name ?? string.Empty, customer?.Code ?? string.Empty);
    }

    /// <summary>The quotation each supplier has for the RFQ, by supplier. Nobody is told of them here who may not read them there.</summary>
    private async Task<IReadOnlyDictionary<long, EnquiryQuotation>> QuotationsAsync(long rfqId, CancellationToken cancellationToken)
    {
        if (!caller.Allows(PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.View))
        {
            return new Dictionary<long, EnquiryQuotation>();
        }

        return await db.SupplierQuotations.AsNoTracking()
            .Where(quotation => quotation.RfqId == rfqId && quotation.SupplierId != null)
            .Select(quotation => new { SupplierId = quotation.SupplierId!.Value, quotation.Id, quotation.Number, quotation.LatestRevision, quotation.Status })
            .ToDictionaryAsync(
                quotation => quotation.SupplierId,
                quotation => new EnquiryQuotation(quotation.Id, quotation.Number, quotation.LatestRevision, QuotationWire.Of(quotation.Status)),
                cancellationToken);
    }

    /// <summary>What each line asks for, by line: a certificate is named whether or not it is still offered. Its remarks are not read, so they cannot reach a supplier.</summary>
    public async Task<IReadOnlyDictionary<long, IReadOnlyList<EnquirySheetCertificate>>> CertificatesAsync(List<long> lineIds, CancellationToken cancellationToken)
    {
        if (lineIds.Count == 0)
        {
            return new Dictionary<long, IReadOnlyList<EnquirySheetCertificate>>();
        }

        var links = await db.RfqLineCertificates.AsNoTracking()
            .Where(link => lineIds.Contains(link.RfqLineId))
            .Select(link => new { link.RfqLineId, link.CertificateId })
            .ToListAsync(cancellationToken);
        if (links.Count == 0)
        {
            return new Dictionary<long, IReadOnlyList<EnquirySheetCertificate>>();
        }

        var wanted = links.Select(link => link.CertificateId).Distinct().ToList();
        var named = await db.ProductCertificatesIncludingDeleted().AsNoTracking()
            .Where(certificate => wanted.Contains(certificate.Id))
            .Select(certificate => new { certificate.Id, certificate.Code, certificate.Name, certificate.Description })
            .ToDictionaryAsync(certificate => certificate.Id, certificate => new EnquirySheetCertificate(certificate.Code, certificate.Name, certificate.Description), cancellationToken);

        return links.GroupBy(link => link.RfqLineId).ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<EnquirySheetCertificate>)[.. group.Select(link => named.GetValueOrDefault(link.CertificateId))
                .OfType<EnquirySheetCertificate>()
                .OrderBy(certificate => certificate.Code, StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>These suppliers with the addresses they are written to, of the ones the person may see; one that is switched off or deleted is there and says so.</summary>
    public async Task<IReadOnlyDictionary<long, SupplierFacts>> SuppliersAsync(List<long> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<long, SupplierFacts>();
        }

        var rows = await (await reach.VisibleAsync<Supplier>(true, cancellationToken)).AsNoTracking()
            .Where(supplier => ids.Contains(supplier.Id))
            .Select(supplier => new { supplier.Id, supplier.Code, supplier.Name, supplier.IsActive, supplier.IsDeleted, supplier.Email })
            .ToListAsync(cancellationToken);
        var contacts = await db.SupplierContacts.AsNoTracking()
            .Where(contact => ids.Contains(contact.SupplierId) && contact.Email != null)
            .OrderBy(contact => contact.SortOrder).ThenBy(contact => contact.Id)
            .Select(contact => new { contact.SupplierId, contact.Email })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            row => row.Id,
            row => new SupplierFacts(
                row.Id,
                row.Code,
                row.Name,
                row.IsActive && !row.IsDeleted,
                Recipients(row.Email, contacts.Where(contact => contact.SupplierId == row.Id).Select(contact => contact.Email))));
    }

    /// <summary>The addresses an enquiry goes to: the supplier's own first, then its contacts', each once and each a real address. Whether a supplier can be asked at all is whether there is one.</summary>
    internal static List<string> Recipients(string? own, IEnumerable<string?> contacts)
    {
        var found = new List<string>();
        foreach (var address in new[] { own }.Concat(contacts))
        {
            var clean = address?.Trim();
            if (clean is { Length: > 0 } && MailAddress.TryCreate(clean, out var parsed) && string.Equals(parsed.Address, clean, StringComparison.OrdinalIgnoreCase)
                && !found.Contains(clean, StringComparer.OrdinalIgnoreCase))
            {
                found.Add(clean);
            }
        }

        return found;
    }

    // ---- The words ---------------------------------------------------------------------------------------------------------------

    public static string DefaultSubject(EnquiryContext context) => DefaultSubject(context.Rfq, context.Settings);

    public static string DefaultSubject(Rfq rfq, RfqSettings? settings) => EnquiryTexts.Fill(settings?.EnquirySubject ?? EnquiryTexts.DefaultSubject, rfq.Number, rfq.ReplyBy);

    public static string DefaultBody(EnquiryContext context) => DefaultBody(context.Rfq, context.Settings);

    public static string DefaultBody(Rfq rfq, RfqSettings? settings) => EnquiryTexts.Fill(settings?.EnquiryBody ?? EnquiryTexts.DefaultBody, rfq.Number, rfq.ReplyBy);

    /// <summary>What every supplier is told, unless it has its own words: what was saved on the RFQ, else what the company's default makes.</summary>
    public static string CommonSubject(EnquiryContext context) => context.Rfq.EnquirySubject ?? DefaultSubject(context);

    public static string CommonBody(EnquiryContext context) => context.Rfq.EnquiryBody ?? DefaultBody(context);

    public static string SubjectOf(EnquiryContext context, RfqEnquiry enquiry) => enquiry.Subject ?? CommonSubject(context);

    public static string BodyOf(EnquiryContext context, RfqEnquiry enquiry) => enquiry.Body ?? CommonBody(context);

    // ---- The plan ----------------------------------------------------------------------------------------------------------------

    /// <summary>The suppliers each line can be sent to, by supplier: the lines it supplies, in the order of the RFQ.</summary>
    public static Dictionary<long, List<RfqLine>> Candidates(EnquiryContext context)
    {
        var candidates = new Dictionary<long, List<RfqLine>>();
        foreach (var line in context.Lines)
        {
            if (line.ItemId is not { } itemId || !context.Resolved.TryGetValue(itemId, out var resolution))
            {
                continue;
            }

            foreach (var supplier in resolution.Suppliers)
            {
                if (!candidates.TryGetValue(supplier.Id, out var list))
                {
                    candidates[supplier.Id] = list = [];
                }

                list.Add(line);
            }
        }

        return candidates;
    }

    public RfqEnquiryPlan Plan(EnquiryContext context)
    {
        var rfq = context.Rfq;
        var canSend = caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.Send);
        if (!rfq.IsOpenForEnquiries)
        {
            return new RfqEnquiryPlan(RfqErrorsOf.Wire(rfq.Status), false, false, string.Empty, string.Empty, null, false, string.Empty, string.Empty, [], [], db.VersionOf(rfq));
        }

        var candidates = Candidates(context);
        var supplierIds = candidates.Keys.Concat(context.Enquiries.Select(enquiry => enquiry.SupplierId)).Distinct()
            .Where(context.Suppliers.ContainsKey)
            .OrderBy(id => context.Suppliers[id].Code, StringComparer.OrdinalIgnoreCase);

        var suppliers = new List<EnquirySupplierPlan>();
        foreach (var supplierId in supplierIds)
        {
            suppliers.Add(SupplierPlan(context, supplierId, candidates.GetValueOrDefault(supplierId) ?? []));
        }

        var uncovered = new List<EnquiryUncoveredLine>();
        foreach (var line in context.Lines)
        {
            if (line.ItemId is not { } itemId)
            {
                uncovered.Add(new EnquiryUncoveredLine(line.Id, context.NumberOf(line), line.Description, "no_item"));
            }
            else if (!context.Resolved.TryGetValue(itemId, out var resolution) || resolution.Suppliers.Count == 0)
            {
                uncovered.Add(new EnquiryUncoveredLine(line.Id, context.NumberOf(line), line.Description, "no_supplier"));
            }
        }

        return new RfqEnquiryPlan(
            RfqErrorsOf.Wire(rfq.Status),
            true,
            canSend,
            CommonSubject(context),
            CommonBody(context),
            rfq.ReplyBy,
            rfq.EnquirySubject is not null,
            DefaultSubject(context),
            DefaultBody(context),
            suppliers,
            uncovered,
            db.VersionOf(rfq));
    }

    private static EnquirySupplierPlan SupplierPlan(EnquiryContext context, long supplierId, List<RfqLine> candidateLines)
    {
        var supplier = context.Suppliers[supplierId];
        var enquiry = context.Enquiries.FirstOrDefault(candidate => candidate.SupplierId == supplierId);
        var saved = enquiry is null ? null : context.LineIdsOf(enquiry).ToHashSet();

        // What a supplier is offered is what it supplies; what has been saved for it stays shown even if it no longer does.
        var shown = candidateLines.Concat(context.Lines.Where(line => saved?.Contains(line.Id) == true && candidateLines.All(candidate => candidate.Id != line.Id)))
            .OrderBy(line => context.Lines.ToList().FindIndex(candidate => candidate.Id == line.Id))
            .ToList();
        var lines = new List<EnquiryLinePlan>();
        foreach (var line in shown)
        {
            var basis = line.ItemId is { } itemId && context.Resolved.TryGetValue(itemId, out var resolution) && resolution.Suppliers.Any(found => found.Id == supplierId)
                ? (resolution.ManufacturerSupplierIds.Contains(supplierId) ? ItemSupplierBasis.ManufacturerSelf : resolution.Basis)
                : null;
            lines.Add(new EnquiryLinePlan(
                line.Id,
                context.NumberOf(line),
                line.ItemId is { } code ? context.ItemCodes.GetValueOrDefault(code) : null,
                line.Description,
                line.Quantity,
                line.UnitId is { } unit ? context.UnitCodes.GetValueOrDefault(unit) : null,
                saved is null || saved.Contains(line.Id),
                basis,
                [.. context.CertificatesOf(line).Select(certificate => certificate.Code)]));
        }

        var subject = enquiry is null ? CommonSubject(context) : SubjectOf(context, enquiry);
        var body = enquiry is null ? CommonBody(context) : BodyOf(context, enquiry);
        var done = enquiry is { IsDone: true };
        var cannot = done ? null : WhyItCannotBeAsked(supplier);

        return new EnquirySupplierPlan(
            supplierId,
            supplier.Code,
            supplier.Name,
            enquiry?.Id,
            enquiry is null ? "not_planned" : Wire(enquiry),
            cannot is null && !done,
            cannot,
            enquiry?.SentAt,
            enquiry?.SentByName,
            enquiry?.Attempts ?? 0,
            enquiry?.LastError,
            subject,
            body,
            enquiry is not null && HasOwnText(context, enquiry),
            enquiry is not null && context.EnquiryFiles.Any(file => file.EnquiryId == enquiry.Id),
            lines,
            Warnings(context, subject, body, [.. shown.Where(line => lines.First(plan => plan.RfqLineId == line.Id).Included)]),
            context.Quotations.GetValueOrDefault(supplierId));
    }

    /// <summary>One that went out keeps the words it went with, whoever wrote them: they are its own only where they are not what every supplier is told.</summary>
    private static bool HasOwnText(EnquiryContext context, RfqEnquiry enquiry) =>
        enquiry.IsLocked
            ? (enquiry.Subject is { } subject && subject != CommonSubject(context)) || (enquiry.Body is { } body && body != CommonBody(context))
            : enquiry.Subject is not null || enquiry.Body is not null;

    /// <summary>Why a supplier cannot be written to, in the words the screens show; null when it can.</summary>
    public static string? WhyItCannotBeAsked(SupplierFacts? supplier) =>
        supplier is not { IsActive: true } ? "This supplier is switched off."
        : supplier.Recipients.Count == 0 ? "This supplier has no email address on record."
        : null;

    /// <summary>Where an enquiry stands. One that was sent and came back is <c>undelivered</c>, and can be sent again; it stays that while sending it again does not succeed.</summary>
    public static string Wire(RfqEnquiry enquiry) => enquiry.Status switch
    {
        RfqEnquiryStatus.Sending => "sending",
        RfqEnquiryStatus.Sent => enquiry.DeliveryFailedAt is null ? "sent" : "undelivered",
        RfqEnquiryStatus.Failed => enquiry.IsLocked ? "undelivered" : "failed",
        _ => "not_sent",
    };

    /// <summary>Whether the customer is named anywhere in what would go to a supplier: the subject, the message, the delivery terms and the wording of the lines it is asked about.</summary>
    public static List<EnquiryWarning> Warnings(EnquiryContext context, string subject, string body, IReadOnlyList<RfqLine> included)
    {
        var rfq = context.Rfq;
        var needles = EnquiryScreening.Needles(context.CustomerName, context.CustomerCode, rfq.CustomerRfqNumber, rfq.BuyerName);
        if (needles.Count == 0)
        {
            return [];
        }

        var texts = new List<(string Where, string? Text)> { ("The subject", subject), ("The message", body), (EnquiryWarning.DeliveryTerms, rfq.Incoterm) };
        foreach (var line in included)
        {
            var number = context.NumberOf(line);
            texts.Add(($"Line {number}, description", line.Description));
            texts.Add(($"Line {number}, specification", line.Specification));
            texts.Add(($"Line {number}, manufacturer", line.ManufacturerName));
            texts.Add(($"Line {number}, part number", line.PartNumber));
            foreach (var certificate in context.CertificatesOf(line))
            {
                texts.Add(($"Line {number}, certificate {certificate.Code}", $"{certificate.Name}\n{certificate.Description}"));
            }
        }

        return [.. EnquiryScreening.Find(needles, texts).Select(mention => EnquiryWarning.CustomerNamed(mention.Where))];
    }

    // ---- The sheet ---------------------------------------------------------------------------------------------------------------

    /// <summary>What a supplier receives as the sheet: the company's letterhead, the RFQ number, the supplier's own ID and name, and the lines it is asked about. Nothing about the customer.</summary>
    public async Task<EnquirySheet> SheetAsync(EnquiryContext context, SupplierFacts supplier, IReadOnlyCollection<long> lineIds, CancellationToken cancellationToken)
    {
        var rfq = context.Rfq;
        var head = await letterhead.ReadAsync(rfq.CompanyId, cancellationToken);
        var numbers = await NumbersInQuotationAsync(rfq.Id, supplier.Id, cancellationToken);
        var sheetLines = new List<EnquirySheetLine>();
        foreach (var line in context.Lines.Where(candidate => lineIds.Contains(candidate.Id)))
        {
            sheetLines.Add(new EnquirySheetLine(
                numbers.GetValueOrDefault(line.Id, sheetLines.Count + 1),
                line.ItemId is { } itemId ? context.ItemCodes.GetValueOrDefault(itemId) : null,
                line.Description,
                line.Specification,
                line.ManufacturerName,
                line.PartNumber,
                line.Quantity,
                line.UnitId is { } unitId ? context.UnitCodes.GetValueOrDefault(unitId) : null,
                line.RequiredDate,
                context.CertificatesOf(line)));
        }

        return new EnquirySheet(head.CompanyName, head.Lines, rfq.Number, head.Today, supplier.Code, supplier.Name, rfq.ReplyBy, rfq.Currency, rfq.Incoterm, sheetLines);
    }

    /// <summary>
    /// The numbers the RFQ's lines have in the quotation this supplier already has for the RFQ (somebody put in what it said on the telephone, before it was written to). The sheet then uses the same numbers,
    /// so that what comes back in it falls on the right items. A supplier with no quotation gets its lines numbered from 1.
    /// </summary>
    private async Task<IReadOnlyDictionary<long, int>> NumbersInQuotationAsync(long rfqId, long supplierId, CancellationToken cancellationToken)
    {
        var numbered = await (
            from quotation in db.SupplierQuotations.AsNoTracking()
            join revision in db.SupplierQuotationRevisions.AsNoTracking() on quotation.Id equals revision.QuotationId
            join line in db.SupplierQuotationLines.AsNoTracking() on revision.Id equals line.RevisionId
            where quotation.RfqId == rfqId && quotation.SupplierId == supplierId && revision.Number == SupplierQuotationRevision.Original && line.RfqLineId != null
            select new { LineId = line.RfqLineId!.Value, line.Number }).ToListAsync(cancellationToken);
        return numbered.ToDictionary(line => line.LineId, line => line.Number);
    }

    /// <summary>The name a sheet is given: the RFQ's number and the supplier's ID, nothing else, so that a file name never says who the supplier is.</summary>
    public static string FileName(string rfqNumber, string supplierCode, string extension) => $"{rfqNumber} enquiry {supplierCode}.{extension}";
}
