using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Mail;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal static class RevisionSending
{
    /// <summary>How long a mail that is on its way keeps another try waiting: what the mail service is given to answer, and more.</summary>
    public static readonly TimeSpan OnItsWay = TimeSpan.FromMinutes(2);

    /// <summary>Whether somebody has only just asked for this revision to be sent, and the answer is still out.</summary>
    public static bool IsOnItsWay(SupplierQuotationRevision revision, DateTimeOffset now) =>
        revision.Sending == SupplierQuotationSending.Sending && revision.ModifiedAt is { } touched && now - touched < OnItsWay;

    /// <summary>
    /// What the mails of this quotation are known by: the enquiry that went to the supplier, so that everything it is sent for one RFQ has the same number in its reference; or the quotation itself, for a
    /// supplier that no enquiry went to. An enquiry that has not gone can still be taken away, and then its number would lead nowhere.
    /// </summary>
    public static long ReferenceOf(QuotationContext context) => context.Enquiry is { IsLocked: true } enquiry ? enquiry.Id : context.Quotation.Id;
}

/// <summary>
/// Sends one revision to its supplier from the organization's mailbox, as <see cref="SendEnquiryHandler"/> sends the first enquiry: judged first, with its sheets made and kept and the revision marked as on
/// its way; then the mail, with nothing of the database open; and last what came of it. The subject ends with the reference of the supplier's quotation and the number of the revision, so that the answer
/// is put with the right version whatever address it comes from. Asking twice sends once.
/// </summary>
internal sealed class SendQuotationRevisionHandler(
    IAdministrationDb db,
    QuotationLoader loader,
    QuotationSheets sheets,
    EnquiryPlanner planner,
    IEnquirySheetWriter writer,
    IPrivateFileStore store,
    IMailGateway mail,
    SupplierQuotationDetails details,
    ICallerSecurity caller,
    TimeProvider time) : IHandler<SendQuotationRevisionCommand, SupplierQuotationDetail>
{
    private sealed record Prepared(OutgoingMail Mail, string SupplierCode, string RfqNumber);

    public async Task<Result<SupplierQuotationDetail>> HandleAsync(SendQuotationRevisionCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } me)
        {
            return CommonErrors.NotSignedIn;
        }

        // Sending to suppliers is its own right, whichever window it is done from.
        if (!caller.Allows(PermissionCodes.Operations.Activity.Rfqs.Rfq.Send))
        {
            return QuotationErrorsOf.MayNotSend;
        }

        var prepared = await Attempts.OfAsync<Prepared>(db, () => PrepareAsync(command, me, cancellationToken));
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        // Nothing of the database is open while the mail service is asked. From here on it is finished whether or not the person stays to see it: the mail is on its way.
        var outgoing = prepared.Value.Mail;
        var sent = await mail.SendAsync(outgoing, CancellationToken.None);

        // What came of it is kept even if the person has gone away: the mail either left or it did not.
        var recorded = await Attempts.OfAsync<SupplierQuotationDetail>(db, async () =>
        {
            var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, CancellationToken.None);
            var revision = quotation is null
                ? null
                : await db.SupplierQuotationRevisions.FirstOrDefaultAsync(candidate => candidate.QuotationId == quotation.Id && candidate.Number == command.Number, CancellationToken.None);
            if (quotation is null || revision is null)
            {
                return QuotationErrorsOf.NotFound;
            }

            if (sent.IsSuccess)
            {
                var by = FinancialSupport.ChangeBy(me, time);
                revision.MarkSent(by);
                quotation.RecordRevisionSent(revision.Number, prepared.Value.SupplierCode, prepared.Value.RfqNumber);
                db.SupplierQuotationMails.Add(SupplierQuotationMail.Create(
                    revision,
                    new QuotationMailContent(SupplierMailDirection.Sent, MessageId: null, by.At, by.ByName, SenderAddress: null, outgoing.Subject, outgoing.Body)));
            }
            else if (!sent.Error.MayHaveGone())
            {
                revision.MarkFailed(sent.Error.Message);
            }

            await db.SaveChangesAsync(CancellationToken.None);
            return await details.OfAsync(quotation, CancellationToken.None);
        });

        return sent.IsFailure ? sent.Error : recorded;
    }

    private async Task<Result<Prepared>> PrepareAsync(SendQuotationRevisionCommand command, SecuritySnapshot me, CancellationToken cancellationToken)
    {
        var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (quotation is null)
        {
            return QuotationErrorsOf.NotFound;
        }

        if (quotation.SupplierId is not { } supplierId)
        {
            return SupplierQuotationErrors.SupplierNotChosen(quotation.Number);
        }

        if (command.Number == SupplierQuotationRevision.Original)
        {
            return QuotationErrorsOf.OriginalIsSentFromRfq;
        }

        var context = await loader.LoadAsync(quotation, track: true, cancellationToken);
        if (context.Version(command.Number) is not { } revision)
        {
            return QuotationErrorsOf.VersionNotFound;
        }

        if (revision.Number != quotation.LatestRevision)
        {
            return QuotationErrorsOf.NotTheLatest;
        }

        if (!revision.CanBeSent)
        {
            return SupplierRevisionErrors.NotToBeSent(revision.Number, revision.Sending);
        }

        if (RevisionSending.IsOnItsWay(revision, time.GetUtcNow()))
        {
            return QuotationErrorsOf.BeingSent;
        }

        if ((await planner.SuppliersAsync([supplierId], cancellationToken)).GetValueOrDefault(supplierId) is not { IsActive: true } supplier)
        {
            return QuotationErrorsOf.SupplierSwitchedOff;
        }

        if (supplier.Recipients.Count == 0)
        {
            return QuotationErrorsOf.NoRecipient;
        }

        var rfq = context.Rfq;
        var subject = revision.Subject ?? string.Empty;
        if (!subject.Contains(rfq.Number, StringComparison.OrdinalIgnoreCase))
        {
            return QuotationErrorsOf.SubjectLacksNumber(rfq.Number);
        }

        var asked = context.AskedOf(revision);
        var screen = await RevisionScreen.ForAsync(db, planner, rfq, [.. asked.Select(line => line.RfqLineId).OfType<long>()], cancellationToken);
        var warnings = screen.WarningsOf(revision.Asked(), asked);
        if (warnings.Count > 0 && !command.AcknowledgeWarnings)
        {
            return QuotationErrorsOf.NeedsAcknowledgement(supplier.Code, warnings.Count);
        }

        var sheet = await sheets.SheetAsync(context, revision, cancellationToken);
        var attachments = new List<OutgoingAttachment>
        {
            new(QuotationSheets.FileName(rfq.Number, supplier.Code, revision.Number, "xlsx"), EnquiryContentTypes.Xlsx, writer.Xlsx(sheet)),
            new(QuotationSheets.FileName(rfq.Number, supplier.Code, revision.Number, "pdf"), EnquiryContentTypes.Pdf, writer.Pdf(sheet)),
        };

        // The files are kept exactly as they are sent. What an earlier try kept is replaced.
        var replaced = context.Files.FindAll(file => file.RevisionId == revision.Id && file.Kind == SupplierQuotationFileKind.Sheet);
        db.SupplierQuotationFiles.RemoveRange(replaced);
        var stored = new List<string>();
        try
        {
            foreach (var file in attachments)
            {
                var saved = await store.SaveAsync(file.Content, cancellationToken);
                if (saved.IsFailure)
                {
                    throw new IOException("The sheet could not be kept.");
                }

                stored.Add(saved.Value);
                db.SupplierQuotationFiles.Add(
                    SupplierQuotationFile.SheetOf(revision, file.FileName, file.ContentType, file.Content.Length, Convert.ToHexStringLower(SHA256.HashData(file.Content)), saved.Value));
            }

            var begun = revision.BeginSend();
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

        var outgoing = new OutgoingMail(
            me.UserId,
            revision.RequestId,
            supplier.Recipients[0],
            [.. supplier.Recipients.Skip(1).Take(MailLimits.MaxRecipients - 1)],
            MailReferences.Append(subject, RevisionSending.ReferenceOf(context), revision.Number),
            revision.Body ?? string.Empty,
            attachments);
        return new Prepared(outgoing, supplier.Code, rfq.Number);
    }
}
