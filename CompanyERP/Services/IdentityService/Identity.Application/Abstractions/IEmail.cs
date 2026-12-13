namespace CompanyERP.Identity.Application.Abstractions;

/// <summary>A file that goes with an email.</summary>
public sealed record EmailAttachment(string FileName, string ContentType, byte[] Content)
{
    // The bytes never reach a log through the record being written as text.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("FileName = ").Append(FileName).Append(", Size = ").Append(Content.Length);
        return true;
    }
}

/// <summary>
/// A plain-text email to one person, and, for what a person sends themselves, a copy to others and files that go with it. Who it is from is not part of it: that is the route it is
/// delivered by (<see cref="MailRoute"/>).
/// </summary>
public sealed record EmailMessage(string To, string Subject, string Body)
{
    /// <summary>Further recipients, seen by all.</summary>
    public IReadOnlyList<string> Cc { get; init; } = [];

    public IReadOnlyList<EmailAttachment> Attachments { get; init; } = [];

    // The body can hold a link that signs somebody in: it must never reach a log through the record being written as text.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Subject = ").Append(Subject);
        return true;
    }
}

/// <summary>
/// Takes an email to be sent shortly and returns at once. A request never waits for the mail server, so how long it takes says nothing about whether
/// anything was sent.
/// </summary>
public interface IEmailSender
{
    void Send(EmailMessage message);
}

/// <summary>Actually delivers one email.</summary>
public interface IEmailTransport
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
