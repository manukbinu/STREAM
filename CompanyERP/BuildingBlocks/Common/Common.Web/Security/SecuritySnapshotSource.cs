using CompanyERP.Contracts.Security;

namespace CompanyERP.Common.Web.Security;

/// <summary>Where a service gets a user's security snapshot. Identity computes it itself; every other service asks Identity and caches the answer.</summary>
public interface ISecuritySnapshotSource
{
    /// <returns>The snapshot, or null if there is no such user.</returns>
    /// <exception cref="SecurityUnavailableException">The answer cannot be established now. Callers refuse the request: unknown is not allowed.</exception>
    ValueTask<SecuritySnapshot?> GetAsync(long userId, CancellationToken cancellationToken);
}

/// <summary>Permissions cannot be confirmed right now (Identity is unreachable, or nothing recent is known). Never a reason to allow.</summary>
public sealed class SecurityUnavailableException : Exception
{
    public SecurityUnavailableException()
        : base("The user's permissions cannot be confirmed right now.")
    {
    }

    public SecurityUnavailableException(string message)
        : base(message)
    {
    }

    public SecurityUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
