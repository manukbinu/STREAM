using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Organization;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Organization;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Organization;

/// <summary>
/// Applies a batch of changes to companies and branches, sent by Administration (who owns them) to keep Identity's copies current. Deliberately a request and not a
/// command: a command is one transaction, and each event must stand or fall on its own (see <see cref="ApplyOrgChangesHandler"/>).
/// </summary>
public sealed record ApplyOrgChangesCommand(ActivityEventBatch Batch) : IRequest<ActivityEventBatchResult>;

/// <summary>The errors of receiving the copies.</summary>
public static class OrgReplicaErrors
{
    public const string CompanyCopyMissingCode = "org.company_copy_missing";

    /// <summary>
    /// A branch arrived before the copy of its company. Nothing is wrong with the event: the company's own event has not been delivered yet. The whole request is
    /// refused as unavailable (503), which the sender treats as an outage, so it tries again later and the event does not count against it.
    /// </summary>
    public static Error CompanyCopyMissing { get; } = Error.Failure(CompanyCopyMissingCode, "A branch arrived before its company. Send the company first.");
}

public sealed class ApplyOrgChangesValidator : AbstractValidator<ApplyOrgChangesCommand>
{
    public const int MaxBatchSize = 500;

    public ApplyOrgChangesValidator()
    {
        RuleFor(command => command.Batch).NotNull();
        RuleFor(command => command.Batch.Events)
            .NotNull()
            .Must(events => events.Count <= MaxBatchSize)
            .WithMessage($"A batch holds at most {MaxBatchSize} events.")
            .When(command => command.Batch is not null);
    }
}

/// <summary>What a single event must satisfy. A failing event is rejected on its own; the rest of its batch is still applied.</summary>
public sealed class OrgChangedEventValidator : AbstractValidator<OrgChangedEvent>
{
    public const int MaxCodeLength = 50;
    public const int MaxNameLength = 200;

    public OrgChangedEventValidator(TimeProvider time)
    {
        RuleFor(change => change.EventId).NotEmpty().WithMessage("eventId is required.");
        RuleFor(change => change.Entity)
            .Must(entity => entity is OrgEntities.Company or OrgEntities.Branch)
            .WithMessage($"entity must be '{OrgEntities.Company}' or '{OrgEntities.Branch}'.");
        RuleFor(change => change.Change).IsInEnum().WithMessage("change is not a known kind of change.");
        RuleFor(change => change.Id).GreaterThan(0).WithMessage("id must be a positive id.");
        RuleFor(change => change.CompanyId).GreaterThan(0).WithMessage("companyId must be a positive id.");
        RuleFor(change => change)
            .Must(change => change.Entity != OrgEntities.Company || change.CompanyId == change.Id)
            .WithMessage("For a company, companyId is its own id.");
        RuleFor(change => change.Code).Must(code => !string.IsNullOrWhiteSpace(code)).WithMessage("code is required.");
        RuleFor(change => change.Code).Must(code => code is null || code.Trim().Length <= MaxCodeLength).WithMessage($"code is at most {MaxCodeLength} characters.");
        RuleFor(change => change.Name).Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("name is required.");
        RuleFor(change => change.Name).Must(name => name is null || name.Trim().Length <= MaxNameLength).WithMessage($"name is at most {MaxNameLength} characters.");
        RuleFor(change => change.ChangedBy).GreaterThan(0).WithMessage("changedBy must be a positive id.");
        RuleFor(change => change.OccurredAt)
            .Must(at => at != default).WithMessage("occurredAt is required.")
            .Must(at => at <= time.GetUtcNow().AddMinutes(5)).WithMessage("occurredAt is in the future.");
    }
}

