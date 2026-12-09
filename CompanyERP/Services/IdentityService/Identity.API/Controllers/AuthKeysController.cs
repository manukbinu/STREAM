using System.Text.Json.Serialization;
using Asp.Versioning;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Application.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Controllers;

/// <summary>
/// Publishes the public halves of the signing keys: the discovery document and the key set that every other service reads to check the
/// signature of an access token. Internal port and internal API key only; only public keys are ever served.
/// </summary>
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
[Route("internal/v{version:apiVersion}/auth")]
public sealed class AuthKeysController(IJwksProvider keys) : ErpControllerBase
{
    [HttpGet("openid-configuration")]
    public IActionResult OpenIdConfiguration() =>
        Ok(new OpenIdConfigurationDocument(
            Issuer: keys.Issuer,
            JwksUri: $"{Request.Scheme}://{Request.Host}{InternalRoutes.Jwks}",
            SigningAlgorithms: ["ES256"]));

    [HttpGet("jwks")]
    public IActionResult Jwks() =>
        Ok(new JsonWebKeySetDocument([.. keys.PublicKeys.Select(key => new JsonWebKeyDocument(key.Kty, key.Crv, key.X, key.Y, key.Kid, key.Use, key.Alg))]));

    private sealed record OpenIdConfigurationDocument(
        [property: JsonPropertyName("issuer")] string Issuer,
        [property: JsonPropertyName("jwks_uri")] string JwksUri,
        [property: JsonPropertyName("id_token_signing_alg_values_supported")] string[] SigningAlgorithms);

    private sealed record JsonWebKeySetDocument([property: JsonPropertyName("keys")] IReadOnlyList<JsonWebKeyDocument> Keys);

    private sealed record JsonWebKeyDocument(
        [property: JsonPropertyName("kty")] string Kty,
        [property: JsonPropertyName("crv")] string Crv,
        [property: JsonPropertyName("x")] string X,
        [property: JsonPropertyName("y")] string Y,
        [property: JsonPropertyName("kid")] string Kid,
        [property: JsonPropertyName("use")] string Use,
        [property: JsonPropertyName("alg")] string Alg);
}
