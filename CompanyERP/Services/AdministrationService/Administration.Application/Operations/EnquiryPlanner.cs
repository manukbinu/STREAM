using System.Net.Mail;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Application.WorkingContexts;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What the enquiries of an RFQ need to know about a supplier. The addresses are read here and go no further than the mail that is sent: they are never part of an answer.</summary>
internal sealed record SupplierFacts(long Id, string Code, bool IsActive, IReadOnlyList<string> Recipients);

/// <summary>Everything about an RFQ that its enquiries are made from, read once.</summary>
internal sealed record EnquiryContext(
    Rfq Rfq,
    IReadOnlyList<RfqLine> Lines,
    IReadOnlyDictionary<long, string> ItemCodes,
    IReadOnlyDictionary<long, string> UnitCodes,
    IReadOnlyDictionary<long, ItemSupplierResolution> Resolved,
    List<RfqEnquiry> Enquiries,
    List<RfqEnquiryLine> EnquiryLines,
    List<RfqEnquiryFile> EnquiryFiles,
    IReadOnlyDictionary<long, SupplierFacts> Suppliers,
    RfqSettings? Settings,
    string CustomerName,
    string CustomerCode)
{
    /// <summary>The line's number among the RFQ's lines, from 1: the number the screens show.</summary>
    public int NumberOf(RfqLine line) => Lines.ToList().FindIndex(candidate => candidate.Id == line.Id) + 1;

    public IEnumerable<long> LineIdsOf(RfqEnquiry enquiry) => EnquiryLines.Where(line => line.EnquiryId == enquiry.Id).Select(line => line.RfqLineId);
}

