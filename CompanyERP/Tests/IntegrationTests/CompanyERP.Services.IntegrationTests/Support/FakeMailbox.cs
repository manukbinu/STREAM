using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>A mail as a test puts it into the mailbox.</summary>
/// <param name="From">The address it is from; null for a notice of a mail server that names none.</param>
public sealed record IncomingMail(string? From, string Subject, string Text = "Please find our offer attached.")
{
    public string? FromName { get; init; } = "Sales";

    /// <summary>Who it went to; the mailbox alone when a test says nothing.</summary>
    public IReadOnlyList<string> To { get; init; } = [];

    public IReadOnlyList<MailFile> Files { get; init; } = [];

    public IReadOnlyList<MailHeader> Headers { get; init; } = [new("Received", "from mail.example by outlook")];

    public bool IsJunk { get; init; }

    /// <summary>When it was received; now unless a test says otherwise.</summary>
    public DateTimeOffset? At { get; init; }
}

/// <param name="Kind">One of <see cref="MailboxAttachmentKinds"/>.</param>
public sealed record MailFile(string Name, byte[] Content, string? ContentType = null, bool IsInline = false, string Kind = MailboxAttachmentKinds.File);

/// <summary>
/// The organization's Microsoft 365 mailbox as Identity reads it, which is nowhere: a test puts mails into it. It lists them as the real one does (from a moment on, the oldest first, a few at a time), and
/// can be told to refuse, not to open a certain mail, or not to give a certain file.
/// </summary>
public sealed class FakeMailbox : IMailboxReader, IMailboxSession
{
    private readonly Lock _gate = new();
    private readonly List<(MailboxItem Item, Dictionary<string, byte[]> Files)> _mails = [];
    private readonly HashSet<string> _withheld = new(StringComparer.Ordinal);
    private readonly HashSet<string> _spoiled = new(StringComparer.Ordinal);
    private string? _refusal;
    private int _opened;

    /// <summary>How many mails were opened since the last <see cref="Reset"/>.</summary>
    public int Opened => _opened;

    public void Reset()
    {
        lock (_gate)
        {
            _mails.Clear();
            _withheld.Clear();
            _spoiled.Clear();
            _refusal = null;
            _opened = 0;
        }
    }

    /// <summary>From now on the mailbox cannot be read, with these words; null: it can again.</summary>
    public void Refuse(string? words) => _refusal = words;

    /// <summary>Files of this name cannot be fetched, as when the mail service is busy.</summary>
    public void Withhold(string fileName) => _withheld.Add(fileName);

    public void GiveAgain() => _withheld.Clear();

    /// <summary>The mail with this message id cannot be opened, as when the mail service stumbles over it: it is in the list, and only that one fails. Answers the id.</summary>
    public string Spoil(string messageId)
    {
        lock (_gate)
        {
            _spoiled.Add(messageId);
        }

        return messageId;
    }

    /// <summary>A mail that has come. Answers its message id.</summary>
    public string Receive(IncomingMail mail)
    {
        ArgumentNullException.ThrowIfNull(mail);
        return Put(mail, isSent: false, mail.To.Count == 0 ? [MailTestKit.OrganizationAddress] : mail.To);
    }

    /// <summary>A mail that a person wrote from the mailbox by hand.</summary>
    public string SendByHand(string to, string subject, string text, params MailFile[] files) =>
        Put(new IncomingMail(MailTestKit.OrganizationAddress, subject, text) { FromName = MailTestKit.OrganizationName, Files = files, Headers = [] }, isSent: true, [to]);

    /// <summary>The copy of a mail the application sent, as the mail service keeps it among what was sent.</summary>
    public string KeepCopyOf(DeliveredMail mail)
    {
        ArgumentNullException.ThrowIfNull(mail);
        return SendByHand(mail.Message.To, mail.Message.Subject, mail.Message.Body, [.. mail.Message.Attachments.Select(file => new MailFile(file.FileName, file.Content, file.ContentType))]);
    }

    private string Put(IncomingMail mail, bool isSent, IReadOnlyList<string> recipients)
    {
        ArgumentNullException.ThrowIfNull(mail);
        var id = Guid.NewGuid().ToString("N");
        var messageId = $"<{id}@mail.example>";
        var files = mail.Files.Select((file, at) => (Id: $"{id}-{at}", File: file)).ToList();
        var item = new MailboxItem(
            new MailboxEntry(id, messageId, AsKept(mail.At ?? TimeProvider.System.GetUtcNow()), isSent, mail.IsJunk),
            mail.FromName,
            mail.From,
            recipients,
            mail.Subject,
            mail.Text,
            TextIsCut: false,
            mail.Headers,
            [.. files.Select(file => new MailboxItemAttachment(file.Id, file.File.Name, file.File.ContentType, file.File.Content.Length, file.File.IsInline, file.File.Kind))]);
        lock (_gate)
        {
            _mails.Add((item, files.ToDictionary(file => file.Id, file => file.File.Content)));
        }

        return messageId;
    }

    /// <summary>No finer than a database keeps it; the real one tells whole seconds.</summary>
    private static DateTimeOffset AsKept(DateTimeOffset at) => at.AddTicks(-(at.Ticks % TimeSpan.TicksPerMicrosecond));

    public Task<IMailboxSession> OpenAsync(MailRoute route, CancellationToken cancellationToken) =>
        _refusal is { } words ? throw new MailboxReadException(words) : Task.FromResult<IMailboxSession>(this);

    public Task<MailboxListing> ListAsync(DateTimeOffset since, Func<string, bool> skip, int max, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var found = _mails.Select(mail => mail.Item.Entry).Where(entry => entry.At >= since && !skip(entry.MessageId)).OrderBy(entry => entry.At).ToList();
            return Task.FromResult(new MailboxListing([.. found.Take(max)], found.Count > max));
        }
    }

    public Task<MailboxItem?> ReadAsync(MailboxEntry entry, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _opened++;
            return _spoiled.Contains(entry.MessageId)
                ? throw new MailboxReadException("The mail of someone@supplier.example cannot be opened.")
                : Task.FromResult(_mails.Select(mail => mail.Item).FirstOrDefault(item => item.Entry.Id == entry.Id));
        }
    }

    public Task<byte[]?> ReadAttachmentAsync(string messageId, string attachmentId, int limit, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var mail = _mails.Find(candidate => candidate.Item.Entry.Id == messageId);
            if (mail.Item?.Attachments.FirstOrDefault(file => file.Id == attachmentId) is not { Kind: MailboxAttachmentKinds.File } file)
            {
                return Task.FromResult<byte[]?>(null);
            }

            if (_withheld.Contains(file.Name))
            {
                throw new MailboxReadException("The mail service is busy.");
            }

            var content = mail.Files[attachmentId];
            return Task.FromResult(content.Length > limit ? null : content);
        }
    }
}
