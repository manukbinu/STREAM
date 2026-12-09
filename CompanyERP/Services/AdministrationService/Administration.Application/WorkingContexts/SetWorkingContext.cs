using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Preferences;
using CompanyERP.Administration.Domain.WorkingContexts;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.WorkingContexts;

/// <summary>
/// The person chooses the company, and the branch, they work in. What they may choose is judged against their scope; what they choose is remembered (per
/// person and company), so the next sign-in, on any device, starts there; and when it is not what they had, one <c>ChangeWorkingContext</c> entry is written
/// to the activity log saying from what, to what. A branch left out is settled by the same rule as at sign-in. A financial period is refused until Stage 5B.
/// <para>
/// Not an <see cref="ICommand{TResponse}"/>: the first two choices of a person in a company can race to create their row, the database refuses the loser, and
/// that would end a transaction the handler could not then carry on in. Each attempt is one save, which is atomic by itself (the row and the log entry go
/// together), and an attempt that lost starts over from what is now there.
/// </para>
/// </summary>
public sealed record SetWorkingContextCommand(long CompanyId, long? BranchId, long? FinancialPeriodId) : IRequest<WorkingContext>;

internal sealed class SetWorkingContextCommandValidator : AbstractValidator<SetWorkingContextCommand>
{
    public SetWorkingContextCommandValidator()
    {
        RuleFor(command => command.CompanyId).GreaterThan(0).WithMessage("Choose a company.");
        RuleFor(command => command.BranchId).GreaterThan(0L).WithMessage("Choose a branch.");
        RuleFor(command => command.FinancialPeriodId).GreaterThan(0L).WithMessage("Choose a financial period.");
    }
}

