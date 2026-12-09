# 0018. Access tokens, signing keys and how services verify them

Status: Accepted (2026-12-09). Built in Stage 3. Refines [0006](0006-authorization-model.md).

## Context

Every service must know who is calling without asking Identity on each request, and a service that only verifies tokens must not be able to make one. A permission change, a deactivation or a sign-out must not wait for a token to run out.

## Decision

- **Format.** A JWT signed with ES256 (ECDSA P-256), header type `at+jwt` (RFC 9068). Claims: `sub` (user id), `sid` (session id), `jti`, and the standard `iss`, `aud`, `iat`, `nbf`, `exp`. Nothing else: no name, no company, no permissions.
  Lifetime ten minutes; two machines' clocks may differ by thirty seconds. The browser keeps it in memory only.
- **Verification is strict.** A service accepts ES256 only, type `at+jwt` only, our issuer and audience only, and always a signature. An HMAC token keyed with the public key, an unsigned token, a token signed by a stranger who claims the real key id, and a token of another type or audience are all
  refused; `ForgedTokenTests` makes each one and proves it.
- **One signer.** Only Identity holds private keys (`Jwt:SigningKeys:N:PrivateKeyPem`, secrets). The first key signs; any others are retired keys that stay published so tokens they signed live out their ten minutes. A key's id is the RFC 7638 thumbprint of its public half, so ids are never
  configured and cannot clash. Rotating means putting a new key in front and, a token lifetime later, dropping the oldest; each rotation is a restart (no live reload yet).
- **Publication.** Identity serves an OpenID configuration and a JWKS on its internal port (`/internal/v1/auth/openid-configuration`, `/internal/v1/auth/jwks`), behind the internal API key; the gateway has no route to them. Every other service uses the standard JwtBearer metadata mechanism, pointed at Identity
  through the one named HTTP client (`identity-internal`) that also fetches snapshots and the change feed and adds the key. Identity verifies against its own public keys, so signing in works while every other service is down.
- **After the signature, the session.** Once signature and lifetime are right, the service loads the user's security snapshot ([0021](0021-propagating-permission-changes.md)) and refuses the token if the account is inactive or the session has ended. Every refusal has its own stable `code`:
  `auth.token_expired` tells the client to refresh, `auth.invalid_token` to sign in again, `auth.session_revoked` and `auth.account_inactive` that the session is over.

## Consequences

A stolen access token is good for at most ten minutes, and for less once its session ends. Token lifetime is the only thing a revoked session waits for in a service that has lost touch with Identity, and that case fails closed anyway (0021).

The token library caches the objects it signs with, process-wide, under the key id. A key ring that owns and disposes its key must therefore not use that cache, or a second ring loaded with the same key (a host restarted inside one process; a test host) is handed a signer pointing at a disposed key. The integration
tests found this; the ring now gives its key a crypto factory of its own, with a regression test in `AccessTokenTests`.

`scripts/db/setup-local.sh` makes a development key. Production needs one in the secret store, and a plan for rotating it.
