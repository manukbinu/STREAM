using System.Diagnostics.CodeAnalysis;

namespace CompanyERP.SharedKernel.Results;

/// <summary>
/// Outcome of an operation that returns no data. Expected failures travel as values, not exceptions;
/// exceptions are reserved for bugs and infrastructure faults.
/// </summary>
public class Result
{
    protected Result(bool isSuccess, Error error)
    {
        if (isSuccess == (error != Error.None))
        {
            throw new ArgumentException("A successful result cannot carry an error, and a failed result must carry one.", nameof(error));
        }

        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    /// <summary><see cref="Results.Error.None"/> when the result is successful.</summary>
    public Error Error { get; }

    public static Result Success() => new(true, Error.None);

    public static Result Failure(Error error) => new(false, error);

    public static Result<T> Success<T>(T value) => new(value, true, Error.None);

    public static Result<T> Failure<T>(Error error) => new(default, false, error);
}

/// <summary>Outcome of an operation that returns <typeparamref name="T"/> on success.</summary>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, bool isSuccess, Error error)
        : base(isSuccess, error)
    {
        _value = value;
    }

    /// <summary>The value. Throws when the result is a failure: check <see cref="Result.IsSuccess"/> first.</summary>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("The value of a failed result cannot be accessed.");

    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates", Justification = "Result.Success<T> is the named alternate.")]
    public static implicit operator Result<T>(T value) => Success(value);

    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates", Justification = "Result.Failure<T> is the named alternate.")]
    public static implicit operator Result<T>(Error error) => Failure<T>(error);
}
