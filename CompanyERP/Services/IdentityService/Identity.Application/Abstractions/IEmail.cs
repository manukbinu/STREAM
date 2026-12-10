namespace CompanyERP.Identity.Application.Abstractions;

/// <summary>A plain-text email to one person.</summary>
public sealed record EmailMessage(string To, string Subject, string Body)
{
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