/// <summary>
/// Works out who an RFQ can be sent to and what each is sent: for every line, the suppliers that supply its item (the item's own manufacturers that can be written to, with the suppliers the item names,
/// else the ones that deal in its manufacturers; only when that leaves nobody its sub group's, else its main group's, see <see cref="SupplierResolution"/>), grouped by supplier; merged with what has been saved, so that the person can leave items out, give a supplier its own words, and see what has been sent.
/// </summary>
internal sealed class EnquiryPlanner(IAdministrationDb db, SupplierResolver resolver, BranchReach reach, ICallerSecurity caller, TimeProvider time)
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

        var enquiries = await db.RfqEnquiries.Where(enquiry => enquiry.RfqId == rfq.Id).OrderBy(enquiry => enquiry.Id).ToListAsync(cancellationToken);
        var enquiryIds = enquiries.Select(enquiry => enquiry.Id).ToList();
        var enquiryLines = enquiryIds.Count == 0 ? [] : await db.RfqEnquiryLines.Where(line => enquiryIds.Contains(line.EnquiryId)).ToListAsync(cancellationToken);
        var enquiryFiles = enquiryIds.Count == 0 ? [] : await db.RfqEnquiryFiles.Where(file => enquiryIds.Contains(file.EnquiryId)).OrderBy(file => file.Id).ToListAsync(cancellationToken);

        var supplierIds = resolved.Values.SelectMany(resolution => resolution.Suppliers.Select(supplier => supplier.Id)).Concat(enquiries.Select(enquiry => enquiry.SupplierId)).Distinct().ToList();
        var suppliers = await SuppliersAsync(supplierIds, cancellationToken);

        var settings = await db.RfqSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var customer = (await RfqReads.CustomersAsync(db, [rfq.CustomerId], cancellationToken)).GetValueOrDefault(rfq.CustomerId);

        return new EnquiryContext(rfq, lines, items, units, resolved, enquiries, enquiryLines, enquiryFiles, suppliers, settings, customer?.Name ?? string.Empty, customer?.Code ?? string.Empty);
    }

    private async Task<Dictionary<long, SupplierFacts>> SuppliersAsync(List<long> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await (await reach.VisibleAsync<Supplier>(true, cancellationToken)).AsNoTracking()
            .Where(supplier => ids.Contains(supplier.Id))
            .Select(supplier => new { supplier.Id, supplier.Code, supplier.IsActive, supplier.IsDeleted, supplier.Email })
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

    public static string DefaultSubject(EnquiryContext context) =>
        EnquiryTexts.Fill(context.Settings?.EnquirySubject ?? EnquiryTexts.DefaultSubject, context.Rfq.Number, context.Rfq.ReplyBy);

    public static string DefaultBody(EnquiryContext context) =>
        EnquiryTexts.Fill(context.Settings?.EnquiryBody ?? EnquiryTexts.DefaultBody, context.Rfq.Number, context.Rfq.ReplyBy);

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
                basis));
        }

        var subject = enquiry is null ? CommonSubject(context) : SubjectOf(context, enquiry);
        var body = enquiry is null ? CommonBody(context) : BodyOf(context, enquiry);
        string? cannot = enquiry?.Status == RfqEnquiryStatus.Sent ? null
            : !supplier.IsActive ? "This supplier is switched off."
            : supplier.Recipients.Count == 0 ? "This supplier has no email address on record."
            : null;

        return new EnquirySupplierPlan(
            supplierId,
            supplier.Code,
            enquiry?.Id,
            enquiry is null ? "not_planned" : Wire(enquiry.Status),
            cannot is null && enquiry?.Status != RfqEnquiryStatus.Sent,
            cannot,
            enquiry?.SentAt,
            enquiry?.SentByName,
            enquiry?.Attempts ?? 0,
            enquiry?.LastError,
            subject,
            body,
            enquiry is not null && (enquiry.Subject is not null || enquiry.Body is not null),
            enquiry is not null && context.EnquiryFiles.Any(file => file.EnquiryId == enquiry.Id),
            lines,
            Warnings(context, subject, body, [.. shown.Where(line => lines.First(plan => plan.RfqLineId == line.Id).Included)]));
    }

    public static string Wire(RfqEnquiryStatus status) => status switch
    {
        RfqEnquiryStatus.Sending => "sending",
        RfqEnquiryStatus.Sent => "sent",
        RfqEnquiryStatus.Failed => "failed",
        _ => "not_sent",
    };

    /// <summary>Whether the customer is named anywhere in what would go to a supplier: the subject, the message and the wording of the lines it is asked about.</summary>
    public static List<EnquiryWarning> Warnings(EnquiryContext context, string subject, string body, IReadOnlyList<RfqLine> included)
    {
        var rfq = context.Rfq;
        var needles = EnquiryScreening.Needles(context.CustomerName, context.CustomerCode, rfq.CustomerRfqNumber, rfq.BuyerName);
        if (needles.Count == 0)
        {
            return [];
        }

        var texts = new List<(string Where, string? Text)> { ("The subject", subject), ("The message", body) };
        foreach (var line in included)
        {
            var number = context.NumberOf(line);
            texts.Add(($"Line {number}, description", line.Description));
            texts.Add(($"Line {number}, specification", line.Specification));
            texts.Add(($"Line {number}, manufacturer", line.ManufacturerName));
            texts.Add(($"Line {number}, part number", line.PartNumber));
        }

        return [.. EnquiryScreening.Find(needles, texts).Select(mention => new EnquiryWarning("customer_named", mention.Where, $"{mention.Where} names the customer."))];
    }

    // ---- The sheet ---------------------------------------------------------------------------------------------------------------

    /// <summary>What a supplier receives as the sheet: the company's letterhead, the RFQ number, the supplier's ID, and the lines it is asked about. Nothing about the customer.</summary>
    public async Task<EnquirySheet> SheetAsync(EnquiryContext context, SupplierFacts supplier, IReadOnlyCollection<long> lineIds, CancellationToken cancellationToken)
    {
        var rfq = context.Rfq;
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == rfq.CompanyId, cancellationToken);
        string? country = null;
        if (company?.CountryCode is { Length: > 0 } countryCode)
        {
            country = await db.Countries.AsNoTracking().Where(candidate => candidate.Code == countryCode).Select(candidate => candidate.Name).FirstOrDefaultAsync(cancellationToken);
        }

        var letterhead = new List<string>();
        AddIfAny(letterhead, company?.AddressLine1);
        AddIfAny(letterhead, company?.AddressLine2);
        AddIfAny(letterhead, string.Join(", ", new[] { company?.City, company?.State, company?.PostalCode }.Where(part => !string.IsNullOrWhiteSpace(part))));
        AddIfAny(letterhead, country);
        AddIfAny(letterhead, company?.Phone is { } phone ? $"Tel: {phone}" : null);
        AddIfAny(letterhead, company?.Email is { } email ? $"Email: {email}" : null);
        AddIfAny(letterhead, company?.Website is { } website ? $"Web: {website}" : null);
        AddIfAny(letterhead, company?.TaxNumber is { } tax ? $"Tax number: {tax}" : null);

        var today = await WorkingContextSupport.TodayAsync(db, rfq.CompanyId, time, cancellationToken);
        var sheetLines = new List<EnquirySheetLine>();
        foreach (var line in context.Lines.Where(candidate => lineIds.Contains(candidate.Id)))
        {
            sheetLines.Add(new EnquirySheetLine(
                sheetLines.Count + 1,
                line.ItemId is { } itemId ? context.ItemCodes.GetValueOrDefault(itemId) : null,
                line.Description,
                line.Specification,
                line.ManufacturerName,
                line.PartNumber,
                line.Quantity,
                line.UnitId is { } unitId ? context.UnitCodes.GetValueOrDefault(unitId) : null,
                line.RequiredDate));
        }

        return new EnquirySheet(
            string.IsNullOrWhiteSpace(company?.LegalName) ? company?.Name ?? string.Empty : company.LegalName,
            letterhead,
            rfq.Number,
            today,
            supplier.Code,
            rfq.ReplyBy,
            rfq.Currency,
            rfq.Incoterm,
            sheetLines);
    }

    private static void AddIfAny(List<string> lines, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            lines.Add(text.Trim());
        }
    }

    /// <summary>The name a sheet is given: the RFQ's number and the supplier's ID, nothing else, so that a file name never says who the supplier is.</summary>
    public static string FileName(string rfqNumber, string supplierCode, string extension) => $"{rfqNumber} enquiry {supplierCode}.{extension}";
}
