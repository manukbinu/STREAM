using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Common.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Turns audited changes into activity events and queues them in the outbox. The old and new values are flat JSON objects keyed by
/// property name: changed properties only on update, every property on create, delete (old) and restore (new). Audit columns,
/// shadow properties such as <c>xmin</c>, and properties marked <see cref="SensitiveDataAttribute"/> or <see cref="OperationalDataAttribute"/> are never included;
/// properties marked <see cref="RecordedByActivityAttribute"/> are left out of updates, because a named activity the entity raises records them.
/// An entry carries the financial period of the record it is about, when the record belongs to one, or is one.
/// </summary>
internal sealed class ActivityCapturer(ActivityEventFactory factory)
{
    private const int MaxChangedPropertiesInDescription = 8;

    private static readonly ConcurrentDictionary<Type, EntityAuditInfo> Infos = new();

    public void Capture(
        DbContext context,
        IReadOnlyList<TrackedChange> changes,
        IReadOnlyList<AuditableEntity> raising,
        long userId,
        DateTimeOffset now)
    {
        foreach (var change in changes)
        {
            var entity = change.Entry.Entity;
            var info = Infos.GetOrAdd(entity.GetType(), EntityAuditInfo.For);
            if (!info.Audited)
            {
                continue;
            }

            var values = Describe(change, info, raisedItself: raising.Contains(entity));
            if (values.IsEmpty)
            {
                continue; // an "update" that changed nothing worth recording
            }

            var entityName = entity.GetType().Name;
            var label = (entity as IHasAuditLabel)?.AuditLabel ?? $"#{entity.Id.ToString(CultureInfo.InvariantCulture)}";

            var activity = factory.Create(
                activityType: TypeOf(change.Kind),
                description: Describe(change.Kind, entityName, label, values.Changed),
                now: now,
                moduleName: info.Module,
                sectionName: info.Section,
                entityName: entityName,
                recordId: entity.Id.ToString(CultureInfo.InvariantCulture),
                oldValues: values.Old,
                newValues: values.New,
                metadata: Labelled(entity, label, details: null),
                companyId: CompanyOf(entity),
                branchId: BranchOf(entity),
                financialPeriodId: PeriodOf(entity));

            Queue(context, activity, userId, now);
        }

        // What entities raised themselves (Close, Lock, Approve): one entry each, whether or not a column changed.
        foreach (var entity in raising)
        {
            var info = Infos.GetOrAdd(entity.GetType(), EntityAuditInfo.For);
            var raised = entity.TakeRaisedActivities();
            if (!info.Audited)
            {
                continue;
            }

            var label = (entity as IHasAuditLabel)?.AuditLabel ?? $"#{entity.Id.ToString(CultureInfo.InvariantCulture)}";

            foreach (var activity in raised)
            {
                var evt = factory.Create(
                    activityType: activity.ActivityType,
                    description: activity.Description,
                    now: now,
                    moduleName: activity.Module ?? info.Module,
                    sectionName: activity.Module is null ? info.Section : activity.Section,
                    entityName: entity.GetType().Name,
                    recordId: entity.Id.ToString(CultureInfo.InvariantCulture),
                    oldValues: activity.OldValues,
                    newValues: activity.NewValues,
                    metadata: Labelled(entity, label, activity.Details),
                    companyId: CompanyOf(entity),
                    branchId: BranchOf(entity),
                    financialPeriodId: activity.FinancialPeriodId ?? PeriodOf(entity));

                Queue(context, evt, userId, now);
            }
        }
    }

    /// <summary>The company an entry is filed under: the one a record belongs to, or, for a company itself, the company it is.</summary>
    private static long? CompanyOf(AuditableEntity entity) => entity switch
    {
        ICompanyScoped scoped => scoped.CompanyId,
        ICompanyRecord => entity.Id,
        _ => null,
    };

