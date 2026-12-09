namespace CompanyERP.SharedKernel.Results;

/// <summary>Category of a failure. The web layer maps it to an HTTP status code in one place.</summary>
public enum ErrorType
{
    /// <summary>Unexpected or generic failure (HTTP 500).</summary>
    Failure = 0,

    /// <summary>The input is invalid (HTTP 400). Usually carries per-field messages.</summary>
    Validation = 1,

    /// <summary>The requested record does not exist or is not visible to the caller (HTTP 404).</summary>
    NotFound = 2,

    /// <summary>The request conflicts with current state, for example a duplicate or a stale edit (HTTP 409).</summary>
    Conflict = 3,

    /// <summary>The caller is not authenticated (HTTP 401).</summary>
    Unauthorized = 4,

    /// <summary>The caller is authenticated but not allowed (HTTP 403).</summary>
    Forbidden = 5,

    /// <summary>A business rule forbids the operation (HTTP 422).</summary>
    BusinessRule = 6,
}
