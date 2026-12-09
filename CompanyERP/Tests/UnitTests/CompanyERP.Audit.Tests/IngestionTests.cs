using System.Text.Json;
using CompanyERP.Audit.Application;
using CompanyERP.Audit.Application.Abstractions;
using CompanyERP.Audit.Application.Ingestion;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace CompanyERP.Audit.Tests;

public sealed class IngestionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakeStore : IActivityLogStore
    {
        private readonly HashSet<(string Source, Guid Id)> _known = [];

        public List<NewActivityLog> Stored { get; } = [];

        public int Calls { get; private set; }

        public Task<IReadOnlyList<StoredActivity>> StoreAsync(IReadOnlyList<NewActivityLog> logs, CancellationToken cancellationToken)
        {
            Calls++;
            var outcomes = new List<StoredActivity>();
            foreach (var log in logs)
            {
                var inserted = _known.Add((log.SourceService, log.EventId));
                if (inserted)
                {
                    Stored.Add(log);
                }

                outcomes.Add(new StoredActivity(log.EventId, inserted));
            }

            return Task.FromResult<IReadOnlyList<StoredActivity>>(outcomes);
        }
    }

    private static ActivityEvent Event(Action<ActivityEventBuilder>? tweak = null)
    {
        var builder = new ActivityEventBuilder();
        tweak?.Invoke(builder);
        return builder.Build();
    }

    private sealed class ActivityEventBuilder
    {
        public Guid EventId { get; set; } = Guid.NewGuid();

        public string SourceService { get; set; } = "identity";

        public DateTimeOffset OccurredAt { get; set; } = Now.AddSeconds(-5);

        public string ActivityType { get; set; } = ActivityTypes.Create;

        public string ActionDescription { get; set; } = "Created User 'ada'";

        public JsonElement? OldValues { get; set; }

        public JsonElement? NewValues { get; set; }

        public long? FinancialPeriodId { get; set; }

        public ActivityEvent Build() => new()
        {
            EventId = EventId,
            SourceService = SourceService,
            OccurredAt = OccurredAt,
            ActivityType = ActivityType,
            ActionDescription = ActionDescription,
            UserId = 42,
            Username = "ada",
            EntityName = "User",
            RecordId = "1001",
            OldValues = OldValues,
            NewValues = NewValues,
            FinancialPeriodId = FinancialPeriodId,
        };
    }

    private static (IngestActivityEventsHandler Handler, FakeStore Store, IValidator<ActivityEvent> Validator) Create()
    {
        var store = new FakeStore();
        var validator = new ActivityEventValidator(new FakeTimeProvider(Now));
        return (new IngestActivityEventsHandler(validator, store), store, validator);
    }

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static JsonElement Raw(ActivityEvent activity) => JsonSerializer.SerializeToElement(activity, Web);

    private static JsonElement Raw(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static ActivityEventBatch Batch(IEnumerable<ActivityEvent> events) => new([.. events.Select(Raw)]);

    private static Task<Result<ActivityEventBatchResult>> IngestAsync(IngestActivityEventsHandler handler, params ActivityEvent[] events) =>
        handler.HandleAsync(new IngestActivityEventsCommand(Batch(events)), TestContext.Current.CancellationToken);

    private static Task<Result<ActivityEventBatchResult>> IngestRawAsync(IngestActivityEventsHandler handler, params JsonElement[] events) =>
        handler.HandleAsync(new IngestActivityEventsCommand(new ActivityEventBatch(events)), TestContext.Current.CancellationToken);

    // ---- The handler ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_valid_event_is_stored_and_accepted()
    {
        var (handler, store, _) = Create();
        var activity = Event();

        var result = (await IngestAsync(handler, activity)).Value;

        result.Results.ShouldHaveSingleItem().ShouldBe(new ActivityEventResult(activity.EventId, ActivityEventStatus.Accepted));
        var stored = store.Stored.ShouldHaveSingleItem();
        stored.EventId.ShouldBe(activity.EventId);
        stored.UserId.ShouldBe(42);
        stored.ActivityDateTime.ShouldBe(activity.OccurredAt);
    }

    [Fact]
    public async Task The_financial_period_an_event_belongs_to_is_stored_with_it_and_its_absence_is_fine()
    {
        var (handler, store, _) = Create();

        await IngestAsync(handler, Event(e => e.FinancialPeriodId = 1052), Event());

        store.Stored.Select(log => log.FinancialPeriodId).ShouldBe([1052L, null]);
    }

    [Fact]
    public async Task Delivering_the_same_event_again_is_a_duplicate_not_an_error_and_stores_nothing_new()
    {
        var (handler, store, _) = Create();
        var activity = Event();

        await IngestAsync(handler, activity);
        var again = (await IngestAsync(handler, activity)).Value;

        again.Results.Single().Status.ShouldBe(ActivityEventStatus.Duplicate);
        store.Stored.Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_same_event_twice_in_one_batch_is_stored_once()
    {
        var (handler, store, _) = Create();
        var activity = Event();

        var result = (await IngestAsync(handler, activity, activity)).Value;

        result.Results.Select(r => r.Status).ShouldBe([ActivityEventStatus.Accepted, ActivityEventStatus.Duplicate]);
        store.Stored.Count.ShouldBe(1);
    }

    [Fact]
    public async Task One_invalid_event_is_rejected_on_its_own_and_never_blocks_the_rest_of_its_batch()
    {
        var (handler, store, _) = Create();
        var good1 = Event();
        var bad = Event(e => e.ActivityType = string.Empty);
        var good2 = Event();

        var result = (await IngestAsync(handler, good1, bad, good2)).Value;

        result.Results.Select(r => r.Status).ShouldBe([ActivityEventStatus.Accepted, ActivityEventStatus.Rejected, ActivityEventStatus.Accepted]);
        result.Results[1].Reason.ShouldNotBeNullOrEmpty();
        store.Stored.Select(s => s.EventId).ShouldBe([good1.EventId, good2.EventId]);
    }

    [Fact]
    public async Task A_structurally_broken_event_is_rejected_on_its_own_and_its_neighbours_are_still_stored()
    {
        var (handler, store, _) = Create();
        var good1 = Event();
        var good2 = Event();
        var brokenId = Guid.NewGuid();

        // no occurredAt, activityType or actionDescription: it cannot even be read as an event
        var broken = Raw($$"""{ "eventId": "{{brokenId}}", "sourceService": "identity" }""");

        var result = (await IngestRawAsync(handler, Raw(good1), broken, Raw(good2))).Value;

        result.Results.Select(r => r.Status).ShouldBe([ActivityEventStatus.Accepted, ActivityEventStatus.Rejected, ActivityEventStatus.Accepted]);
        result.Results[1].EventId.ShouldBe(brokenId, "the rejection still names the event so the sender can match it");
        result.Results[1].Reason.ShouldNotBeNull().ShouldContain("malformed");
        store.Stored.Select(s => s.EventId).ShouldBe([good1.EventId, good2.EventId]);
    }

    [Theory]
    [InlineData("\"just a string\"")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    public async Task Something_that_is_not_an_event_object_is_rejected_without_leaking_parser_wording(string json)
    {
        var (handler, store, _) = Create();

        var result = (await IngestRawAsync(handler, Raw(json))).Value;

        var rejected = result.Results.ShouldHaveSingleItem();
        rejected.Status.ShouldBe(ActivityEventStatus.Rejected);
        rejected.EventId.ShouldBe(Guid.Empty);
        rejected.Reason.ShouldNotBeNull().ShouldNotContain("System.");
        store.Stored.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wrongly_typed_field_is_reported_by_its_path_not_by_dotnet_type_names()
    {
        var (handler, _, _) = Create();
        var broken = Raw($$"""
            { "eventId": "{{Guid.NewGuid()}}", "sourceService": "identity", "occurredAt": "not-a-date",
              "activityType": "Create", "actionDescription": "x" }
            """);

        var rejected = (await IngestRawAsync(handler, broken)).Value.Results.Single();

        rejected.Status.ShouldBe(ActivityEventStatus.Rejected);
        rejected.Reason.ShouldNotBeNull().ShouldContain("occurredAt");
        rejected.Reason.ShouldNotContain("DateTimeOffset");
    }

    [Fact]
    public async Task Results_come_back_in_the_order_the_events_were_sent()
    {
        var (handler, _, _) = Create();
        var events = Enumerable.Range(0, 6).Select(i => Event(e => e.ActionDescription = $"event {i}")).ToArray();

        var result = (await IngestAsync(handler, events)).Value;

        result.Results.Select(r => r.EventId).ShouldBe(events.Select(e => e.EventId));
    }

    [Fact]
    public async Task Secrets_are_scrubbed_before_anything_is_stored()
    {
        var (handler, store, _) = Create();
        var activity = Event(e =>
        {
            e.OldValues = JsonDocument.Parse("""{ "displayName": "Ada", "passwordHash": "abc123" }""").RootElement.Clone();
            e.NewValues = JsonDocument.Parse("""{ "displayName": "Ada L.", "refreshToken": "tok-999" }""").RootElement.Clone();
        });

        await IngestAsync(handler, activity);

        var stored = store.Stored.Single();
        var oldValues = stored.OldValues.ShouldNotBeNull();
        var newValues = stored.NewValues.ShouldNotBeNull();
        oldValues.ShouldContain("Ada");
        oldValues.ShouldNotContain("abc123");
        newValues.ShouldNotContain("tok-999");
        newValues.ShouldContain(ActivityPayloadScrubber.Redacted);
    }

    [Fact]
    public async Task An_empty_batch_is_fine_and_touches_nothing()
    {
        var (handler, store, _) = Create();

        var result = (await IngestAsync(handler)).Value;

        result.Results.ShouldBeEmpty();
        store.Calls.ShouldBe(0);
    }

    // ---- What a single event must satisfy ---------------------------------------------------------------------------------

    [Fact]
    public async Task Every_event_must_meet_the_rules_for_what_the_log_can_hold()
    {
        var (_, _, validator) = Create();
        var cancellation = TestContext.Current.CancellationToken;

        (await validator.ValidateAsync(Event(), cancellation)).IsValid.ShouldBeTrue();

        var invalid = new Dictionary<string, ActivityEvent>
        {
            ["no event id"] = Event(e => e.EventId = Guid.Empty),
            ["unknown source"] = Event(e => e.SourceService = "hacker"),
            ["no time"] = Event(e => e.OccurredAt = default),
            ["in the future"] = Event(e => e.OccurredAt = Now.AddHours(1)),
            ["no type"] = Event(e => e.ActivityType = ""),
            ["no description"] = Event(e => e.ActionDescription = ""),
            ["description too long"] = Event(e => e.ActionDescription = new string('d', 1001)),
            ["type too long"] = Event(e => e.ActivityType = new string('t', 65)),
            ["period id zero"] = Event(e => e.FinancialPeriodId = 0),
            ["period id negative"] = Event(e => e.FinancialPeriodId = -5),
            ["payload too large"] = Event(e => e.NewValues = JsonDocument.Parse($$"""{ "x": "{{new string('p', 70_000)}}" }""").RootElement.Clone()),
        };

        foreach (var (name, activity) in invalid)
        {
            (await validator.ValidateAsync(activity, cancellation)).IsValid.ShouldBeFalse(name);
        }
    }

    [Fact]
    public async Task A_little_clock_skew_between_services_is_tolerated()
    {
        var (_, _, validator) = Create();

        (await validator.ValidateAsync(Event(e => e.OccurredAt = Now.AddMinutes(4)), TestContext.Current.CancellationToken)).IsValid.ShouldBeTrue();
    }

    // ---- Through the real pipeline (validation and logging decorators) ----------------------------------------------------

    [Fact]
    public async Task A_batch_over_the_limit_is_refused_as_a_whole_with_a_validation_error()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        services.AddSingleton<IActivityLogStore>(new FakeStore());
        services.AddAuditApplication();
        await using var provider = services.BuildServiceProvider();
        var handler = provider.GetRequiredService<IHandler<IngestActivityEventsCommand, ActivityEventBatchResult>>();

        var tooMany = Enumerable.Range(0, IngestActivityEventsValidator.MaxBatchSize + 1).Select(_ => Event());
        var result = await handler.HandleAsync(new IngestActivityEventsCommand(Batch(tooMany)), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.Type.ShouldBe(ErrorType.Validation);
        result.Error.FieldErrors!.Keys.ShouldContain("batch.events");
    }

    [Fact]
    public async Task A_batch_at_the_limit_is_accepted_through_the_pipeline()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        services.AddSingleton<IActivityLogStore>(new FakeStore());
        services.AddAuditApplication();
        await using var provider = services.BuildServiceProvider();
        var handler = provider.GetRequiredService<IHandler<IngestActivityEventsCommand, ActivityEventBatchResult>>();

        var batch = Enumerable.Range(0, IngestActivityEventsValidator.MaxBatchSize).Select(_ => Event());
        var result = await handler.HandleAsync(new IngestActivityEventsCommand(Batch(batch)), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Results.Count.ShouldBe(IngestActivityEventsValidator.MaxBatchSize);
    }
}
