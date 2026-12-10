namespace CompanyERP.Identity.Application.Authentication;

/// <summary>
/// How long things last and how much is tolerated, under <c>Auth</c> in configuration. The defaults are the plan's security defaults.
/// </summary>
public sealed class AuthSettings
{
    public const string SectionName = "Auth";

    /// <summary>How long an access token is valid. Short, because a stolen one cannot be recalled except through its session.</summary>
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Without "remember me": how long a session may sit idle (each refresh renews it).</summary>
    public TimeSpan SessionIdleTimeout { get; set; } = TimeSpan.FromHours(8);

    /// <summary>Without "remember me": the most a session can last, however busy.</summary>
    public TimeSpan SessionAbsoluteLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>With "remember me": the sliding window renewed by each refresh.</summary>
    public TimeSpan RememberMeWindow { get; set; } = TimeSpan.FromDays(30);

    /// <summary>With "remember me": the most a session can last, however busy.</summary>
    public TimeSpan RememberMeAbsoluteLifetime { get; set; } = TimeSpan.FromDays(90);

    /// <summary>
    /// A refresh token used a second time within this long of its first use is taken to be the same browser's duplicate request (two tabs,
    /// a retry), not theft. Later than that, it is reuse and ends the whole session.
    /// </summary>
    public TimeSpan RefreshReuseLeeway { get; set; } = TimeSpan.FromSeconds(10);

    public int MaxFailedLogins { get; set; } = 5;

    public TimeSpan LockoutDuration { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>How long an emailed password-reset link works.</summary>
    public TimeSpan PasswordResetLifetime { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>The least time between two reset emails to one person, so nobody's inbox can be flooded.</summary>
    public TimeSpan PasswordResetCooldown { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The address people open the application at, which the links in emails start with. From configuration only, never from a request's headers:
    /// otherwise whoever asks for a link could choose where it points.
    /// </summary>
    public string ApplicationUrl { get; set; } = "https://localhost:7100";

    public int MinimumPasswordLength { get; set; } = 10;

    public int MaximumPasswordLength { get; set; } = 128;

    /// <summary>PBKDF2 iterations for new password hashes. Raised over time; older hashes are upgraded when their owner next signs in.</summary>
    public int PasswordHashIterations { get; set; } = 210_000;

    /// <summary>How long the id of an ended session keeps travelling in security snapshots: while any access token it issued could still be valid.</summary>
    public TimeSpan RevokedSessionMemory => AccessTokenLifetime + TimeSpan.FromMinutes(1);
}
