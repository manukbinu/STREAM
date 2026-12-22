using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Mail;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal static class EnquiryContentTypes
{
    public const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string Pdf = "application/pdf";
}

/// <summary>What the Suppliers tab shows: who the RFQ can be sent to and what each would be sent, merged with what has been saved and sent.</summary>
internal sealed class GetEnquiryPlanHandler(IAdministrationDb db, EnquiryPlanner planner) : IHandler<GetEnquiryPlanQuery, RfqEnquiryPlan>
{
    public async Task<Result<RfqEnquiryPlan>> HandleAsync(GetEnquiryPlanQuery query, CancellationToken cancellationToken)
    {
        // Read tracked, because the version of a row is read from its tracking entry.
        var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == query.RfqId, cancellationToken);
        return rfq is null ? RfqErrorsOf.NotFound : planner.Plan(await planner.LoadAsync(rfq, cancellationToken));
    }
}

/// <summary>
/// Saves what the person decided on the Suppliers tab: what every supplier is told and the day to reply by (on the RFQ), and which suppliers are asked about which lines, each with its own words
/// if it has any (the enquiries). A supplier can be asked only about lines it supplies; an enquiry that is on its way or sent is no longer anybody's to change.
/// </summary>
internal sealed class SaveEnquiryPlanHandler(IAdministrationDb db, EnquiryPlanner planner, IPrivateFileStore store) : IHandler<SaveEnquiryPlanCommand, RfqEnquiryPlan>
{
    public Task<Result<RfqEnquiryPlan>> HandleAsync(SaveEnquiryPlanCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqEnquiryPlan>(db, async () =>
        {
            var input = command.Input;
            var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == command.RfqId, cancellationToken);
            if (rfq is null)
            {
                return RfqErrorsOf.NotFound;
            }

            var version = input.Version!.Value;
            if (db.VersionOf(rfq) != version)
            {
                return CommonErrors.StaleRecord;
            }

            db.ExpectVersion(rfq, version);

            if (!rfq.IsOpenForEnquiries)
            {
                return RfqErrors.NotOpenForEnquiries(rfq.Number, rfq.Status);
            }

            var context = await planner.LoadAsync(rfq, cancellationToken);
            var body = input.Body ?? EnquiryPlanner.CommonBody(context);

            // The words are kept with the day to reply by filled in. If nobody has touched them (they are still what the default makes for the day they were saved with) and the day changes, the day in
            // the words changes with it; words a person has written are never touched.
            if (input.ReplyBy != rfq.ReplyBy)
            {
                var template = context.Settings?.EnquiryBody ?? EnquiryTexts.DefaultBody;
                if (string.Equals(body, EnquiryTexts.Fill(template, rfq.Number, rfq.ReplyBy), StringComparison.Ordinal))
                {
                    body = EnquiryTexts.Fill(template, rfq.Number, input.ReplyBy);
                }
            }

            var written = rfq.SetEnquiryMail(input.Subject ?? EnquiryPlanner.CommonSubject(context), body, input.ReplyBy);
            if (written.IsFailure)
            {
                return written.Error;
            }

            var discarded = new List<string>();
            if (input.Suppliers is { } wanted)
            {
                var before = Summary(context);
                var refusal = Apply(context, wanted, discarded);
                if (refusal is not null)
                {
                    return refusal;
                }

                var after = Summary(context);
                if (!before.SequenceEqual(after))
                {
                    rfq.RecordRelatedChange($"Changed the enquiries of RFQ '{rfq.Number}'", new { suppliers = before }, new { suppliers = after });
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            foreach (var name in discarded)
            {
                await store.DeleteAsync(name, CancellationToken.None);
            }

            return planner.Plan(await planner.LoadAsync(rfq, cancellationToken));
        });

    /// <summary>The suppliers asked and how many lines each, by code: what the log says about the enquiries, never a name or an address.</summary>
    private static List<string> Summary(EnquiryContext context) =>
    [
        .. context.Enquiries
            .Select(enquiry => (Code: context.Suppliers.TryGetValue(enquiry.SupplierId, out var supplier) ? supplier.Code : enquiry.SupplierId.ToString(System.Globalization.CultureInfo.InvariantCulture), Lines: context.LineIdsOf(enquiry).Count()))
            .OrderBy(entry => entry.Code, StringComparer.OrdinalIgnoreCase)
            .Select(entry => $"{entry.Code}: {entry.Lines} line{(entry.Lines == 1 ? string.Empty : "s")}"),
    ];

    private Error? Apply(EnquiryContext context, IReadOnlyList<EnquirySupplierInput> wanted, List<string> discarded)
    {
        var rfq = context.Rfq;
        var candidates = EnquiryPlanner.Candidates(context);
        var kept = new HashSet<long>();

        foreach (var entry in wanted)
        {
            var supplierId = entry.SupplierId!.Value;
            var lineIds = (entry.LineIds ?? []).Distinct().ToHashSet();
            if (lineIds.Count == 0)
            {
                continue;
            }

            if (!context.Suppliers.TryGetValue(supplierId, out var supplier))
            {
                return EnquiryErrors.SupplierNotOffered(supplierId);
            }

            var existing = context.Enquiries.FirstOrDefault(candidate => candidate.SupplierId == supplierId);
            var offered = candidates.GetValueOrDefault(supplierId)?.Select(line => line.Id).ToHashSet() ?? [];
            var saved = existing is null ? [] : context.LineIdsOf(existing).ToHashSet();
            if (existing is null && (offered.Count == 0 || !supplier.IsActive))
            {
                return EnquiryErrors.SupplierNotOffered(supplierId);
            }

            // Only lines the supplier supplies (or was already saved for) can be asked of it: a person can leave lines out, not put others in.
            if (lineIds.Any(id => !offered.Contains(id) && !saved.Contains(id)))
            {
                return EnquiryErrors.LineNotSupplied(supplier.Code);
            }

            if (entry.Subject is { } own && !(OrgText.Clean(own) ?? string.Empty).Contains(rfq.Number, StringComparison.OrdinalIgnoreCase))
            {
                return EnquiryErrors.SubjectLacksNumber(rfq.Number);
            }

            if (existing is { IsLocked: true })
            {
                // What has gone, or is going, stays as it is: the same list of lines and the same words are no change; anything else is refused.
                if (!lineIds.SetEquals(saved) || (OrgText.Clean(entry.Subject) ?? existing.Subject) != existing.Subject || (entry.Body?.ReplaceLineEndings("\n").Trim() ?? existing.Body) != existing.Body)
                {
                    return RfqEnquiryErrors.Locked;
                }

                kept.Add(existing.Id);
                continue;
            }

            if (existing is null)
            {
                existing = RfqEnquiry.Create(rfq, supplierId);
                db.RfqEnquiries.Add(existing);
                context.Enquiries.Add(existing);
            }

            kept.Add(existing.Id);
            var text = existing.SetText(entry.Subject, entry.Body);
            if (text.IsFailure)
            {
                return text.Error;
            }

            foreach (var row in context.EnquiryLines.Where(line => line.EnquiryId == existing.Id && !lineIds.Contains(line.RfqLineId)).ToList())
            {
                db.RfqEnquiryLines.Remove(row);
                context.EnquiryLines.Remove(row);
            }

            foreach (var lineId in lineIds.Where(id => !saved.Contains(id)).OrderBy(id => id))
            {
                var row = RfqEnquiryLine.Create(existing, lineId);
                db.RfqEnquiryLines.Add(row);
                context.EnquiryLines.Add(row);
            }
        }

        // A supplier that is left out is not asked, unless its enquiry has gone: that stays.
        foreach (var gone in context.Enquiries.Where(enquiry => !kept.Contains(enquiry.Id) && !enquiry.IsLocked).ToList())
        {
            foreach (var row in context.EnquiryLines.Where(line => line.EnquiryId == gone.Id).ToList())
            {
                db.RfqEnquiryLines.Remove(row);
                context.EnquiryLines.Remove(row);
            }

            foreach (var file in context.EnquiryFiles.Where(candidate => candidate.EnquiryId == gone.Id).ToList())
            {
                db.RfqEnquiryFiles.Remove(file);
                discarded.Add(file.StorageName);
            }

            db.RfqEnquiries.Remove(gone);
            context.Enquiries.Remove(gone);
        }

        return null;
    }
}

internal sealed class SaveEnquiryPlanCommandValidator : AbstractValidator<SaveEnquiryPlanCommand>
{
    public SaveEnquiryPlanCommandValidator()
    {
        RuleFor(command => command.Input.Version).NotNull().OverridePropertyName("version").WithMessage("Send the version of the RFQ you are changing.");
        RuleFor(command => command.Input.Subject).MaximumLength(Rfq.MaxEnquirySubject).Must(OneLine).WithMessage("The subject is one line.");
        RuleFor(command => command.Input.Body).MaximumLength(Rfq.MaxEnquiryBody);
        RuleFor(command => command.Input.Suppliers).Must(suppliers => suppliers is null || suppliers.Select(supplier => supplier.SupplierId).Distinct().Count() == suppliers.Count)
            .WithMessage("A supplier can be listed once.");
        RuleForEach(command => command.Input.Suppliers).ChildRules(supplier =>
        {
            supplier.RuleFor(item => item.SupplierId).NotNull().GreaterThan(0).WithMessage("Name the supplier.");
            supplier.RuleFor(item => item.Subject).MaximumLength(Rfq.MaxEnquirySubject).Must(OneLine).WithMessage("The subject is one line.");
            supplier.RuleFor(item => item.Body).MaximumLength(Rfq.MaxEnquiryBody);
        });
    }

    private static bool OneLine(string? value) => value is null || value.IndexOfAny(['\r', '\n']) < 0;
}

/// <summary>Which mailbox enquiries leave from, and whether anything can be sent from it now. That it cannot be found out is an answer too: the Suppliers tab still shows everything else.</summary>
internal sealed class GetEnquirySenderHandler(IMailboxGateway mailbox) : IHandler<GetEnquirySenderQuery, EnquirySender>
{
    public async Task<Result<EnquirySender>> HandleAsync(GetEnquirySenderQuery query, CancellationToken cancellationToken)
    {
        var described = await mailbox.DescribeAsync(cancellationToken);
        return described.IsFailure
            ? new EnquirySender(null, null, false, described.Error.Message)
            : new EnquirySender(described.Value.Address, described.Value.Name, described.Value.CanSend, described.Value.SendProblem?.Message);
    }
}

/// <summary>
/// Sends one supplier's enquiry from the organization's mailbox. It is judged first (the RFQ is approved, the supplier can be asked and has an address, the subject holds the RFQ's number, the customer is not
/// named unless the person has said so), the sheets are made and kept, and the enquiry is marked as on its way; then, with no database work open, the mail is sent; and last what came of it is kept. The
/// subject ends with a short reference, by which the reply is found (docs/adr/0066). If the answer is lost on the way, asking again is safe: the mail service has the request id and sends nothing twice.
/// </summary>
internal sealed class SendEnquiryHandler(
    IAdministrationDb db,
    EnquiryPlanner planner,
    IEnquirySheetWriter writer,
    IPrivateFileStore store,
    IMailGateway mail,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<SendEnquiryCommand, RfqEnquiryPlan>
{
    private sealed record Prepared(OutgoingMail Mail, string SupplierCode, string Subject);

    public async Task<Result<RfqEnquiryPlan>> HandleAsync(SendEnquiryCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        var prepared = await Attempts.OfAsync<Prepared>(db, () => PrepareAsync(command, me, cancellationToken));
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        // Nothing of the database is open while the mail service is asked. From here on it is finished whether or not the person stays to see it: the mail is on its way.
        var sent = await mail.SendAsync(prepared.Value.Mail, CancellationToken.None);

        // What came of it is kept even if the person has gone away: the mail either left or it did not.
        var recorded = await Attempts.OfAsync<RfqEnquiryPlan>(db, async () =>
        {
            var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == command.RfqId, CancellationToken.None);
            var enquiry = rfq is null ? null : await db.RfqEnquiries.FirstOrDefaultAsync(candidate => candidate.Id == command.EnquiryId && candidate.RfqId == rfq.Id, CancellationToken.None);
            if (rfq is null || enquiry is null)
            {
                return EnquiryErrors.NotFound;
            }

            if (sent.IsSuccess)
            {
                var by = FinancialSupport.ChangeBy(me, time);
                enquiry.MarkSent(by, prepared.Value.Subject, prepared.Value.Mail.Body);
                await KeepOnQuotationAsync(enquiry);
                var noted = rfq.RecordEnquirySent(prepared.Value.SupplierCode, by);
                if (noted.IsFailure)
                {
                    return noted.Error;
                }
            }
            else if (!sent.Error.MayHaveGone())
            {
                enquiry.MarkFailed(sent.Error.Message);
            }

            await db.SaveChangesAsync(CancellationToken.None);
            return planner.Plan(await planner.LoadAsync(rfq, CancellationToken.None));
        });

        return sent.IsFailure ? sent.Error : recorded;
    }

    /// <summary>
    /// A supplier that already has a quotation for the RFQ (somebody put in what it said on the telephone, or this mail came back the first time) gets the mail among that quotation's mails. Any other gets its
    /// quotation when it answers, with this mail as the first.
    /// </summary>
    private async Task KeepOnQuotationAsync(RfqEnquiry enquiry)
    {
        var original = await (
            from quotation in db.SupplierQuotations
            join revision in db.SupplierQuotationRevisions on quotation.Id equals revision.QuotationId
            where quotation.RfqId == enquiry.RfqId && quotation.SupplierId == enquiry.SupplierId && revision.Number == SupplierQuotationRevision.Original
            select revision).AsNoTracking().FirstOrDefaultAsync(CancellationToken.None);
        if (original is not null && SupplierQuotationMaker.SentMailOf(original, enquiry) is { } mail)
        {
            db.SupplierQuotationMails.Add(mail);
        }
    }

    private async Task<Result<Prepared>> PrepareAsync(SendEnquiryCommand command, SecuritySnapshot me, CancellationToken cancellationToken)
    {
        var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == command.RfqId, cancellationToken);
        if (rfq is null)
        {
            return RfqErrorsOf.NotFound;
        }

        if (!rfq.IsOpenForEnquiries)
        {
            return RfqErrors.NotOpenForEnquiries(rfq.Number, rfq.Status);
        }

        var enquiry = await db.RfqEnquiries.FirstOrDefaultAsync(candidate => candidate.Id == command.EnquiryId && candidate.RfqId == rfq.Id, cancellationToken);
        if (enquiry is null)
        {
            return EnquiryErrors.NotFound;
        }

        if (enquiry.IsDone)
        {
            return RfqEnquiryErrors.AlreadySent;
        }

        if (enquiry.Status == RfqEnquiryStatus.Sending && enquiry.ModifiedAt is { } touched && time.GetUtcNow() - touched < RevisionSending.OnItsWay)
        {
            return EnquiryErrors.BeingSent;
        }

        var context = await planner.LoadAsync(rfq, cancellationToken);
        var lineIds = context.LineIdsOf(enquiry).ToHashSet();
        var included = context.Lines.Where(line => lineIds.Contains(line.Id)).ToList();
        if (included.Count == 0)
        {
            return EnquiryErrors.NotFound;
        }

        if (!context.Suppliers.TryGetValue(enquiry.SupplierId, out var supplier) || !supplier.IsActive)
        {
            return EnquiryErrors.SupplierUnavailable;
        }

        if (supplier.Recipients.Count == 0)
        {
            return EnquiryErrors.NoRecipient;
        }

        var subject = EnquiryPlanner.SubjectOf(context, enquiry);
        var body = EnquiryPlanner.BodyOf(context, enquiry);
        if (!subject.Contains(rfq.Number, StringComparison.OrdinalIgnoreCase))
        {
            return EnquiryErrors.SubjectLacksNumber(rfq.Number);
        }

        var warnings = EnquiryPlanner.Warnings(context, subject, body, included);
        if (warnings.Count > 0 && !command.AcknowledgeWarnings)
        {
            return EnquiryErrors.NeedsAcknowledgement(supplier.Code, warnings.Count);
        }

        var sheet = await planner.SheetAsync(context, supplier, lineIds, cancellationToken);
        var xlsx = writer.Xlsx(sheet);
        var pdf = writer.Pdf(sheet);

        // The files are kept exactly as they are sent. What an earlier try kept is replaced.
        var replaced = context.EnquiryFiles.Where(file => file.EnquiryId == enquiry.Id).ToList();
        db.RfqEnquiryFiles.RemoveRange(replaced);
        var stored = new List<string>();
        try
        {
            foreach (var (name, type, content) in new[]
            {
                (EnquiryPlanner.FileName(rfq.Number, supplier.Code, "xlsx"), EnquiryContentTypes.Xlsx, xlsx),
                (EnquiryPlanner.FileName(rfq.Number, supplier.Code, "pdf"), EnquiryContentTypes.Pdf, pdf),
            })
            {
                var saved = await store.SaveAsync(content, cancellationToken);
                if (saved.IsFailure)
                {
                    throw new IOException("The sheet could not be kept.");
                }

                stored.Add(saved.Value);
                db.RfqEnquiryFiles.Add(RfqEnquiryFile.Create(enquiry, name, type, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), saved.Value));
            }

            var begun = enquiry.BeginSend();
            if (begun.IsFailure)
            {
                throw new InvalidOperationException(begun.Error.Message);
            }

            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            foreach (var name in stored)
            {
                await store.DeleteAsync(name, CancellationToken.None);
            }

            throw;
        }

        foreach (var file in replaced)
        {
            await store.DeleteAsync(file.StorageName, CancellationToken.None);
        }

        var attachments = new List<OutgoingAttachment>
        {
            new(EnquiryPlanner.FileName(rfq.Number, supplier.Code, "xlsx"), EnquiryContentTypes.Xlsx, xlsx),
            new(EnquiryPlanner.FileName(rfq.Number, supplier.Code, "pdf"), EnquiryContentTypes.Pdf, pdf),
        };
        var outgoing = new OutgoingMail(
            me.UserId,
            enquiry.RequestId,
            supplier.Recipients[0],
            [.. supplier.Recipients.Skip(1).Take(MailLimits.MaxRecipients - 1)],
            MailReferences.Append(subject, enquiry.Id, SupplierQuotationRevision.Original),
            body,
            attachments);
        return new Prepared(outgoing, supplier.Code, subject);
    }
}

