using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>One file that goes with an email.</summary>
public sealed record OutgoingAttachment(string FileName, string ContentType, byte[] Content);

/// <summary>
/// One email to be sent as a person. <paramref name="RequestId"/> makes asking twice harmless: the mail service remembers it, and never sends the same request twice.
/// What it says and who it goes to are the supplier's and the person's business: they never reach a log through the record being written as text.
/// </summary>
public sealed record OutgoingMail(
    long SenderUserId,
    string RequestId,
    string To,
    IReadOnlyList<string> Cc,
    string Subject,
    string Body,
    IReadOnlyList<OutgoingAttachment> Attachments)
{
    public override string ToString() => $"{nameof(OutgoingMail)} {RequestId}";
}

/// <summary>
/// Sends an email as a person, with the mail account that person set up (it is Identity's). A failure to send is a failed result, never an exception: its words are the mail service's own,
/// with every address taken out. A request that was already accepted is a success, so that sending again after not hearing back is safe.
/// </summary>
public interface IMailGateway
{
    Task<Result<Unit>> SendAsync(OutgoingMail mail, CancellationToken cancellationToken);
}
