using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>
/// Sends one email as a person, with the mail account they set up (<see cref="UserMailRoutes"/>), or from the organization's mailbox (docs/adr/0066), for the service that asks on the internal port. The
/// request id is what makes a repeat harmless: an earlier request with the same id that was accepted is answered "already sent" and sends nothing; one that failed is tried again; one that is on its way is
/// not started a second time.
/// </summary>
public sealed record SendMailAsUserCommand(SendMailRequest Request) : IRequest<SendMailResponse>
{
    // The message never reaches a log through the record being written as text.
    public override string ToString() => nameof(SendMailAsUserCommand);
}

internal sealed class SendMailAsUserCommandValidator : AbstractValidator<SendMailAsUserCommand>
{
    private const string RequestIdPattern = "^[A-Za-z0-9._:-]{1,100}$";

    private static readonly string[] AttachmentTypes =
    [
        "application/pdf",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    ];

    public SendMailAsUserCommandValidator()
    {
        RuleFor(command => command.Request.SenderUserId).GreaterThan(0);
        RuleFor(command => command.Request.RequestId).NotEmpty().Matches(RequestIdPattern).WithMessage("The request id is 1 to 100 letters, digits, dots, colons, hyphens or underscores.");

        RuleFor(command => command.Request.To).NotEmpty().WithMessage("Name who the email goes to.").Must(IsAddress).WithMessage("The recipient is not a valid email address.");
        RuleFor(command => command.Request.Cc).Must(cc => cc is null || cc.Count <= MailLimits.MaxRecipients).WithMessage($"At most {MailLimits.MaxRecipients} people can be copied.");
        RuleForEach(command => command.Request.Cc).Must(IsAddress).WithMessage("A person to copy is not a valid email address.");

        RuleFor(command => command.Request.Subject).NotEmpty().WithMessage("Write a subject.").MaximumLength(MailLimits.MaxSubject).Must(OneLine).WithMessage("The subject is one line.");
        RuleFor(command => command.Request.Body).NotEmpty().WithMessage("Write the message.").MaximumLength(MailLimits.MaxBody);

        RuleFor(command => command.Request.Attachments).Must(files => files is null || files.Count <= MailLimits.MaxAttachments).WithMessage($"At most {MailLimits.MaxAttachments} files can go with an email.");
        RuleForEach(command => command.Request.Attachments).ChildRules(file =>
        {
            file.RuleFor(item => item.FileName).NotEmpty().MaximumLength(150).Must(IsPlainFileName).WithMessage("A file name has no folder and no control characters.");
            file.RuleFor(item => item.ContentType).Must(type => AttachmentTypes.Contains(type, StringComparer.OrdinalIgnoreCase)).WithMessage("Only PDF and Excel files can go with an email.");
            file.RuleFor(item => item.ContentBase64).NotEmpty().MaximumLength(MailLimits.MaxAttachmentBytes / 3 * 4 + 8);
        });
    }

    private static bool OneLine(string? value) => value is null || value.IndexOfAny(['\r', '\n']) < 0;

    private static bool IsAddress(string? value) =>
        value is { Length: > 0 and <= 254 } && OneLine(value) && System.Net.Mail.MailAddress.TryCreate(value.Trim(), out var address) && address.Address == value.Trim();

    private static bool IsPlainFileName(string? name) =>
        name is not null && name == Path.GetFileName(name) && !name.Any(char.IsControl) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
}

