using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Identity.Domain.Mail;

/// <summary>Where a send is: on its way, accepted by the mail service, or refused.</summary>
public static class MailDispatchStatuses
{
    public const string Sending = "sending";
    public const string Sent = "sent";
    public const string Failed = "failed";
}

/// <summary>
/// The memory that keeps a repeated request from sending an email twice: one row for each request id of each sender. It holds no address, no subject and no text, only that the request
/// came and how it ended. A request that failed may be made again (it is the same row, tried once more); one that was accepted never is; one that is on its way is not started a second time,
/// unless it has been on its way for so long that the server that was sending it must have died, in which case it is tried again rather than lost.
/// Operational data, not audited.
/// </summary>
[NotAudited]
public sealed class MailDispatch : AuditableEntity
{
    /// <summary>How long a send may be "on its way" before it is taken to have been lost.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(5);

    private MailDispatch()
    {
    }

    public long SenderUserId { get; private set; }

    /// <summary>The caller's id for the request. With the sender, unique.</summary>
    public string RequestId { get; private set; } = string.Empty;

    public string Status { get; private set; } = MailDispatchStatuses.Sending;

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>How many times it has been tried.</summary>
    public int Attempts { get; private set; }

    /// <summary>Why the last try failed, in words that hold no address.</summary>
    public string? FailureReason { get; private set; }

    public static MailDispatch Start(long senderUserId, string requestId, DateTimeOffset now) => new()
    {
        SenderUserId = senderUserId,
        RequestId = requestId,
        Status = MailDispatchStatuses.Sending,
        StartedAt = now,
        Attempts = 1,
    };

    public bool IsSent => Status == MailDispatchStatuses.Sent;

    /// <summary>On its way, and not for so long that it must have been lost.</summary>
    public bool IsInProgress(DateTimeOffset now) => Status == MailDispatchStatuses.Sending && now - StartedAt <= StaleAfter;

    /// <summary>Tries again: only a send that failed, or one that was lost.</summary>
    public void Restart(DateTimeOffset now)
    {
        Status = MailDispatchStatuses.Sending;
        StartedAt = now;
        FinishedAt = null;
        FailureReason = null;
        Attempts++;
    }

    public void MarkSent(DateTimeOffset now)
    {
        Status = MailDispatchStatuses.Sent;
        FinishedAt = now;
        FailureReason = null;
    }

    public void MarkFailed(string reason, DateTimeOffset now)
    {
        Status = MailDispatchStatuses.Failed;
        FinishedAt = now;
        FailureReason = reason.Length > MaxReason ? reason[..MaxReason] : reason;
    }

    public const int MaxReason = 300;
}