internal sealed class SetWorkingContextHandler(
    IAdministrationDb db,
    ICallerSecurity caller,
    OrgContext org,
    IActivityRecorder activity,
    TimeProvider time) : IHandler<SetWorkingContextCommand, WorkingContext>
{
    /// <summary>A description holds the names of up to four things; each is cut short here so the sentence stays well inside what the activity log accepts.</summary>
    private const int MaxNameInDescription = 100;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<WorkingContext>> HandleAsync(SetWorkingContextCommand command, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        // What they may choose, judged against their scope, in the order of the codes: the company, then the branch, then the period.
        var scope = snapshot.Scope;
        if (!scope.CanUseCompany(command.CompanyId))
        {
            return WorkingContextSupport.CompanyNotAuthorized;
        }

        if (command.BranchId is { } stated && !scope.CanUseBranch(command.CompanyId, stated))
        {
            return WorkingContextSupport.BranchNotAuthorized;
        }

        if (command.FinancialPeriodId is not null)
        {
            // Periods are Stage 5B. Until then no period can be chosen, whichever id is sent.
            return PeriodRules.Unavailable();
        }

        Result<WorkingContext>? outcome = null;
        await ConflictRetry.RunAsync(async () => outcome = await RememberAsync(snapshot, command, cancellationToken), db.ChangeTracker.Clear);
        return outcome!;
    }

    private async Task<Result<WorkingContext>> RememberAsync(SecuritySnapshot snapshot, SetWorkingContextCommand command, CancellationToken cancellationToken)
    {
        var scope = snapshot.Scope;
        var companyScope = scope.FindCompany(command.CompanyId)!;

        // Identity's copy of the company can be a moment behind: the company's own row has the last word on whether it exists and is switched on.
        var companies = await WorkingContextSupport.LoadChoosableCompaniesAsync(db, scope, cancellationToken);
        var company = companies.FirstOrDefault(candidate => candidate.Id == command.CompanyId);
        if (company is null)
        {
            return WorkingContextSupport.CompanyNotAuthorized;
        }

        WorkingContextSupport.WorkIn(org, companyScope);

        var rows = await db.UserWorkingContexts.Where(row => row.UserId == snapshot.UserId).ToListAsync(cancellationToken);
        var remembered = rows.Select(WorkingContextSupport.ToRemembered).ToList();

        // A branch they did not name is settled as at sign-in. One they named has to be a live, switched-on branch of this company.
        var branchId = command.BranchId ?? WorkingContextResolver.ResolveBranch(scope, command.CompanyId, remembered);
        ContextRef? branch = null;
        if (branchId is { } wanted)
        {
            branch = await WorkingContextSupport.FindBranchAsync(db, command.CompanyId, wanted, cancellationToken);
            if (branch is null && command.BranchId is not null)
            {
                return WorkingContextSupport.BranchNotAuthorized;
            }
        }

        // What they had: the choice they made last, in whatever company. Nothing, if they never made one. Taken as a plain copy, because when the choice is in
        // the same company it is the very row that is about to be changed, and "from" must still say what it was.
        var latest = rows.OrderByDescending(row => row.UsedAt).ThenByDescending(row => row.Id).FirstOrDefault();
        var previous = latest is null ? null : WorkingContextSupport.ToRemembered(latest);
        var changed = previous is null
            || previous.CompanyId != company.Id
            || previous.BranchId != branch?.Id
            || previous.FinancialPeriodId is not null;

        var missing = branch is null ? new[] { MissingContext.Branch } : [];
        var result = new WorkingContext(new CurrentContext(company, branch, null, null), missing, companies);

        // They chose what they already had, so there is nothing to remember (the row is already the latest there is) and nothing to say. Choosing it again, and
        // again, writes nothing, which is also what keeps several windows choosing at once from fighting over one row.
        if (!changed)
        {
            return result;
        }

        var now = time.GetUtcNow();
        var row = rows.FirstOrDefault(candidate => candidate.WorkingCompanyId == company.Id);
        if (row is null)
        {
            row = UserWorkingContext.Create(snapshot.UserId, company.Id, branch?.Id, financialPeriodId: null, now);
            db.UserWorkingContexts.Add(row);
        }
        else
        {
            row.Remember(branch?.Id, financialPeriodId: null, now);
        }

        activity.Stage(await DescribeAsync(previous, row, company, branch, cancellationToken));
        await db.SaveChangesAsync(cancellationToken);

        return result;
    }

    /// <summary>The one entry the choice makes in the activity log: what they had, what they chose, and the names of both.</summary>
    private async Task<ActivityRecord> DescribeAsync(RememberedContext? previous, UserWorkingContext chosen, ContextRef company, ContextRef? branch, CancellationToken cancellationToken)
    {
        string? previousCompany = null;
        string? previousBranch = null;
        if (previous is not null)
        {
            previousCompany = await db.CompaniesIncludingDeleted().Where(candidate => candidate.Id == previous.CompanyId).Select(candidate => candidate.Name).FirstOrDefaultAsync(cancellationToken)
                ?? $"company {previous.CompanyId.ToString(CultureInfo.InvariantCulture)}";

            if (previous.BranchId is { } previousBranchId)
            {
                previousBranch = await db.BranchesOf(previous.CompanyId).Where(candidate => candidate.Id == previousBranchId).Select(candidate => candidate.Name).FirstOrDefaultAsync(cancellationToken)
                    ?? $"branch {previousBranchId.ToString(CultureInfo.InvariantCulture)}";
            }
        }

        var to = Label(company.Name, branch?.Name);
        var description = previous is null
            ? $"Chose the working context {to}"
            : $"Changed the working context from {Label(previousCompany!, previousBranch)} to {to}";

        return new ActivityRecord(
            ActivityTypes.ChangeWorkingContext,
            description,
            ModuleName: "Administration",
            SectionName: "Basic",
            EntityName: nameof(UserWorkingContext),
            RecordId: chosen.Id.ToString(CultureInfo.InvariantCulture),
            OldValues: previous is null ? null : JsonSerializer.SerializeToElement(new { companyId = previous.CompanyId, branchId = previous.BranchId, financialPeriodId = previous.FinancialPeriodId }, Json),
            NewValues: JsonSerializer.SerializeToElement(new { companyId = company.Id, branchId = branch?.Id, financialPeriodId = (long?)null }, Json),
            AdditionalMetadata: JsonSerializer.SerializeToElement(
                new
                {
                    old = previous is null ? null : new { company = previousCompany, branch = previousBranch },
                    @new = new { company = company.Name, branch = branch?.Name },
                },
                Json),

            // The entry is filed under the context they chose, not under whatever the request's own headers said.
            CompanyId: company.Id,
            BranchId: branch?.Id);
    }

    private static string Label(string company, string? branch) =>
        branch is null ? $"'{Cut(company)}'" : $"'{Cut(company)}' / '{Cut(branch)}'";

    private static string Cut(string name) => name.Length <= MaxNameInDescription ? name : name[..MaxNameInDescription];
}
