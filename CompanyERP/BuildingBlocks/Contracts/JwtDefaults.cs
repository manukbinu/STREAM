namespace CompanyERP.Contracts;

/// <summary>
/// The issuer and audience of access tokens. Identity writes them into every token and every service checks them, so they are defined once;
/// configuration (<c>Jwt:Issuer</c>, <c>Jwt:Audience</c>) can override both, identically everywhere.
/// </summary>
public static class JwtDefaults
{
    public const string Issuer = "company-erp";

    public const string Audience = "company-erp-api";

    /// <summary>The claim holding the user's id.</summary>
    public const string SubjectClaim = "sub";

    /// <summary>The claim holding the id of the login session the token belongs to.</summary>
    public const string SessionClaim = "sid";
}