/// <summary>
/// Keeps Identity's copies of Administration's companies and branches current. Each event is judged on its own (a malformed or invalid one is rejected and the rest
/// still apply), and each is applied in a transaction of its own together with everything it causes, so a copy is never half-changed:
///
/// <list type="bullet">
/// <item>A company or branch Identity has not seen is created from the event, whatever kind of change it reports. One it has is changed only if the event is newer
/// than the change it already shows; an equal or older one (a repeat, or one that arrived late) is acknowledged as a duplicate and changes nothing. The same
/// event twice in one request is a duplicate too.</item>
/// <item>The companies of the request are applied before its branches, whatever the order they were sent in, so a branch and its brand-new company can travel
/// together. A branch whose company Identity still does not have makes the whole request unavailable (503): applying the rest would only be undone by the retry.</item>
/// <item>A branch never moves to another company: an event that says it did is rejected.</item>
/// <item>A new company or branch gives access to the person who made it (see <see cref="CreatorAccess"/>), as one more row in the same transaction, and the change is
/// recorded in the activity log. Every applied event makes everyone's security snapshot stale (the change recorder does that by observing the copy change).</item>
/// </list>
/// </summary>
internal sealed class ApplyOrgChangesHandler(
    IIdentityDb db,
    IValidator<OrgChangedEvent> validator,
    IActivityRecorder activity)
    : IHandler<ApplyOrgChangesCommand, ActivityEventBatchResult>
{
    /// <summary>The settings the sender writes the events with (<c>ActivityJson</c> in Common.Infrastructure): camelCase, enums as strings.</summary>
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<Result<ActivityEventBatchResult>> HandleAsync(ApplyOrgChangesCommand command, CancellationToken cancellationToken)
    {
        var events = command.Batch.Events;
        var results = new ActivityEventResult?[events.Count];
        var accepted = new List<(int Index, OrgChangedEvent Change)>();
        var seen = new HashSet<Guid>();

        for (var index = 0; index < events.Count; index++)
        {
            var change = Parse(events[index], out var malformed);
            if (change is null)
            {
                results[index] = new ActivityEventResult(EventIdOf(events[index]), ActivityEventStatus.Rejected, malformed);
                continue;
            }

            var validation = await validator.ValidateAsync(change, cancellationToken);
            if (!validation.IsValid)
            {
                results[index] = new ActivityEventResult(change.EventId, ActivityEventStatus.Rejected, string.Join("; ", validation.Errors.Select(error => error.ErrorMessage).Distinct()));
                continue;
            }

            if (!seen.Add(change.EventId))
            {
                results[index] = new ActivityEventResult(change.EventId, ActivityEventStatus.Duplicate, "The same event is in this request already.");
                continue;
            }

            accepted.Add((index, change));
        }

        foreach (var (index, change) in accepted.Where(item => item.Change.Entity == OrgEntities.Company))
        {
            results[index] = await ApplyCompanyAsync(change, cancellationToken);
        }

        var branches = accepted.Where(item => item.Change.Entity == OrgEntities.Branch).ToList();
        var wantedCompanies = branches.Select(item => item.Change.CompanyId).Distinct().ToList();
        if (wantedCompanies.Count > 0)
        {
            var known = await db.OrgCompanies.AsNoTracking().Where(company => wantedCompanies.Contains(company.Id)).Select(company => company.Id).ToListAsync(cancellationToken);
            if (wantedCompanies.Except(known).Any())
            {
                return OrgReplicaErrors.CompanyCopyMissing;
            }
        }

        foreach (var (index, change) in branches)
        {
            results[index] = await ApplyBranchAsync(change, cancellationToken);
        }

        return new ActivityEventBatchResult([.. results.Select(result => result!)]);
    }

    private async Task<ActivityEventResult> ApplyCompanyAsync(OrgChangedEvent change, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);

        var code = change.Code.Trim();
        var name = change.Name.Trim();

        var copy = await db.OrgCompanies.FirstOrDefaultAsync(candidate => candidate.Id == change.Id, cancellationToken);
        if (copy is null)
        {
            copy = OrgCompany.CreateCopy(change.Id, code, name, change.IsActive, change.IsDeleted, change.OccurredAt);
            db.OrgCompanies.Add(copy);
        }
        else if (!copy.Apply(code, name, change.IsActive, change.IsDeleted, change.OccurredAt))
        {
            return Superseded(change);
        }

        await GiveCreatorAccessAsync(change, $"company '{name}'", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ActivityEventResult(change.EventId, ActivityEventStatus.Accepted);
    }

    private async Task<ActivityEventResult> ApplyBranchAsync(OrgChangedEvent change, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);

        var code = change.Code.Trim();
        var name = change.Name.Trim();

        var copy = await db.OrgBranches.FirstOrDefaultAsync(candidate => candidate.Id == change.Id, cancellationToken);
        if (copy is null)
        {
            copy = OrgBranch.CreateCopy(change.Id, change.CompanyId, code, name, change.IsActive, change.IsDeleted, change.OccurredAt);
            db.OrgBranches.Add(copy);
        }
        else if (copy.OrgCompanyId != change.CompanyId)
        {
            return new ActivityEventResult(change.EventId, ActivityEventStatus.Rejected, "A branch cannot move to another company.");
        }
        else if (!copy.Apply(code, name, change.IsActive, change.IsDeleted, change.OccurredAt))
        {
            return Superseded(change);
        }

        await GiveCreatorAccessAsync(change, $"branch '{name}'", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ActivityEventResult(change.EventId, ActivityEventStatus.Accepted);
    }

    /// <summary>For a newly created company or branch, adds the rows that let its creator use it, and records that in the activity log.</summary>
    private async Task GiveCreatorAccessAsync(OrgChangedEvent change, string what, CancellationToken cancellationToken)
    {
        if (change.Change != OrgChangeKind.Created)
        {
            return;
        }

        var creator = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == change.ChangedBy, cancellationToken);
        if (creator is null)
        {
            return;
        }

        var rows = await db.UserOrgAccess.Where(row => row.UserId == creator.Id && row.OrgCompanyId == change.CompanyId).ToListAsync(cancellationToken);
        var plan = CreatorAccess.Plan(
            change,
            new CreatorState(creator.Id, creator.IsSystem, creator.HasAllCompaniesAccess, [.. rows.Select(row => new ScopeAccess(row.OrgCompanyId, row.OrgBranchId))]));

        if (plan.IsEmpty)
        {
            return;
        }

        foreach (var row in rows.Where(row => plan.Remove.Contains(new ScopeAccess(row.OrgCompanyId, row.OrgBranchId))))
        {
            db.UserOrgAccess.Remove(row);
        }

        foreach (var add in plan.Add)
        {
            db.UserOrgAccess.Add(add.BranchId is null ? UserOrgAccess.ToCompany(creator.Id, add.CompanyId) : UserOrgAccess.ToBranch(creator.Id, add.CompanyId, add.BranchId.Value));
        }

        activity.Stage(new ActivityRecord(
            ActivityTypes.ChangeUserAccess,
            $"'{creator.Username}' was given access to the {what} they created",
            ModuleName: "Administration",
            SectionName: "Basic",
            EntityName: nameof(Domain.Users.User),
            RecordId: creator.Id.ToString(CultureInfo.InvariantCulture),
            NewValues: JsonSerializer.SerializeToElement(
                new { grantedBy = "creation", entity = change.Entity, companyId = change.CompanyId, branchId = change.Entity == OrgEntities.Branch ? change.Id : (long?)null }),
            AdditionalMetadata: JsonSerializer.SerializeToElement(
                new
                {
                    eventId = change.EventId,
                    labels = change.Entity == OrgEntities.Branch ? (object)new { branch = change.Name } : new { company = change.Name },
                }),
            Label: creator.Username));
    }

    private static ActivityEventResult Superseded(OrgChangedEvent change) =>
        new(change.EventId, ActivityEventStatus.Duplicate, "A change as new or newer has been applied already.");

    /// <summary>Reads one event. A structurally broken one is reported by its path, never by framework wording.</summary>
    private static OrgChangedEvent? Parse(JsonElement raw, out string? malformed)
    {
        malformed = null;

        if (raw.ValueKind != JsonValueKind.Object)
        {
            malformed = "The event must be a JSON object.";
            return null;
        }

        try
        {
            var change = raw.Deserialize<OrgChangedEvent>(JsonOptions);
            malformed = change is null ? "The event is empty." : null;
            return change;
        }
        catch (JsonException exception)
        {
            malformed = $"The event is malformed (at {exception.Path ?? "$"}).";
            return null;
        }
    }

    private static Guid EventIdOf(JsonElement raw) =>
        raw.ValueKind == JsonValueKind.Object && raw.TryGetProperty("eventId", out var id) && id.TryGetGuid(out var guid) ? guid : Guid.Empty;
}
