using CompanyERP.Identity.Application.Authentication;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.API.Authentication;

/// <summary>Writes, reads and clears the refresh token's cookie. The token never appears in a response body.</summary>
public sealed class RefreshCookie(IOptions<RefreshCookieOptions> options)
{
    private RefreshCookieOptions Settings => options.Value;

    public string? Read(HttpRequest request) => request.Cookies.TryGetValue(Settings.Name, out var value) && value.Length > 0 ? value : null;

    /// <summary>"Remember me" sessions get a cookie that outlives the browser; the others get a session cookie that goes when the browser closes.</summary>
    public void Write(HttpResponse response, IssuedRefreshToken token) =>
        response.Cookies.Append(Settings.Name, token.Token, Attributes(token.Persistent ? token.ExpiresAt : null));

    public void Clear(HttpResponse response) => response.Cookies.Delete(Settings.Name, Attributes(expires: null));

    private CookieOptions Attributes(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = Settings.Secure,
        SameSite = SameSiteMode.Strict,
        Path = Settings.Path,
        Expires = expires,
        IsEssential = true,
    };
}