/// <summary>
/// One supplier's sheet, as a download. Once the enquiry has been sent it is the very file that was sent; before, it is made from what the enquiry says now, so the person can look at what would go.
/// </summary>
internal sealed class GetEnquirySheetHandler(IAdministrationDb db, EnquiryPlanner planner, IEnquirySheetWriter writer, IPrivateFileStore store) : IHandler<GetEnquirySheetQuery, RecordFileContent>
{
    public async Task<Result<RecordFileContent>> HandleAsync(GetEnquirySheetQuery query, CancellationToken cancellationToken)
    {
        var format = query.Format?.Trim().ToLowerInvariant();
        if (format is not ("xlsx" or "pdf"))
        {
            return EnquiryErrors.UnknownFormat;
        }

        var rfq = await db.Rfqs.FirstOrDefaultAsync(candidate => candidate.Id == query.RfqId, cancellationToken);
        if (rfq is null)
        {
            return RfqErrorsOf.NotFound;
        }

        var enquiry = await db.RfqEnquiries.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == query.EnquiryId && candidate.RfqId == rfq.Id, cancellationToken);
        if (enquiry is null)
        {
            return EnquiryErrors.NotFound;
        }

        var type = format == "xlsx" ? EnquiryContentTypes.Xlsx : EnquiryContentTypes.Pdf;
        var kept = await db.RfqEnquiryFiles.AsNoTracking().Where(file => file.EnquiryId == enquiry.Id && file.ContentType == type).OrderByDescending(file => file.Id).FirstOrDefaultAsync(cancellationToken);
        if (kept is not null && enquiry.IsLocked)
        {
            var opened = await store.OpenReadAsync(kept.StorageName, cancellationToken);
            if (opened.IsSuccess)
            {
                return new RecordFileContent(kept.FileName, kept.ContentType, opened.Value);
            }
        }

        var context = await planner.LoadAsync(rfq, cancellationToken);
        if (!context.Suppliers.TryGetValue(enquiry.SupplierId, out var supplier))
        {
            return EnquiryErrors.SupplierUnavailable;
        }

        var sheet = await planner.SheetAsync(context, supplier, [.. context.LineIdsOf(enquiry)], cancellationToken);
        var bytes = format == "xlsx" ? writer.Xlsx(sheet) : writer.Pdf(sheet);
        return new RecordFileContent(EnquiryPlanner.FileName(rfq.Number, supplier.Code, format), type, new MemoryStream(bytes, writable: false));
    }
}