internal sealed partial class SendMailAsUserHandler(
    IIdentityDb db,
    IMailSecretProtector protector,
    IServerMailSettings server,
    IMailDelivery delivery,
    IActingUserScope acting,
    TimeProvider time,
    ILogger<SendMailAsUserHandler> logger) : IHandler<SendMailAsUserCommand, SendMailResponse>
{
    private static readonly Error InProgress = Error.Conflict(MailErrorCodes.InProgress, "This email is being sent right now. Check again in a moment.");

    public async Task<Result<SendMailResponse>> HandleAsync(SendMailAsUserCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == request.SenderUserId, cancellationToken);
        if (user is null || !user.CanSignIn)
        {
            return request.AsOrganization ? UserMailErrors.NotSignedIn : MailErrors.NoAccount;
        }

        // The rows this writes are the sender's: it is their mail, or the organization's that they send.
        acting.ActAs(user.Id, user.Username);

        var route = request.AsOrganization
            ? await MailRoutes.OrganizationAsync(db, protector, server, cancellationToken)
            : Own(await UserMailRoutes.ResolveAsync(db, protector, server, user.Id, cancellationToken));
        if (route.IsFailure)
        {
            return route.Error;
        }

        // A mail of the organization is remembered as the organization's, so that a second person who tries again what a first one began does not send it twice.
        var keptUnder = request.AsOrganization ? SystemIdentity.SystemUserId : user.Id;

        var attachments = Decode(request.Attachments);
        if (attachments.IsFailure)
        {
            return attachments.Error;
        }

        var dispatch = await db.MailDispatches.FirstOrDefaultAsync(candidate => candidate.SenderUserId == keptUnder && candidate.RequestId == request.RequestId, cancellationToken);
        var now = time.GetUtcNow();
        if (dispatch is not null)
        {
            if (dispatch.IsSent)
            {
                return MailReplies.AlreadySent;
            }

            if (dispatch.IsInProgress(now))
            {
                return InProgress;
            }

            dispatch.Restart(now);
        }
        else
        {
            dispatch = MailDispatch.Start(keptUnder, request.RequestId, now);
            db.MailDispatches.Add(dispatch);
        }

        // Kept before the mail goes, so that a second request for the same mail, however soon, finds it on its way.
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || DbFailures.IsUniqueViolation(exception))
        {
            return InProgress;
        }

        var message = new EmailMessage(request.To.Trim(), request.Subject.Trim(), request.Body)
        {
            Cc = [.. (request.Cc ?? []).Select(address => address.Trim())],
            Attachments = attachments.Value,
        };

        // Whoever asked may go away now: the mail is on its way, and breaking off would leave nobody knowing whether it went. The delivery has a limit of its own.
        try
        {
            await delivery.DeliverAsync(route.Value, message, CancellationToken.None);
        }
        catch (MailDeliveryException exception)
        {
            var reason = MailDeliveryText.Reason(exception);
            await RecordAsync(dispatch, reason);
            return MailErrors.DeliveryFailed(reason);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Not something the mail service said: a fault of ours (a full disk, say). The words say so and carry nothing of the message.
            LogUnexpected(logger, exception.GetType().Name);
            const string Reason = "The message could not be handed to the mail service.";
            await RecordAsync(dispatch, Reason);
            return MailErrors.DeliveryFailed(Reason);
        }

        await RecordAsync(dispatch, null);
        return MailReplies.Sent;
    }

    private static Result<MailRoute> Own(UserMailStatus status) => status.Problem is { } problem ? problem : status.Route!;

    /// <summary>What came of the try, kept even if the caller has gone away: the mail either left or it did not, and the next request must be told which.</summary>
    private async Task RecordAsync(MailDispatch dispatch, string? failure)
    {
        if (failure is null)
        {
            dispatch.MarkSent(time.GetUtcNow());
        }
        else
        {
            dispatch.MarkFailed(failure, time.GetUtcNow());
        }

        try
        {
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Said once, without the message: the mail has gone or has not, which is what is answered, and the row will be taken as lost after a few minutes.
            LogNotRecorded(logger, exception.GetType().Name);
        }
    }

    private static Result<IReadOnlyList<EmailAttachment>> Decode(IReadOnlyList<MailAttachmentPayload>? payloads)
    {
        var files = new List<EmailAttachment>();
        long total = 0;
        foreach (var payload in payloads ?? [])
        {
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(payload.ContentBase64);
            }
            catch (FormatException)
            {
                return Error.Validation("validation_failed", "A file could not be read.", new Dictionary<string, string[]> { ["attachments"] = ["A file could not be read."] });
            }

            total += bytes.Length;
            if (bytes.Length == 0 || total > MailLimits.MaxAttachmentBytes)
            {
                return Error.Validation(
                    "validation_failed",
                    "The files are too big to send in one email.",
                    new Dictionary<string, string[]> { ["attachments"] = ["The files are too big to send in one email."] });
            }

            files.Add(new EmailAttachment(payload.FileName, payload.ContentType, bytes));
        }

        return files;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "An email could not be handed to the mail service ({ExceptionType}).")]
    private static partial void LogUnexpected(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "The outcome of an email send could not be recorded ({ExceptionType}).")]
    private static partial void LogNotRecorded(ILogger logger, string exceptionType);
}
