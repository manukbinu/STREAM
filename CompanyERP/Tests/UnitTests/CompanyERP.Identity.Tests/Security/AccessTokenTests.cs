using System.Security.Cryptography;
using CompanyERP.Contracts;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CompanyERP.Identity.Tests.Security;

public sealed class AccessTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private readonly JsonWebTokenHandler _handler = new();

    private static TokenValidationParameters Parameters(JwtKeyRing ring, DateTimeOffset? now = null) => new()
    {
        ValidIssuer = ring.Issuer,
        ValidAudience = ring.Audience,
        ValidTypes = [AccessTokenIssuer.TokenType],
        ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
        IssuerSigningKeys = TestKeys.VerificationKeys(ring),
        ClockSkew = TimeSpan.Zero,
        LifetimeValidator = (notBefore, expires, _, _) => notBefore <= (now ?? Now).UtcDateTime && expires > (now ?? Now).UtcDateTime,
    };

    [Fact]
    public async Task A_token_carries_the_user_and_the_session_and_validates_against_the_published_key()
    {
        using var ring = TestKeys.Ring(TestKeys.NewPem());
        var issued = new AccessTokenIssuer(ring, new AuthSettings()).Issue(userId: 42, sessionId: 7, Now);

        var result = await _handler.ValidateTokenAsync(issued.Token, Parameters(ring));

        result.IsValid.ShouldBeTrue(result.Exception?.Message);
        result.Claims[JwtDefaults.SubjectClaim].ShouldBe("42");
        result.Claims[JwtDefaults.SessionClaim].ShouldBe("7");
        issued.ExpiresAt.ShouldBe(Now.AddMinutes(10));
    }

    [Fact]
    public void A_key_ring_loaded_after_another_one_with_the_same_key_was_disposed_still_signs()
    {
        // The token library keeps what it signs with in a cache that belongs to the whole process, under the key's id. A ring that disposes
        // its key must not leave something behind for the next ring that loads the same key (a host restarted inside one process, a test
        // host), or that one would sign with a key that no longer exists.
        var pem = TestKeys.NewPem();

        using (var first = TestKeys.Ring(pem))
        {
            new AccessTokenIssuer(first, new AuthSettings()).Issue(1, 1, Now).Token.ShouldNotBeNullOrEmpty();
        }

        using var second = TestKeys.Ring(pem);

        new AccessTokenIssuer(second, new AuthSettings()).Issue(1, 1, Now).Token.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task A_token_holds_no_permissions_and_no_company()
    {
        using var ring = TestKeys.Ring(TestKeys.NewPem());
        var issued = new AccessTokenIssuer(ring, new AuthSettings()).Issue(42, 7, Now);

        var claims = (await _handler.ValidateTokenAsync(issued.Token, Parameters(ring))).Claims.Keys;

        claims.Order().ShouldBe(new[] { "aud", "exp", "iat", "iss", "jti", "nbf", "sid", "sub" });
    }

    [Fact]
    public async Task The_header_names_the_key_and_the_type()
    {
        using var ring = TestKeys.Ring(TestKeys.NewPem());
        var token = new JsonWebToken(new AccessTokenIssuer(ring, new AuthSettings()).Issue(1, 1, Now).Token);

        token.Alg.ShouldBe("ES256");
        token.Typ.ShouldBe("at+jwt");
        token.Kid.ShouldBe(ring.PublicKeys[0].Kid);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_token_is_rejected_from_the_moment_it_expires()
    {
        using var ring = TestKeys.Ring(TestKeys.NewPem());
        var token = new AccessTokenIssuer(ring, new AuthSettings()).Issue(1, 1, Now).Token;

        (await _handler.ValidateTokenAsync(token, Parameters(ring, Now.AddMinutes(9).AddSeconds(59)))).IsValid.ShouldBeTrue();
        (await _handler.ValidateTokenAsync(token, Parameters(ring, Now.AddMinutes(10)))).IsValid.ShouldBeFalse();
        (await _handler.ValidateTokenAsync(token, Parameters(ring, Now.AddSeconds(-1)))).IsValid.ShouldBeFalse("not valid before it was issued");
    }

    [Fact]
    public async Task A_tampered_token_is_rejected()
    {
        using var ring = TestKeys.Ring(TestKeys.NewPem());
        var token = new AccessTokenIssuer(ring, new AuthSettings()).Issue(1, 1, Now).Token;
        var parts = token.Split('.');
        var forgedPayload = Base64UrlEncoder.Encode(System.Text.Encoding.UTF8.GetBytes(
            Base64UrlEncoder.Decode(parts[1]).Replace("\"sub\":\"1\"", "\"sub\":\"2\"", StringComparison.Ordinal)));

        var result = await _handler.ValidateTokenAsync($"{parts[0]}.{forgedPayload}.{parts[2]}", Parameters(ring));

        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task A_token_signed_by_someone_else_is_rejected_even_with_the_right_issuer_and_audience()
    {
        using var ours = TestKeys.Ring(TestKeys.NewPem());
        using var attacker = TestKeys.Ring(TestKeys.NewPem());
        var forged = new AccessTokenIssuer(attacker, new AuthSettings()).Issue(1, 1, Now).Token;

        (await _handler.ValidateTokenAsync(forged, Parameters(ours))).IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task A_token_for_another_audience_or_issuer_is_rejected()
    {
        var pem = TestKeys.NewPem();
        using var ring = TestKeys.Ring(pem);
        using var other = new JwtKeyRing(Options.Create(new JwtSigningOptions
        {
            Issuer = "someone-else",
            Audience = "another-api",
            SigningKeys = [new SigningKeyOptions { PrivateKeyPem = pem }],
        }));
        var token = new AccessTokenIssuer(other, new AuthSettings()).Issue(1, 1, Now).Token;

        (await _handler.ValidateTokenAsync(token, Parameters(ring))).IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task A_different_kind_of_jwt_is_not_accepted_as_an_access_token()
    {
        using var ring = TestKeys.Ring(TestKeys.NewPem());
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = ring.Issuer,
            Audience = ring.Audience,
            Expires = Now.AddMinutes(5).UtcDateTime,
            NotBefore = Now.UtcDateTime,
            TokenType = "JWT",
            SigningCredentials = ring.SigningCredentials,
            Claims = new Dictionary<string, object> { ["sub"] = "1", ["sid"] = "1" },
        };

        (await _handler.ValidateTokenAsync(_handler.CreateToken(descriptor), Parameters(ring))).IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task A_symmetric_key_cannot_stand_in_for_the_asymmetric_one()
    {
        using var ring = TestKeys.Ring(TestKeys.NewPem());
        var hmacKey = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(64)) { KeyId = ring.PublicKeys[0].Kid };
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = ring.Issuer,
            Audience = ring.Audience,
            Expires = Now.AddMinutes(5).UtcDateTime,
            NotBefore = Now.UtcDateTime,
            TokenType = AccessTokenIssuer.TokenType,
            SigningCredentials = new SigningCredentials(hmacKey, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object> { ["sub"] = "1", ["sid"] = "1" },
        };

        (await _handler.ValidateTokenAsync(_handler.CreateToken(descriptor), Parameters(ring))).IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task After_a_rotation_tokens_from_the_old_key_stay_valid_until_they_expire()
    {
        var oldPem = TestKeys.NewPem();
        var newPem = TestKeys.NewPem();
        using var before = TestKeys.Ring(oldPem);
        using var after = TestKeys.Ring(newPem, oldPem);

        var oldToken = new AccessTokenIssuer(before, new AuthSettings()).Issue(1, 1, Now).Token;
        var newToken = new AccessTokenIssuer(after, new AuthSettings()).Issue(1, 1, Now).Token;

        after.PublicKeys.Count.ShouldBe(2);
        after.PublicKeys[0].Kid.ShouldNotBe(after.PublicKeys[1].Kid);
        new JsonWebToken(newToken).Kid.ShouldBe(after.PublicKeys[0].Kid, "the first key signs");
        (await _handler.ValidateTokenAsync(oldToken, Parameters(after))).IsValid.ShouldBeTrue();
        (await _handler.ValidateTokenAsync(newToken, Parameters(after))).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void The_published_keys_contain_no_private_part()
    {
        using var ring = TestKeys.Ring(TestKeys.NewPem());

        var json = System.Text.Json.JsonSerializer.Serialize(ring.PublicKeys);

        json.ShouldNotContain("\"D\"");
        ring.PublicKeys.ShouldAllBe(key => key.Kty == "EC" && key.Crv == "P-256" && key.Use == "sig" && key.Alg == "ES256");
    }

    [Fact]
    public void A_key_keeps_the_same_id_however_often_it_is_loaded()
    {
        var pem = TestKeys.NewPem();
        using var first = TestKeys.Ring(pem);
        using var second = TestKeys.Ring(pem);

        first.PublicKeys[0].Kid.ShouldBe(second.PublicKeys[0].Kid);
    }

    [Fact]
    public void Without_a_key_the_ring_refuses_to_start_and_says_how_to_fix_it()
    {
        var exception = Should.Throw<InvalidOperationException>(() => TestKeys.Ring());

        exception.Message.ShouldContain("Jwt:SigningKeys:0:PrivateKeyPem");
    }

    [Fact]
    public void Text_that_is_not_a_key_is_refused_without_echoing_it()
    {
        var exception = Should.Throw<InvalidOperationException>(() => TestKeys.Ring("-----BEGIN NONSENSE-----"));

        exception.Message.ShouldNotContain("NONSENSE");
    }

    [Fact]
    public void A_key_on_another_curve_is_refused()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);

        var exception = Should.Throw<InvalidOperationException>(() => TestKeys.Ring(p384.ExportECPrivateKeyPem()));

        exception.Message.ShouldContain("P-256");
    }
}
