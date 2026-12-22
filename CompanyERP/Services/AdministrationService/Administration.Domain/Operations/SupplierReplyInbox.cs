using System.Security.Cryptography;
using System.Text;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// Where the reading of the suppliers' replies stands: one row for the whole organization, because it has one mailbox (docs/adr/0066). It holds up to when the mailbox has been read, what is wrong when it
/// cannot be, and who is reading it now. It is bookkeeping of a background job and belongs to no company, so nothing of it is written to the activity log.
/// </summary>
[NotAudited]
public sealed class SupplierReplyInbox : AuditableEntity
{
    /// <summary>The one row there is.</summary>
    public const string OnlyKey = "organization";

    public const int MaxKey = 20;
    public const int MaxAddress = 320;
    public const int MaxProblemCode = 60;
    public const int MaxProblemMessage = 300;

    /// <summary>The most mails that are remembered as counted: many more than can be looked at a second time.</summary>
    public const int MaxCounted = 100;

    private SupplierReplyInbox()
    {
    }

    /// <summary>Always <see cref="OnlyKey"/>: what makes the row the only one.</summary>
    public string Key { get; private set; } = OnlyKey;

    /// <summary>The mailbox that was read last. When the organization changes it, reading starts afresh from that moment.</summary>
    public string? Address { get; private set; }

    /// <summary>Everything received up to here has been read. The next reading starts a little before it, and passes over what it already kept.</summary>
    public DateTimeOffset? ReadUpTo { get; private set; }

    /// <summary>When the mailbox was last read without trouble.</summary>
    public DateTimeOffset? LastReadAt { get; private set; }

    /// <summary>What is wrong, as a stable code; null while nothing is.</summary>
    public string? ProblemCode { get; private set; }

    /// <summary>What is wrong, in words that hold no address.</summary>
    public string? ProblemMessage { get; private set; }

    public DateTimeOffset? ProblemSince { get; private set; }

    /// <summary>When people were told of this problem. They are told once for each.</summary>
    public DateTimeOffset? ToldAt { get; private set; }

    /// <summary>Until when somebody is reading. A reading that was cut off lets go by itself.</summary>
    public DateTimeOffset? LeaseUntil { get; private set; }

    /// <summary>
    /// How many mails could not be filed, since somebody last looked: they name an RFQ, and it could not be said which; or they could not be opened, or filing them failed, again and again.
    /// </summary>
    public int UnfiledCount { get; private set; }

    /// <summary>When the latest of them came.</summary>
    public DateTimeOffset? LastUnfiledAt { get; private set; }

    /// <summary>
    /// The mails that were counted last, each by a mark made from its message id, which says nothing about it. Each reading starts a little before the last one ended, and a process that starts anew remembers
    /// nothing: a mail that is looked at again is not counted again.
    /// </summary>
    public string[] CountedMails { get; private set; } = [];

    public static SupplierReplyInbox Create() => new();

    /// <summary>Whether nobody is reading the mailbox now.</summary>
    public bool CanBeClaimed(DateTimeOffset now) => LeaseUntil is null || LeaseUntil <= now;

    public void Claim(DateTimeOffset until) => LeaseUntil = until;

    public void Release() => LeaseUntil = null;

    /// <summary>
    /// The reading is of this mailbox. The first time, or when it is another mailbox than before, it starts from now: what lies in the mailbox from before was never waited for.
    /// </summary>
    /// <returns>The moment to read from.</returns>
    public DateTimeOffset StartReading(string address, DateTimeOffset now)
    {
        var name = OrgText.CleanRequired(address);
        name = name.Length <= MaxAddress ? name : name[..MaxAddress];
        if (ReadUpTo is not { } from || from > now || !string.Equals(Address, name, StringComparison.OrdinalIgnoreCase))
        {
            Address = name;
            ReadUpTo = from = now;
        }

        return from;
    }

    /// <summary>
    /// Everything up to this moment has been read and filed. A mail can carry a time that has not come yet; the reading never goes ahead of the clock with it, because what comes until then would not be looked
    /// for.
    /// </summary>
    public void Advance(DateTimeOffset readUpTo, DateTimeOffset now)
    {
        var reached = readUpTo < now ? readUpTo : now;
        if (ReadUpTo is null || reached > ReadUpTo)
        {
            ReadUpTo = reached;
        }
    }

    public void Succeed(DateTimeOffset now)
    {
        LastReadAt = now;
        ProblemCode = null;
        ProblemMessage = null;
        ProblemSince = null;
        ToldAt = null;
        LeaseUntil = null;
    }

    /// <summary>The mailbox could not be read. The moment it began is kept over the readings that fail after it, whatever they say.</summary>
    public void Fail(string code, string message, DateTimeOffset now)
    {
        ProblemCode = Cut(code, MaxProblemCode);
        ProblemMessage = Cut(message, MaxProblemMessage);
        ProblemSince ??= now;
        LeaseUntil = null;
    }

    /// <summary>Whether it is time to tell people that the mailbox cannot be read: it has been so for this long, and they have not been told.</summary>
    public bool ShouldTell(DateTimeOffset now, TimeSpan after) => ToldAt is null && ProblemSince is { } since && now - since >= after;

    public void Told(DateTimeOffset now) => ToldAt = now;

    /// <summary>A mail could not be filed, and somebody has to look for it in the mailbox. It counts once, however often it is looked at, and whichever came before it.</summary>
    /// <returns>Whether it was counted.</returns>
    public bool CountUnfiled(string messageId, DateTimeOffset at)
    {
        var mark = MarkOf(messageId);
        if (CountedMails.Contains(mark, StringComparer.Ordinal))
        {
            return false;
        }

        CountedMails = [.. CountedMails.TakeLast(MaxCounted - 1), mark];
        UnfiledCount++;
        LastUnfiledAt = LastUnfiledAt is { } last && last > at ? last : at;
        return true;
    }

    /// <summary>Somebody has looked in the mailbox: the counting starts afresh. Which mails were counted is kept, so that none of them is counted again.</summary>
    public void ForgetUnfiled() => UnfiledCount = 0;

    private static string MarkOf(string messageId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(messageId)))[..32];

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..max];
}
