namespace CompanyERP.SharedKernel.Results;

/// <summary>
/// Somebody else changed or deleted the record since it was read (an optimistic concurrency check failed). The web layer reports
/// it as HTTP 409 so the client can reload and retry.
/// </summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