    /// <summary>The branch an entry is filed under: the one a record was made in, or, for a branch itself, the branch it is.</summary>
    private static long? BranchOf(AuditableEntity entity) => entity switch
    {
        IBranchScoped scoped => scoped.BranchId,
        IBranchRecord => entity.Id,
        _ => null,
    };

    /// <summary>The period an entry is about: the period a record belongs to, or, for the financial period table itself, the period the record is.</summary>
    private static long? PeriodOf(AuditableEntity entity) => entity switch
    {
        IFinancialPeriodScoped scoped => scoped.FinancialPeriodId,
        IFinancialPeriodRecord => entity.Id,
        _ => null,
    };

    private static void Queue(DbContext context, ActivityEvent activity, long userId, DateTimeOffset now)
    {
        var message = OutboxMessage.Create(
            activity.EventId,
            OutboxDestinations.Audit,
            OutboxMessageTypes.ActivityRecorded,
            JsonSerializer.Serialize(activity, ActivityJson.Options),
            activity.OccurredAt);

        // The audit stamper has already run, so stamp this new row too; it is saved in the same SaveChanges.
        message.MarkCreated(userId, now);
        context.Set<OutboxMessage>().Add(message);
    }

    /// <summary>
    /// What an entry says about its record besides the values: <c>label</c>, the record's name (kept as it always was), and <c>labels</c>, the names a reader of the log cannot
    /// look up later (the record may have been renamed or removed since): <c>record</c>, and the name of the company, branch or financial period when the record <em>is</em> one.
    /// Whatever else the entity said about the activity (a reason, say) goes beside them.
    /// </summary>
    private static JsonElement Labelled(AuditableEntity entity, string label, JsonElement? details)
    {
        var labels = new JsonObject { ["record"] = label };
        if (entity is ICompanyRecord)
        {
            labels["company"] = label;
        }

        if (entity is IBranchRecord)
        {
            labels["branch"] = label;
        }

        if (entity is IFinancialPeriodRecord period)
        {
            labels["financialPeriod"] = period.Name;
        }

        var merged = new JsonObject { ["label"] = label, ["labels"] = labels };

        if (details is { ValueKind: JsonValueKind.Object } given)
        {
            foreach (var property in given.EnumerateObject())
            {
                merged[property.Name] = JsonNode.Parse(property.Value.GetRawText());
            }
        }
        else if (details is { } other)
        {
            merged["details"] = JsonNode.Parse(other.GetRawText());
        }

        return JsonSerializer.SerializeToElement(merged);
    }

    private static string TypeOf(ChangeKind kind) => kind switch
    {
        ChangeKind.Create => ActivityTypes.Create,
        ChangeKind.Delete => ActivityTypes.Delete,
        ChangeKind.Restore => ActivityTypes.Restore,
        _ => ActivityTypes.Update,
    };

    private static string Describe(ChangeKind kind, string entityName, string label, IReadOnlyList<string> changed)
    {
        var verb = kind switch
        {
            ChangeKind.Create => "Created",
            ChangeKind.Delete => "Deleted",
            ChangeKind.Restore => "Restored",
            _ => "Updated",
        };

        var text = $"{verb} {entityName} '{label}'";
        if (kind == ChangeKind.Update && changed.Count > 0)
        {
            var shown = changed.Take(MaxChangedPropertiesInDescription);
            text += $" ({string.Join(", ", shown)}{(changed.Count > MaxChangedPropertiesInDescription ? ", ..." : string.Empty)})";
        }

        return text;
    }

