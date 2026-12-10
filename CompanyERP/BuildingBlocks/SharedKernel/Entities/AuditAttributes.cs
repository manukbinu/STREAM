namespace CompanyERP.SharedKernel.Entities;

/// <summary>
/// Marks a property whose value must never reach the activity log (password hashes, token hashes, secrets). It is left out of
/// the captured old and new values at the source; the Audit service scrubs a deny-list of key names again on arrival.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SensitiveDataAttribute : Attribute;

/// <summary>
/// Marks a property that changes as a side effect of normal operation and says nothing a reader of the activity log needs: a failed-login
/// counter, a last-seen time, a value derived from another column. Like <see cref="SensitiveDataAttribute"/> it is left out of the captured
/// values, and a change that touches only such properties produces no event at all. Use it for noise; use Sensitive for secrets.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OperationalDataAttribute : Attribute;

/// <summary>
/// Marks a property of a period-scoped record that may still change after its financial period has closed: the amount paid against an
/// invoice, say. A save that changes only such properties is not refused because of the period; any other change to the row is, because
/// everything else on a posted record is frozen with its period.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SettlementDataAttribute : Attribute;

/// <summary>
/// Marks a property whose changes are written to the activity log by a named activity the entity raises itself (<c>Close()</c> raises
/// "CloseFinancialPeriod"), so the generic "Updated ..." entry leaves it out and one action makes exactly one entry. A status can then never
/// change without its own entry, because the entity's method is what changes it and what raises it.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RecordedByActivityAttribute : Attribute;

/// <summary>
/// Marks a text property that holds JSON (a <c>jsonb</c> column read as text). The activity log records it as the JSON it is, so a person comparing the values before and
/// after reads <c>{ "appearance.mode": "dark" }</c> and not a string with the quotes of that object escaped inside it. Text that is not valid JSON is recorded as the text it is.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RecordedAsJsonAttribute : Attribute;

/// <summary>Excludes an entity type from automatic activity capture (the outbox itself, the activity log itself).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class NotAuditedAttribute : Attribute;

/// <summary>
/// Says which module and section an entity belongs to, so its activity events carry the right <c>ModuleName</c> and
/// <c>SectionName</c> (for example "Administration" and "Basic").
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class ActivityScopeAttribute(string module, string section) : Attribute
{
    public string Module { get; } = module;

    public string Section { get; } = section;
}

/// <summary>A short human-readable name for a record, used in activity descriptions ("Updated User 'jdoe'").</summary>
public interface IHasAuditLabel
{
    string AuditLabel { get; }
}
