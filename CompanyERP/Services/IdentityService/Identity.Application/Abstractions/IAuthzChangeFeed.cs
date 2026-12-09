using CompanyERP.Contracts.Security;

namespace CompanyERP.Identity.Application.Abstractions;

/// <summary>
/// The record of "something that affects someone's permissions changed", written in the same transaction as the change. Other services follow it
/// to drop what they have cached. Implemented against PostgreSQL's own transaction snapshot, so a change can never be skipped by a reader.
/// </summary>
public interface IAuthzChangeFeed
{
    /// <summary>Everything that settled since <paramref name="after"/>, and the cursor to continue from. Without a cursor, only the current one.</summary>
    Task<AuthzChanges> ReadAsync(long? after, CancellationToken cancellationToken);

    /// <summary>
    /// A number that changes whenever anything affecting this user's snapshot changes: the newest change that concerns them, directly, through a
    /// role they hold, or because the catalog changed. Zero if nothing has been recorded.
    /// </summary>
    Task<long> VersionAsync(long userId, IReadOnlyCollection<long> roleIds, CancellationToken cancellationToken);
}
