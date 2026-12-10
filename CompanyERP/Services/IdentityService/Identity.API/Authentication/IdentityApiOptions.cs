namespace CompanyERP.Identity.API.Authentication;

/// <summary>The refresh token's cookie, under <c>Auth:Cookie</c>. HttpOnly and SameSite=Strict always; <c>Secure</c> is on everywhere but a developer's machine.</summary>
public sealed class RefreshCookieOptions
{
    public const string SectionName = "Auth:Cookie";

    public string Name { get; set; } = "erp_refresh";

    /// <summary>Sent only over HTTPS. Switched off in Development because the Angular dev server is plain HTTP and Safari refuses a Secure cookie there.</summary>
    public bool Secure { get; set; } = true;

    /// <summary>The cookie is sent to the authentication endpoints and nowhere else.</summary>
    public string Path { get; set; } = "/api/v1/auth";
}

/// <summary>Who may make the cookie-carrying requests (sign-in, refresh, sign-out), under <c>Auth</c>.</summary>
public sealed class WebClientOptions
{
    public const string SectionName = "Auth";

    /// <summary>The origins the web application is served from. A request from a browser page on any other origin is refused.</summary>
    public string[] AllowedOrigins { get; set; } = ["http://localhost:4200", "https://localhost:7100"];
}

/// <summary>How often one client address may try, under <c>Auth:RateLimits</c>. Wrong passwords are also limited per account, by the lockout.</summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "Auth:RateLimits";

    public RateLimitRule Login { get; set; } = new() { PermitLimit = 10, WindowSeconds = 60 };

    public RateLimitRule Refresh { get; set; } = new() { PermitLimit = 60, WindowSeconds = 60 };

    /// <summary>Asking for a reset link and using one, together.</summary>
    public RateLimitRule PasswordReset { get; set; } = new() { PermitLimit = 10, WindowSeconds = 60 };
}

public sealed class RateLimitRule
{
    public int PermitLimit { get; set; }

    public int WindowSeconds { get; set; }
}
