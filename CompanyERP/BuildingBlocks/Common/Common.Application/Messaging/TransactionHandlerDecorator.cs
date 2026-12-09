using CompanyERP.Common.Application.Persistence;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Common.Application.Messaging;

/// <summary>
/// Runs a command in one database transaction. A failed <see cref="Result"/> or an exception rolls everything back; a success
/// commits. If a transaction is already open (a handler calling another), it joins that one instead of nesting.
/// </summary>
internal sealed class TransactionHandlerDecorator<TRequest, TResponse>(
    IHandler<TRequest, TResponse> inner,
    IUnitOfWork unitOfWork)
    : IHandler<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        if (unitOfWork.HasActiveTransaction)
        {
            return await inner.HandleAsync(request, cancellationToken);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var result = await inner.HandleAsync(request, cancellationToken);
        if (result.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }
}
