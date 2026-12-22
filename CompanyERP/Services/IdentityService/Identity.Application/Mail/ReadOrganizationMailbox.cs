using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.SharedKernel.Results;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Identity.Application.Mail;

/// <summary>
/// What has come to the organization's mailbox, and gone from it, since a moment (docs/adr/0066), for the service that keeps what suppliers answer. Each mail is opened here and judged here
/// (<see cref="MailboxJudge"/>): one that has nothing to do with an RFQ is not handed on. Nothing in the mailbox is changed.
/// </summary>
public sealed record ReadOrganizationMailboxQuery(ReadMailboxRequest Request) : IQuery<ReadMailboxResponse>
{
    public override string ToString() => nameof(ReadOrganizationMailboxQuery);
}

internal sealed partial class ReadOrganizationMailboxHandler(
    IIdentityDb db,
    IMailSecretProtector protector,
    IServerMailSettings server,
    IMailboxReader reader,
    TimeProvider time,
    ILogger<ReadOrganizationMailboxHandler> logger)
    : IHandler<ReadOrganizationMailboxQuery, ReadMailboxResponse>
{
    /// <summary>The one who asks is waiting. When the mail service is slow, no further mail is begun after this: what has been read is handed on, and the rest is asked for again.</summary>
    internal static readonly TimeSpan Enough = TimeSpan.FromSeconds(35);

    public async Task<Result<ReadMailboxResponse>> HandleAsync(ReadOrganizationMailboxQuery query, CancellationToken cancellationToken)
    {
        var route = await MailboxRules.ReadableAsync(db, protector, server, cancellationToken);
        if (route.IsFailure)
        {
            return route.Error;
        }

        var address = route.Value.SenderAddress;
        var skip = (query.Request.Skip ?? []).Take(MailboxLimits.MaxSkip).ToHashSet(StringComparer.Ordinal);
        var started = time.GetTimestamp();

        try
        {
            var mailbox = await reader.OpenAsync(route.Value, cancellationToken);
            var found = await mailbox.ListAsync(query.Request.Since, skip.Contains, Math.Clamp(query.Request.Max, 1, MailboxLimits.MaxAtOnce), cancellationToken);

            var messages = new List<MailboxMessage>();
            var unreadable = new List<UnreadableMail>();
            var lookedAt = new List<MailboxEntry>();
            foreach (var entry in found.Entries)
            {
                if (lookedAt.Count > 0 && time.GetElapsedTime(started) > Enough)
                {
                    break;
                }

                try
                {
                    // A mail that has gone since it was listed was looked at too: there is nothing more to learn about it.
                    if (await mailbox.ReadAsync(entry, cancellationToken) is { } item && MailboxJudge.Judge(item, address) is { } message)
                    {
                        messages.Add(message);
                    }
                }
                catch (MailboxReadException exception) when (exception.IsGeneral && lookedAt.Count > 0)
                {
                    // What has been read is handed on. The rest is asked for again, and what is wrong is said then if it still is.
                    break;
                }
                catch (Exception exception) when (exception is not (OperationCanceledException or MailboxReadException { IsGeneral: true }))
                {
                    // The list was read, so the mailbox is there, and it is this mail that cannot be opened, or that we stumble over. Anybody can write one like that: it holds up none of the others.
                    LogUnreadable(logger, exception.GetType().Name, exception is MailboxReadException said ? MailText.WithoutAddresses(said.Message) : "It could not be judged.");
                    unreadable.Add(new UnreadableMail(entry.MessageId, entry.At, entry.IsSent));
                }

                lookedAt.Add(entry);
            }

            return new ReadMailboxResponse(
                address,
                messages,
                [.. lookedAt.Select(entry => entry.MessageId)],
                unreadable,
                lookedAt.Count == 0 ? null : lookedAt[^1].At,
                found.HasMore || lookedAt.Count < found.Entries.Count);
        }
        catch (MailboxReadException exception)
        {
            return MailboxErrors.ReadFailed(exception);
        }
    }

    // Which mail it is, what it says and who wrote it never reach the log.
    [LoggerMessage(Level = LogLevel.Warning, Message = "A mail of the organization's mailbox could not be opened ({ExceptionType}). {Reason}")]
    private static partial void LogUnreadable(ILogger logger, string exceptionType, string reason);
}

/// <summary>The bytes of one file of one mail of the organization's mailbox.</summary>
public sealed record ReadOrganizationAttachmentQuery(MailboxAttachmentRequest Request) : IQuery<MailboxFile>
{
    public override string ToString() => nameof(ReadOrganizationAttachmentQuery);
}

/// <summary>The bytes of a file, as they came.</summary>
public sealed record MailboxFile(byte[] Content)
{
    public override string ToString() => nameof(MailboxFile);
}

internal sealed class ReadOrganizationAttachmentHandler(IIdentityDb db, IMailSecretProtector protector, IServerMailSettings server, IMailboxReader reader)
    : IHandler<ReadOrganizationAttachmentQuery, MailboxFile>
{
    public async Task<Result<MailboxFile>> HandleAsync(ReadOrganizationAttachmentQuery query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query.Request.MessageId) || string.IsNullOrWhiteSpace(query.Request.AttachmentId))
        {
            return MailboxErrors.Gone;
        }

        var route = await MailboxRules.ReadableAsync(db, protector, server, cancellationToken);
        if (route.IsFailure)
        {
            return route.Error;
        }

        try
        {
            var mailbox = await reader.OpenAsync(route.Value, cancellationToken);
            var content = await mailbox.ReadAttachmentAsync(query.Request.MessageId, query.Request.AttachmentId, MailboxLimits.MaxAttachmentBytes, cancellationToken);
            return content is null ? MailboxErrors.Gone : new MailboxFile(content);
        }
        catch (MailboxReadException exception)
        {
            return MailboxErrors.ReadFailed(exception);
        }
    }
}
