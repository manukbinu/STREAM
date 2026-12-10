using CompanyERP.Audit.Application.Abstractions;
using CompanyERP.Audit.Application.Ingestion;
using CompanyERP.Audit.Application.Querying;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Audit.Application.Sources;

/// <summary>
/// A source service says how many events it still has to deliver (<c>POST /internal/v1/source-status</c>). The latest report of each service is kept, and the time
/// it was <em>received</em> by this service's clock is what silence is judged by.
/// </summary>
public sealed record ReportSourceStatusCommand(SourceStatusReport Report) : ICommand<Unit>;

internal sealed class ReportSourceStatusValidator : AbstractValidator<ReportSourceStatusCommand>
{
    /// <summary>More than any outbox will ever hold; a larger number is a mistake, and would not fit the column's meaning.</summary>
    private const long MaxCount = 1_000_000_000;

    public ReportSourceStatusValidator()
    {
        RuleFor(command => command.Report).NotNull();
        When(command => command.Report is not null, () =>
        {
            RuleFor(command => command.Report.Service).NotEmpty().Must(service => KnownSources.Names.Contains(service)).WithMessage("Unknown source service.");
            RuleFor(command => command.Report.Pending).InclusiveBetween(0, (int)MaxCount).WithMessage("pending must be zero or more.");
            RuleFor(command => command.Report.Parked).InclusiveBetween(0, (int)MaxCount).WithMessage("parked must be zero or more.");
            RuleFor(command => command.Report.OldestPendingSeconds).InclusiveBetween(0, MaxCount).WithMessage("oldestPendingSeconds must be zero or more.");
        });
    }
}

internal sealed class ReportSourceStatusHandler(ISourceStatusStore store) : IHandler<ReportSourceStatusCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ReportSourceStatusCommand command, CancellationToken cancellationToken)
    {
        var report = command.Report;
        await store.UpsertAsync(new NewSourceStatus(report.Service, report.Pending, report.Parked, report.OldestPendingSeconds, report.LastDeliveredAt), cancellationToken);
        return Unit.Value;
    }
}

/// <summary>The latest report of every source service, and whether it says the source is behind (see <see cref="SourceStatusRules"/>).</summary>
public sealed record ListSourcesQuery : IQuery<IReadOnlyList<SourceView>>;

internal sealed class ListSourcesHandler(IAuditDb db, TimeProvider time) : IHandler<ListSourcesQuery, IReadOnlyList<SourceView>>
{
    public async Task<Result<IReadOnlyList<SourceView>>> HandleAsync(ListSourcesQuery query, CancellationToken cancellationToken)
    {
        var statuses = await db.SourceStatuses.AsNoTracking().OrderBy(status => status.Service).ToListAsync(cancellationToken);
        var now = time.GetUtcNow();

        var views = new List<SourceView>(statuses.Count);
        foreach (var status in statuses)
        {
            // A handful of services, each asked of an index that ends in the time: the newest event of one service.
            var service = status.Service;
            var lastEventAt = await db.ActivityLogs.AsNoTracking()
                .Where(log => log.SourceService == service)
                .MaxAsync(log => (DateTimeOffset?)log.ActivityDateTime, cancellationToken);

            views.Add(new SourceView(
                status.Service,
                status.Pending,
                status.Parked,
                status.OldestPendingSeconds,
                lastEventAt,
                status.ReportedAt,
                SourceStatusRules.IsBehind(status.Parked, status.OldestPendingSeconds, hasEvents: lastEventAt is not null, silentFor: now - status.ReportedAt)));
        }

        return views;
    }
}
