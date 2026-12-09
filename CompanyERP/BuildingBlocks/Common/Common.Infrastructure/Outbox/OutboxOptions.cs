namespace CompanyERP.Common.Infrastructure.Outbox;

/// <summary>Configuration under <c>Outbox</c>.</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>Whether this process runs the dispatcher. Tests turn it off and drive it by hand.</summary>
    public bool Enabled { get; set; } = true;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Messages delivered per request.</summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>How long a claimed message is reserved. If the process dies mid-delivery, the message is retried after this.</summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Rejections after which a message is parked instead of retried.</summary>
    public int MaxRejections { get; set; } = 5;

    /// <summary>Wait after a rejection, multiplied by the number of rejections so far.</summary>
    public TimeSpan RejectionBackoff { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Longest pause after the destination was unreachable. The pause doubles from 2 seconds up to this.</summary>
    public TimeSpan MaxOutageBackoff { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>The oldest undelivered message may be this old before the health check reports a lag.</summary>
    public TimeSpan LagWarningThreshold { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Delivered messages are physically deleted after this many days.</summary>
    public int RetentionDays { get; set; } = 14;

    public Dictionary<string, OutboxDestinationOptions> Destinations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class OutboxDestinationOptions
{
    public const int MinimumApiKeyLength = 32;

    /// <summary>The destination service's <em>internal</em> address, for example <c>http://localhost:7203</c>.</summary>
    public string? BaseUrl { get; set; }

    public string Path { get; set; } = "/internal/v1/activity-events";

    /// <summary>The key the destination accepts in <c>X-Internal-Api-Key</c>. A secret: user-secrets or an environment variable.</summary>
    public string? ApiKey { get; set; }

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}
