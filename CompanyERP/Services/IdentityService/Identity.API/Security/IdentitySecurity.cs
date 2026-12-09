using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Security;
using Microsoft.IdentityModel.Tokens;

namespace CompanyERP.Identity.API.Security;

/// <summary>Identity checks access tokens against its own public keys: no network call, and it keeps working when every other service is down.</summary>
internal sealed class IdentityVerificationKeys(IJwksProvider keys) : ITokenVerificationKeys
{
    public IReadOnlyCollection<SecurityKey> Keys { get; } =
        [.. keys.PublicKeys.Select(key => (SecurityKey)new JsonWebKey { Kty = key.Kty, Crv = key.Crv, X = key.X, Y = key.Y, Kid = key.Kid, Use = key.Use, Alg = key.Alg })];
}

/// <summary>Identity computes the snapshots it enforces itself, from its own database, on every request that carries a token.</summary>
internal sealed class LocalSecuritySnapshotSource(IHandler<GetSecuritySnapshotQuery, SecuritySnapshot> handler) : ISecuritySnapshotSource
{
    public async ValueTask<SecuritySnapshot?> GetAsync(long userId, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetSecuritySnapshotQuery(userId), cancellationToken);
        return result.IsSuccess ? result.Value : null;
    }
}
