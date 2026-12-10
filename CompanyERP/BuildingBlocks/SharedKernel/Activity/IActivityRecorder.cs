using System.Text.Json;

namespace CompanyERP.SharedKernel.Activity;

/// <summary>
/// An activity that is not a plain row change: login, logout, a failed login, a permission granted or revoked, a settings change.
/// Plain creates, updates, deletes and restores are captured automatically from the change tracker and need no record.
/// </summary>
/// <param name="ActivityType">One of the well-known type names (see <c>ActivityTypes</c> in Contracts).</param>
/// <param name="ActionDescription">What happened, in a sentence a person can read.</param>
/// <param name="UserId">Override when the actor is not the current user (a failed login names the account that was tried).</param>
/// <param name="Username">Override of the actor's name, with <paramref name="UserId"/>.</param>
/// <param name="CompanyId">Override of the company in effect.</param>
/// <param name="BranchId">Override of the branch in effect.</param>
/// <param name="FinancialPeriodId">
/// The financial period the activity is about (a period was closed, the working period changed). Left out when the activity does not belong
/// to one: the period selected in the header says nothing about, for instance, a change to a user.
/// </param>
/// <param name="Label">
/// The name of the record the activity is about, as a person knows it (a username, a company's name): it travels with the entry as <c>label</c> and as <c>labels.record</c>, because the
/// log is read long after, and the record may have been renamed or removed since. What a writer put in <paramref name="AdditionalMetadata"/> under <c>labels</c> is kept beside it.
/// </param>
public sealed record ActivityRecord(
    string ActivityType,
    string ActionDescription,
    string? ModuleName = null,
    string? SectionName = null,
    string? EntityName = null,
    string? RecordId = null,
    JsonElement? OldValues = null,
    JsonElement? NewValues = null,
    JsonElement? AdditionalMetadata = null,
    long? UserId = null,
    string? Username = null,
    long? CompanyId = null,
    long? BranchId = null,
    long? FinancialPeriodId = null,
    string? Label = null);

/// <summary>
/// Writes explicit activity events to the service's outbox. Never put passwords, tokens or other secrets in a record.
/// </summary>
public interface IActivityRecorder
{
    /// <summary>
    /// Adds the event to the current unit of work. It commits, or rolls back, together with the business change it describes,
    /// when the context is next saved.
    /// </summary>
    void Stage(ActivityRecord activity);

    /// <summary>
    /// Writes the event in a transaction of its own, immediately. For events that must survive a rolled-back business
    /// transaction or that have none: failed logins, access denied.
    /// </summary>
    Task RecordAsync(ActivityRecord activity, CancellationToken cancellationToken = default);
}
