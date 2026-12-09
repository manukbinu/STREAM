namespace CompanyERP.Common.Web.Errors;

/// <summary>Names of the extension members added to every RFC 9457 problem response.</summary>
public static class ErpProblemKeys
{
    /// <summary>Stable machine-readable code, for example <c>company.not_found</c>. The Angular app switches on this.</summary>
    public const string Code = "code";

    /// <summary>Id that ties the response to the server-side log entries for the request.</summary>
    public const string CorrelationId = "correlationId";
}
