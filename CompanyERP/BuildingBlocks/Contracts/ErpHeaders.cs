namespace CompanyERP.Contracts;

/// <summary>Custom HTTP header names shared by the gateway, the services and (by documentation) the Angular app.</summary>
public static class ErpHeaders
{
    /// <summary>Travels with a request across every service and appears in every log line and error response.</summary>
    public const string CorrelationId = "X-Correlation-Id";

    /// <summary>The company the user is currently working in. Validated against the user's scope on every request.</summary>
    public const string CompanyId = "X-Company-Id";

    /// <summary>The branch the user is currently working in. Validated against the user's scope on every request.</summary>
    public const string BranchId = "X-Branch-Id";

    /// <summary>
    /// The financial period new transactions are posted to. The year is found from it, so the working context is these three values. Validated
    /// against the company's periods on every request.
    /// </summary>
    public const string FinancialPeriodId = "X-Financial-Period-Id";

    /// <summary>Version of the caller's permission snapshot; the client re-fetches permissions when it changes.</summary>
    public const string AuthzVersion = "X-Authz-Version";

    /// <summary>
    /// Sent by the Angular app on the requests that use the refresh cookie (sign-in, refresh, sign-out). A browser cannot add a custom header to
    /// a cross-site request without the server's permission, so its presence proves the request came from the application itself.
    /// </summary>
    public const string Client = "X-Erp-Client";

    /// <summary>The value of <see cref="Client"/> that the web application sends.</summary>
    public const string ClientWeb = "web";

    /// <summary>Service-to-service credential for internal endpoints.</summary>
    public const string InternalApiKey = "X-Internal-Api-Key";
}
