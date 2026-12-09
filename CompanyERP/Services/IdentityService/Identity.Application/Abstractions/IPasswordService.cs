namespace CompanyERP.Identity.Application.Abstractions;

public enum PasswordCheck
{
    Failed = 0,
    Verified = 1,

    /// <summary>The password is right but its hash was made with weaker parameters than today's: store a new hash.</summary>
    VerifiedRehashNeeded = 2,
}

/// <summary>Hashes and checks passwords. The hash is salted and slow on purpose; nothing else about a password is ever stored.</summary>
public interface IPasswordService
{
    string Hash(string password);

    PasswordCheck Verify(string passwordHash, string password);

    /// <summary>
    /// Spends as long as a real check would. Used when the account does not exist, so the time a login takes does not reveal which names do.
    /// </summary>
    void SimulateVerification(string password);
}
