using CompanyERP.SharedKernel.Results;
using FluentValidation;
using FluentValidation.Results;

namespace CompanyERP.Common.Application.Messaging;

/// <summary>Runs every FluentValidation validator for the request before the handler. Failures become a validation <see cref="Error"/>.</summary>
internal sealed class ValidationHandlerDecorator<TRequest, TResponse>(
    IHandler<TRequest, TResponse> inner,
    IEnumerable<IValidator<TRequest>> validators)
    : IHandler<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        var failures = new List<ValidationFailure>();
        var context = new ValidationContext<TRequest>(request);

        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(context, cancellationToken);
            failures.AddRange(result.Errors.Where(failure => failure is not null));
        }

        return failures.Count == 0
            ? await inner.HandleAsync(request, cancellationToken)
            : Result.Failure<TResponse>(ValidationErrors.From(failures));
    }
}
