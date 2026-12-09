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
/// shadow properties such as <c>xmin</c>, and properties marked <see cref="SensitiveDataAttribute"/> or <see cref="OperationalDataAttribute"/> are never included.
/// </summary>
internal sealed class ActivityCapturer(ActivityEventFactory factory)
{
    private const int MaxChangedPropertiesInDescription = 8;

    private static readonly HashSet<string> NeverCaptured = new(StringComparer.Ordinal)
    {
        nameof(Entity.Id),
        nameof(AuditableEntity.CreatedBy),
        nameof(AuditableEntity.CreatedAt),
        nameof(AuditableEntity.ModifiedBy),
        nameof(AuditableEntity.ModifiedAt),
        nameof(AuditableEntity.DeletedBy),
        nameof(AuditableEntity.DeletedAt),
        nameof(AuditableEntity.IsDeleted),
    };

    private static readonly ConcurrentDictionary<Type, EntityAuditInfo> Infos = new();

    public void Capture(DbContext context, IReadOnlyList<TrackedChange> changes, long userId, DateTimeOffset now)
    {
        foreach (var change in changes)
        {
            var entity = change.Entry.Entity;
            var info = Infos.GetOrAdd(entity.GetType(), EntityAuditInfo.For);
            if (!info.Audited)
            {
                continue;
            }

            var values = Describe(change, info);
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
                metadata: JsonSerializer.SerializeToElement(new { label }, ActivityJson.Options),
                companyId: (entity as ICompanyScoped)?.CompanyId,
                branchId: (entity as IBranchScoped)?.BranchId);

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

    private static CapturedValues Describe(TrackedChange change, EntityAuditInfo info)
    {
        JsonObject? oldValues = null;
        JsonObject? newValues = null;
        var changed = new List<string>();

        foreach (var property in change.Entry.Properties)
        {
            var metadata = property.Metadata;
            if (metadata.IsShadowProperty() || NeverCaptured.Contains(metadata.Name) || info.Sensitive.Contains(metadata.Name))
            {
                continue;
            }

            var key = JsonNamingPolicy.CamelCase.ConvertName(metadata.Name);

            switch (change.Kind)
            {
                case ChangeKind.Create:
                    (newValues ??= [])[key] = ToNode(property.CurrentValue);
                    break;

                case ChangeKind.Update:
                    if (!property.IsModified || Equals(property.OriginalValue, property.CurrentValue))
                    {
                        continue;
                    }

                    (oldValues ??= [])[key] = ToNode(property.OriginalValue);
                    (newValues ??= [])[key] = ToNode(property.CurrentValue);
                    changed.Add(key);
                    break;

                case ChangeKind.Delete:
                    (oldValues ??= [])[key] = ToNode(property.CurrentValue);
                    break;

                case ChangeKind.Restore:
                    (newValues ??= [])[key] = ToNode(property.CurrentValue);
                    break;
            }
        }

        return new CapturedValues(
            oldValues is null ? null : JsonSerializer.SerializeToElement(oldValues),
            newValues is null ? null : JsonSerializer.SerializeToElement(newValues),
            changed);
    }

    private static JsonNode? ToNode(object? value) =>
        value is null ? null : JsonSerializer.SerializeToNode(value, value.GetType(), ActivityJson.Options);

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
            };
        }
    }
}
