using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Common.Application.Messaging;

/// <summary>
/// One handler per command or query. Controllers inject <c>IHandler&lt;TRequest, TResponse&gt;</c> directly; validation and
/// logging are applied around it as decorators (see <see cref="HandlerRegistration"/>). There is deliberately no mediator.
/// </summary>
public interface IHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TRequest request, CancellationToken cancellationToken);
}
