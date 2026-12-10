using CompanyERP.Contracts;

namespace CompanyERP.Audit.Application.Ingestion;

/// <summary>The services that may send events and report on their outbox to this service. Anything else is refused, so a typo or a stranger cannot make up a source.</summary>
internal static class KnownSources
{
    public static IReadOnlySet<string> Names { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        ServiceNames.Gateway, ServiceNames.Identity, ServiceNames.Administration, ServiceNames.Audit,
    };
}
