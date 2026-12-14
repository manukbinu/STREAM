using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Identity.Domain.Mail;

/// <summary>What a person gives for their own mail. The password arrives already encrypted.</summary>
/// <param name="OwnServer">The person sends through a mail server of their own (<paramref name="Host"/>, <paramref name="Port"/>, <paramref name="UseTls"/>) and not the organization's way (docs/adr/0054).</param>
public sealed record UserMailSettings(string Address, string SenderName, string? Username, string? ProtectedPassword, bool OwnServer = false, string? Host = null, int Port = 587, bool UseTls = true);

/// <summary>What came of a code a person typed to confirm their address.</summary>
public enum MailCodeCheck
{
    Confirmed,
    Wrong,
    Expired,
    NoCode,
    TooManyAttempts,
}

/// <summary>
/// A person's own mail: the address the system sends from when they send something themselves (an enquiry to a supplier), and what it takes to do so. One per person. By default how the system
/// reaches the mail server is the organization's (<see cref="MailConfiguration"/>); this is then only who the person is there: their address and the name beside it, and, where the organization's
/// server wants it, the user name and password of their mailbox. A person may instead name a mail server of their own (<see cref="OwnServer"/>: its name, port and security, and their user name and
/// password there), as the organization does on its Mail Configuration screen; where they send is then no business of the organization's (docs/adr/0054). The password is stored encrypted and
/// never leaves the server.
/// Where the organization sends through Microsoft 365 the system can send as any mailbox of the organization, so the address has to be proved to be the person's own: a code is emailed to it and
/// typed back. Only a hash of the code is kept; it works once, for a short while, and only a few tries. Changing the address ends the proof.
/// Not audited column by column: it holds a secret and a code, and changing it is the person's own business; sending as the person is recorded where it is done (in the RFQ).
/// </summary>
[NotAudited]
public sealed class UserMailAccount : AuditableEntity
{
    public const int CodeDigits = 6;
    public const int MaxCodeAttempts = 5;

    /// <summary>How long a code works.</summary>
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);

    /// <summary>The least time between two codes, so nobody's inbox can be flooded.</summary>
    public static readonly TimeSpan CodeCooldown = TimeSpan.FromMinutes(1);

    private UserMailAccount()
    {
    }

    /// <summary>The person it belongs to. Unique.</summary>
    public long UserId { get; private set; }

    public string Address { get; private set; } = string.Empty;

    /// <summary>The name that stands beside the address in the mail the person sends.</summary>
    public string SenderName { get; private set; } = string.Empty;

    /// <summary>The name the mailbox is signed in with, when it is not the address. Used only where the organization sends through its own mail server.</summary>
    public string? Username { get; private set; }

    [SensitiveData]
    public string? ProtectedPassword { get; private set; }

    /// <summary>The person sends through the mail server named below and not the organization's way.</summary>
    public bool OwnServer { get; private set; }

    /// <summary>The name of the mail server of their own. Kept while <see cref="OwnServer"/> is off, so that turning it on again does not ask for it again.</summary>
    public string? Host { get; private set; }

    public int Port { get; private set; } = 587;

    /// <summary>Whether the connection to the server of their own is made secure (STARTTLS).</summary>
    public bool UseTls { get; private set; } = true;

    /// <summary>When the person proved the address is theirs; null while it is not proved, and again when the address changes.</summary>
    public DateTimeOffset? ConfirmedAt { get; private set; }

    /// <summary>SHA-256 of the code last emailed, bound to the person and the address it was sent to.</summary>
    [SensitiveData]
    public string? CodeHash { get; private set; }

    public DateTimeOffset? CodeSentAt { get; private set; }

    public DateTimeOffset? CodeExpiresAt { get; private set; }

    /// <summary>The wrong codes typed since the last one was sent.</summary>
    public int CodeAttempts { get; private set; }

    public bool IsConfirmed => ConfirmedAt is not null;

    public static UserMailAccount Create(long userId, UserMailSettings settings)
    {
        var account = new UserMailAccount { UserId = userId };
        account.Apply(settings);
        return account;
    }

    /// <summary>Takes what the person gave. A different address is not the one that was proved, so the proof, and any code still waiting for it, go.</summary>
    public void Apply(UserMailSettings settings)
    {
        if (!string.Equals(Address, settings.Address, StringComparison.OrdinalIgnoreCase))
        {
            ConfirmedAt = null;
            ClearCode();
        }

        Address = settings.Address;
        SenderName = settings.SenderName;
        Username = settings.Username;
        ProtectedPassword = settings.ProtectedPassword;
        OwnServer = settings.OwnServer;
        Host = settings.Host;
        Port = settings.Port;
        UseTls = settings.UseTls;
    }

    /// <summary>
    /// Whether the password that is saved would still go to the place the person now names. A saved password belongs to the place it was given for: it is kept only while mail still goes
    /// there, that is the organization's way as before, or the same mail server of their own, with the same security and for the same mailbox. Otherwise it has to be typed again, so that a
    /// saved password can never be sent to a server its owner did not choose just now (a stolen session could otherwise point it at a machine of its own).
    /// </summary>
    public bool KeepsPasswordFor(UserMailSettings next)
    {
        if (OwnServer != next.OwnServer)
        {
            return false;
        }

        return !OwnServer
            || (string.Equals(Host?.Trim(), next.Host?.Trim(), StringComparison.OrdinalIgnoreCase)
                && Port == next.Port
                && UseTls == next.UseTls
                && string.Equals(Username ?? Address, next.Username ?? next.Address, StringComparison.Ordinal));
    }

    /// <summary>What a code is bound to, so that a code sent for one address proves nothing about another.</summary>
    public static string CodeBinding(long userId, string address, string code) => $"{userId}|{address.Trim().ToUpperInvariant()}|{code}";

    public bool MayAskForCode(DateTimeOffset now) => CodeSentAt is null || now - CodeSentAt.Value >= CodeCooldown;

    /// <summary>A new code replaces the one before it.</summary>
    public void IssueCode(string codeHash, DateTimeOffset now)
    {
        CodeHash = codeHash;
        CodeSentAt = now;
        CodeExpiresAt = now + CodeLifetime;
        CodeAttempts = 0;
    }

    /// <summary>Counts the try, and proves the address if the code is the one sent and still good. A wrong code that is the last try also uses the code up.</summary>
    public MailCodeCheck CheckCode(string candidateHash, DateTimeOffset now)
    {
        if (CodeHash is null || CodeExpiresAt is null)
        {
            return MailCodeCheck.NoCode;
        }

        if (CodeExpiresAt <= now)
        {
            ClearCode();
            return MailCodeCheck.Expired;
        }

        if (CodeAttempts >= MaxCodeAttempts)
        {
            ClearCode();
            return MailCodeCheck.TooManyAttempts;
        }

        if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(CodeHash),
                System.Text.Encoding.ASCII.GetBytes(candidateHash)))
        {
            CodeAttempts++;
            if (CodeAttempts >= MaxCodeAttempts)
            {
                ClearCode();
                return MailCodeCheck.TooManyAttempts;
            }

            return MailCodeCheck.Wrong;
        }

        ConfirmedAt = now;
        ClearCode();
        return MailCodeCheck.Confirmed;
    }

    private void ClearCode()
    {
        CodeHash = null;
        CodeExpiresAt = null;
        CodeAttempts = 0;
    }
}
