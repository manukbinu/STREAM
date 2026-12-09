namespace CompanyERP.SharedKernel.Requests;

/// <summary>
/// Facts about the current HTTP request that activity records carry: where it came from and how to find its log lines.
/// Empty for background work. The web layer supplies the real implementation; the client address is the one resolved after the
/// trusted-proxy check, never a raw header.
/// </summary>
public interface IRequestInfo
{
    string? IpAddress { get; }

    string? UserAgent { get; }

    string? RequestId { get; }

    string? CorrelationId { get; }
}
