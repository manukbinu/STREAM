using System.Text.Json;
using CompanyERP.Audit.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;

namespace CompanyERP.Audit.Application.Ingestion;

/// <summary>Stores a batch of activity events sent by another service's outbox.</summary>
public sealed record IngestActivityEventsCommand(ActivityEventBatch Batch) : ICommand<ActivityEventBatchResult>;

public sealed class IngestActivityEventsValidator : AbstractValidator<IngestActivityEventsCommand>
{
    public const int MaxBatchSize = 500;

    public IngestActivityEventsValidator()
    {
        RuleFor(command => command.Batch).NotNull();
        RuleFor(command => command.Batch.Events)
            .NotNull()
            .Must(events => events.Count <= MaxBatchSize)
            .WithMessage($"A batch holds at most {MaxBatchSize} events.")
            .When(command => command.Batch is not null);
    }
}

/// <summary>What a single event must satisfy. A failing event is rejected on its own; the rest of its batch is still stored.</summary>
public sealed class ActivityEventValidator : AbstractValidator<ActivityEvent>
{
    private const int MaxPayloadBytes = 64 * 1024;

    private static readonly HashSet<string> KnownSources = new(StringComparer.Ordinal)
    {
        ServiceNames.Gateway, ServiceNames.Identity, ServiceNames.Administration, ServiceNames.Audit,
    };

    public ActivityEventValidator(TimeProvider timeProvider)
    {
        RuleFor(e => e.EventId).NotEmpty();
        RuleFor(e => e.SourceService).NotEmpty().Must(source => KnownSources.Contains(source)).WithMessage("Unknown source service.");
        RuleFor(e => e.OccurredAt)
            .Must(at => at != default).WithMessage("occurredAt is required.")
            .Must(at => at <= timeProvider.GetUtcNow().AddMinutes(5)).WithMessage("occurredAt is in the future.");
        RuleFor(e => e.FinancialPeriodId).GreaterThan(0).When(e => e.FinancialPeriodId is not null).WithMessage("financialPeriodId must be a positive id.");
        RuleFor(e => e.ActivityType).NotEmpty().MaximumLength(64);
        RuleFor(e => e.ActionDescription).NotEmpty().MaximumLength(1000);
        RuleFor(e => e.Username).MaximumLength(200);
        RuleFor(e => e.ModuleName).MaximumLength(128);
        RuleFor(e => e.SectionName).MaximumLength(128);
        RuleFor(e => e.EntityName).MaximumLength(128);
        RuleFor(e => e.RecordId).MaximumLength(64);
        RuleFor(e => e.IpAddress).MaximumLength(64);
        RuleFor(e => e.BrowserInformation).MaximumLength(512);
        RuleFor(e => e.DeviceInformation).MaximumLength(512);
        RuleFor(e => e.RequestId).MaximumLength(128);
        RuleFor(e => e.CorrelationId).MaximumLength(64);

        RuleFor(e => e.OldValues).Must(WithinLimit).WithMessage("oldValues is too large.");
        RuleFor(e => e.NewValues).Must(WithinLimit).WithMessage("newValues is too large.");
        RuleFor(e => e.AdditionalMetadata).Must(WithinLimit).WithMessage("additionalMetadata is too large.");

        static bool WithinLimit(System.Text.Json.JsonElement? value) => value is null || value.Value.GetRawText().Length <= MaxPayloadBytes;
    }
}

public sealed class IngestActivityEventsHandler(
    IValidator<ActivityEvent> eventValidator,
    IActivityLogStore store)
    : IHandler<IngestActivityEventsCommand, ActivityEventBatchResult>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result<ActivityEventBatchResult>> HandleAsync(IngestActivityEventsCommand command, CancellationToken cancellationToken)
    {
        var events = command.Batch.Events;
        var results = new ActivityEventResult?[events.Count];
        var toStore = new List<(int Index, NewActivityLog Log)>();
        var seen = new HashSet<(string Source, Guid Id)>();

        for (var index = 0; index < events.Count; index++)
        {
            var activity = Parse(events[index], out var malformed);
            if (activity is null)
            {
                results[index] = new ActivityEventResult(EventIdOf(events[index]), ActivityEventStatus.Rejected, malformed);
                continue;
            }

            var validation = await eventValidator.ValidateAsync(activity, cancellationToken);
            if (!validation.IsValid)
            {
                var reason = string.Join("; ", validation.Errors.Select(error => error.ErrorMessage).Distinct());
                results[index] = new ActivityEventResult(activity.EventId, ActivityEventStatus.Rejected, reason);
                continue;
            }

            if (!seen.Add((activity.SourceService, activity.EventId)))
            {
                results[index] = new ActivityEventResult(activity.EventId, ActivityEventStatus.Duplicate);
                continue;
            }

            toStore.Add((index, ToLog(activity)));
        }

        if (toStore.Count > 0)
        {
            var stored = await store.StoreAsync([.. toStore.Select(item => item.Log)], cancellationToken);

            for (var position = 0; position < toStore.Count; position++)
            {
                var (index, log) = toStore[position];
                results[index] = new ActivityEventResult(
                    log.EventId,
                    stored[position].Inserted ? ActivityEventStatus.Accepted : ActivityEventStatus.Duplicate);
            }
        }

        return new ActivityEventBatchResult([.. results.Select(result => result!)]);
    }

    /// <summary>Reads one event. A structurally broken one is reported by its path, never by framework wording.</summary>
    private static ActivityEvent? Parse(JsonElement raw, out string? malformed)
    {
        malformed = null;

        if (raw.ValueKind != JsonValueKind.Object)
        {
            malformed = "The event must be a JSON object.";
            return null;
        }

        try
        {
            var activity = raw.Deserialize<ActivityEvent>(JsonOptions);
            malformed = activity is null ? "The event is empty." : null;
            return activity;
        }
        catch (JsonException exception)
        {
            malformed = $"The event is malformed (at {exception.Path ?? "$"}).";
            return null;
        }
    }

    private static Guid EventIdOf(JsonElement raw) =>
        raw.ValueKind == JsonValueKind.Object && raw.TryGetProperty("eventId", out var id) && id.TryGetGuid(out var guid) ? guid : Guid.Empty;

    private static NewActivityLog ToLog(ActivityEvent e) => new(
        e.EventId,
        e.SourceService,
        e.UserId,
        e.Username,
        e.CompanyId,
        e.BranchId,
        e.FinancialPeriodId,
        e.ActivityType,
        e.ModuleName,
        e.SectionName,
        e.EntityName,
        e.RecordId,
        e.ActionDescription,
        ActivityPayloadScrubber.Scrub(e.OldValues),
        ActivityPayloadScrubber.Scrub(e.NewValues),
        e.OccurredAt,
        e.IpAddress,
        e.BrowserInformation,
        e.DeviceInformation,
        e.RequestId,
        e.CorrelationId,
        ActivityPayloadScrubber.Scrub(e.AdditionalMetadata));
}
