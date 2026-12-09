using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Common.Application.Messaging;

/// <summary>
/// A command that posts a transaction into the selected financial period. The transaction date is the date the record is posted on, and it must
/// lie inside that period. The property is named <c>TransactionDate</c>, which is also the name of the form field a failure is reported on.
/// </summary>
public interface IPostsToPeriod
{
    DateOnly TransactionDate { get; }
}

/// <summary>
/// Refuses a command that posts to a period, before its handler runs, when the selected period is missing, not available, not open, or does not
/// contain the transaction date. The failure is a <see cref="Result"/> with a stable code and a message a person can act on ("December 2026 is
/// closed ..."). It is the friendly half of the posting checks; the data layer applies the same rules again on every save, which is what makes
/// them impossible to skip. Background work (system scope) names its own period and is left to that backstop.
/// </summary>
internal sealed class PostingGuardHandlerDecorator<TRequest, TResponse>(
    IHandler<TRequest, TResponse> inner,
    IOrgContext org,
    IFinancialPeriodLookup periods)
    : IHandler<TRequest, TResponse>
    where TRequest : IRequest<TResponse>, IPostsToPeriod
{
    public async Task<Result<TResponse>> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        if (org.Kind == OrgScopeKind.System)
        {
            return await inner.HandleAsync(request, cancellationToken);
        }

        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return Result.Failure<TResponse>(Error.Validation(ContextCodes.CompanyRequired, "Select the company you are working in."));
        }

        if (org.FinancialPeriodId is not { } periodId)
        {
            return Result.Failure<TResponse>(PeriodRules.Required());
        }

        var period = await periods.FindAsync(periodId, cancellationToken);
        var failure = PeriodRules.CheckStatus(period, companyId) ?? PeriodRules.CheckDate(period!, request.TransactionDate);

        return failure is null
            ? await inner.HandleAsync(request, cancellationToken)
            : Result.Failure<TResponse>(failure);
    }
}