    private static CapturedValues Describe(TrackedChange change, EntityAuditInfo info, bool raisedItself)
    {
        JsonObject? oldValues = null;
        JsonObject? newValues = null;
        var changed = new List<string>();

        foreach (var property in change.Entry.Properties)
        {
            var metadata = property.Metadata;
            if (metadata.IsShadowProperty() || AuditColumns.Names.Contains(metadata.Name) || info.Sensitive.Contains(metadata.Name))
            {
                continue;
            }

            // A status the entity records with a named activity: the activity is its entry, so the update leaves it out.
            // (Only when the entity did raise it: a status changed any other way must not vanish from the log.)
            if (change.Kind == ChangeKind.Update && raisedItself && info.RecordedByActivity.Contains(metadata.Name))
            {
                continue;
            }

            var key = JsonNamingPolicy.CamelCase.ConvertName(metadata.Name);

            switch (change.Kind)
            {
                case ChangeKind.Create:
                    (newValues ??= [])[key] = ToNode(property.CurrentValue, info.Json.Contains(metadata.Name));
                    break;

                case ChangeKind.Update:
                    if (!property.IsModified || Equals(property.OriginalValue, property.CurrentValue))
                    {
                        continue;
                    }

                    (oldValues ??= [])[key] = ToNode(property.OriginalValue, info.Json.Contains(metadata.Name));
                    (newValues ??= [])[key] = ToNode(property.CurrentValue, info.Json.Contains(metadata.Name));
                    changed.Add(key);
                    break;

                case ChangeKind.Delete:
                    (oldValues ??= [])[key] = ToNode(property.CurrentValue, info.Json.Contains(metadata.Name));
                    break;

                case ChangeKind.Restore:
                    (newValues ??= [])[key] = ToNode(property.CurrentValue, info.Json.Contains(metadata.Name));
                    break;
            }
        }

        return new CapturedValues(
            oldValues is null ? null : JsonSerializer.SerializeToElement(oldValues),
            newValues is null ? null : JsonSerializer.SerializeToElement(newValues),
            changed);
    }

    private static JsonNode? ToNode(object? value, bool isJsonText = false)
    {
        if (value is null)
        {
            return null;
        }

        if (isJsonText && value is string text)
        {
            try
            {
                return JsonNode.Parse(text);
            }
            catch (JsonException)
            {
                // Not JSON after all: it is recorded as the text it is.
            }
        }

        return JsonSerializer.SerializeToNode(value, value.GetType(), ActivityJson.Options);
    }

    private readonly record struct CapturedValues(JsonElement? Old, JsonElement? New, IReadOnlyList<string> Changed)
    {
        public bool IsEmpty => Old is null && New is null;
    }

    /// <summary>What reflection says about an entity type, worked out once.</summary>
    private sealed class EntityAuditInfo
    {
        public bool Audited { get; private init; }

        public string? Module { get; private init; }

        public string? Section { get; private init; }

        public HashSet<string> Sensitive { get; private init; } = [];

        public HashSet<string> RecordedByActivity { get; private init; } = [];

        /// <summary>The properties that hold JSON text, which the log records as JSON (<see cref="RecordedAsJsonAttribute"/>).</summary>
        public HashSet<string> Json { get; private init; } = [];

        public static EntityAuditInfo For(Type type)
        {
            var scope = type.GetCustomAttribute<ActivityScopeAttribute>(inherit: true);

            return new EntityAuditInfo
            {
                Audited = type.GetCustomAttribute<NotAuditedAttribute>(inherit: true) is null,
                Module = scope?.Module,
                Section = scope?.Section,
                Sensitive = type
                    .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(property => property.GetCustomAttribute<SensitiveDataAttribute>(inherit: true) is not null
                        || property.GetCustomAttribute<OperationalDataAttribute>(inherit: true) is not null)
                    .Select(property => property.Name)
                    .ToHashSet(StringComparer.Ordinal),
                RecordedByActivity = type
                    .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(property => property.GetCustomAttribute<RecordedByActivityAttribute>(inherit: true) is not null)
                    .Select(property => property.Name)
                    .ToHashSet(StringComparer.Ordinal),
                Json = type
                    .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(property => property.GetCustomAttribute<RecordedAsJsonAttribute>(inherit: true) is not null)
                    .Select(property => property.Name)
                    .ToHashSet(StringComparer.Ordinal),
            };
        }
    }
}
