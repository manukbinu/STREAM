using CompanyERP.Contracts;
using Microsoft.IdentityModel.Tokens;

namespace CompanyERP.Common.Web.Security;

/// <summary>What every service checks about an access token, under <c>Jwt</c>. Issuer and audience must be the same everywhere; the defaults are.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = JwtDefaults.Issuer;

    public string Audience { get; set; } = JwtDefaults.Audience;

    /// <summary>How far the clocks of two machines may differ before a token that has just expired (or is just about to start) is refused.</summary>
    public int ClockSkewSeconds { get; set; } = 30;
}

/// <summary>
/// How a service reaches Identity, under <c>Identity</c>: the internal address and key, how long a cached snapshot is trusted, and how
/// often the change feed is polled. Not used by Identity itself, which knows its own answers.
/// </summary>
public sealed class IdentityClientOptions
{
    public const string SectionName = "Identity";

    /// <summary>Identity's internal (loopback) address.</summary>
    public string BaseUrl { get; set; } = "http://localhost:7201";

    /// <summary>The key Identity's internal endpoints accept. A secret: user-secrets or an environment variable.</summary>
    public string? InternalApiKey { get; set; }

    /// <summary>The longest a cached snapshot is used without being fetched again. The change feed makes this a safety net, not the mechanism.</summary>
    public TimeSpan SnapshotTtl { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan ChangePollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>If Identity cannot be reached for this long, the service stops trusting what it has cached and refuses requests, rather than allow on stale permissions.</summary>
    public TimeSpan FailClosedAfter { get; set; } = TimeSpan.FromMinutes(3);

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(5);
}

/// <summary>
/// The keys that verify access tokens when the service holds them itself. Only Identity does: it registers this, and its tokens are checked
/// against its own keys with no network call. Every other service leaves it unregistered and reads the keys from Identity's published key set.
/// </summary>
public interface ITokenVerificationKeys
{
    IReadOnlyCollection<SecurityKey> Keys { get; }
}
