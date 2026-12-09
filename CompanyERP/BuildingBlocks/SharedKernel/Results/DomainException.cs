namespace CompanyERP.SharedKernel.Results;

/// <summary>
/// Thrown by domain code when an invariant is violated and returning a <see cref="Result"/> is not possible
/// (for example inside an entity constructor). The web layer reports it as HTTP 422 with <see cref="Code"/>.
/// The message is authored by us and is safe to show to a user.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
