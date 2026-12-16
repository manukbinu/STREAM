using System.Linq.Expressions;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>A payment schedule, as a row of the list and as one record.</summary>
public sealed record PaymentScheduleDetail(
    long Id,
    string Name,
    string ShortName,
    int Days,
    bool IsActive,
    bool IsDeleted,
    long BranchId,
    string BranchName,
    uint Version);

/// <summary>A payment schedule as a dropdown needs it.</summary>
public sealed record PaymentScheduleOption(long Id, string Name, string ShortName, int Days);

public record PaymentScheduleInput
{
    public string? Name { get; init; }

    public string? ShortName { get; init; }

    public int? Days { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdatePaymentScheduleInput : PaymentScheduleInput
{
    public uint? Version { get; init; }
}

public sealed record ListPaymentSchedulesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<PaymentScheduleDetail>>;

public sealed record ListPaymentScheduleOptionsQuery : IQuery<IReadOnlyList<PaymentScheduleOption>>;

public sealed record GetPaymentScheduleQuery(long Id, bool IncludeDeleted = false) : IQuery<PaymentScheduleDetail>;

public sealed record CreatePaymentScheduleCommand : PaymentScheduleInput, ICommand<PaymentScheduleDetail>
{
    public CreatePaymentScheduleCommand(PaymentScheduleInput input)
        : base(input)
    {
    }
}

public sealed record UpdatePaymentScheduleCommand : PaymentScheduleInput, ICommand<PaymentScheduleDetail>
{
    public UpdatePaymentScheduleCommand(long id, uint? version, PaymentScheduleInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetPaymentScheduleActiveCommand(long Id, bool Active) : IRequest<PaymentScheduleDetail>;

public sealed record DeletePaymentScheduleCommand(long Id) : IRequest<Unit>;

public sealed record RestorePaymentScheduleCommand(long Id) : IRequest<PaymentScheduleDetail>;

internal static class PaymentScheduleSupport
{
    public static readonly Error NotFound = Error.NotFound("payment_schedule.not_found", "The payment schedule was not found.");

    public static Error NameTaken() =>
        CommonErrors.ConflictOnField("payment_schedule.name_taken", "name", "Another payment schedule already has this name.");

    public static Error ShortNameTaken() =>
        CommonErrors.ConflictOnField("payment_schedule.short_name_taken", "shortName", "Another payment schedule already has this short name.");

    public static readonly Error InUse = Error.Conflict("payment_schedule.in_use", "Customers or suppliers use this payment schedule. Make it inactive instead of deleting it.");

    /// <summary>A row without the name of its branch, which is filled in afterwards.</summary>
    public static readonly Expression<Func<PaymentSchedule, PaymentScheduleDetail>> RowOf = schedule => new PaymentScheduleDetail(
        schedule.Id,
        schedule.Name,
        schedule.ShortName,
        schedule.Days,
        schedule.IsActive,
        schedule.IsDeleted,
        schedule.BranchId,
        string.Empty,
        EF.Property<uint>(schedule, OperationsReads.VersionColumn));

    public static async Task<PaymentScheduleDetail> DetailAsync(IAdministrationDb db, PaymentSchedule schedule, CancellationToken cancellationToken)
    {
        var branches = await db.BranchNamesAsync([schedule.BranchId], cancellationToken);
        return new PaymentScheduleDetail(
            schedule.Id,
            schedule.Name,
            schedule.ShortName,
            schedule.Days,
            schedule.IsActive,
            schedule.IsDeleted,
            schedule.BranchId,
            branches.GetValueOrDefault(schedule.BranchId, string.Empty),
            db.VersionOf(schedule));
    }

    public static async Task<Error?> TakenAsync(BranchReach reach, PaymentSchedule schedule, long branchId, CancellationToken cancellationToken)
    {
        var id = schedule.Id;
        var name = schedule.NormalizedName;
        var shortName = schedule.NormalizedShortName;
        var others = (await reach.NamesakesAsync<PaymentSchedule>(branchId, cancellationToken)).Where(other => other.Id != id);

        if (await others.AnyAsync(other => other.NormalizedName == name, cancellationToken))
        {
            return NameTaken();
        }

        return await others.AnyAsync(other => other.NormalizedShortName == shortName, cancellationToken) ? ShortNameTaken() : null;
    }
}

internal sealed class ListPaymentSchedulesHandler(IAdministrationDb db, BranchReach reach)
    : IHandler<ListPaymentSchedulesQuery, PagedResult<PaymentScheduleDetail>>
{
    public async Task<Result<PagedResult<PaymentScheduleDetail>>> HandleAsync(ListPaymentSchedulesQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (await reach.VisibleAsync<PaymentSchedule>(status == StatusFilter.Deleted, cancellationToken)).AsNoTracking();
        rows = status switch
        {
            StatusFilter.Active => rows.Where(row => row.IsActive),
            StatusFilter.Inactive => rows.Where(row => !row.IsActive),
            StatusFilter.Deleted => rows.Where(row => row.IsDeleted),
            _ => rows,
        };

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(row.ShortName), pattern, ListSupport.LikeEscape));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "name" => rows.OrderedBy(row => SqlText.Lower(row.Name), descending),
            "shortname" => rows.OrderedBy(row => SqlText.Lower(row.ShortName), descending),
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => row.Days, descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => row.Days, descending),
            _ => rows.OrderedBy(row => row.Days, descending),
        };

        var page = await ListSupport.PageAsync(ordered.Select(PaymentScheduleSupport.RowOf), query.Page, cancellationToken);
        var branches = await db.BranchNamesAsync(page.Items.Select(item => item.BranchId), cancellationToken);
        var items = page.Items.Select(item => item with { BranchName = branches.GetValueOrDefault(item.BranchId, string.Empty) }).ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class ListPaymentScheduleOptionsHandler(BranchReach reach)
    : IHandler<ListPaymentScheduleOptionsQuery, IReadOnlyList<PaymentScheduleOption>>
{
    public async Task<Result<IReadOnlyList<PaymentScheduleOption>>> HandleAsync(ListPaymentScheduleOptionsQuery query, CancellationToken cancellationToken) =>
        await (await reach.VisibleAsync<PaymentSchedule>(false, cancellationToken)).AsNoTracking()
            .Where(row => row.IsActive)
            .OrderBy(row => row.Days).ThenBy(row => row.Name)
            .Select(row => new PaymentScheduleOption(row.Id, row.Name, row.ShortName, row.Days))
            .ToListAsync(cancellationToken);
}

internal sealed class GetPaymentScheduleHandler(IAdministrationDb db, BranchReach reach) : IHandler<GetPaymentScheduleQuery, PaymentScheduleDetail>
{
    public async Task<Result<PaymentScheduleDetail>> HandleAsync(GetPaymentScheduleQuery query, CancellationToken cancellationToken)
    {
        var row = await (await reach.VisibleAsync<PaymentSchedule>(query.IncludeDeleted, cancellationToken)).AsNoTracking()
            .Where(candidate => candidate.Id == query.Id)
            .Select(PaymentScheduleSupport.RowOf)
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return PaymentScheduleSupport.NotFound;
        }

        var branches = await db.BranchNamesAsync([row.BranchId], cancellationToken);
        return row with { BranchName = branches.GetValueOrDefault(row.BranchId, string.Empty) };
    }
}

internal sealed class CreatePaymentScheduleHandler(IAdministrationDb db, BranchReach reach) : IHandler<CreatePaymentScheduleCommand, PaymentScheduleDetail>
{
    public async Task<Result<PaymentScheduleDetail>> HandleAsync(CreatePaymentScheduleCommand command, CancellationToken cancellationToken)
    {
        if (reach.SelectedBranch is not { } branchId)
        {
            return OperationsErrors.BranchRequired;
        }

        var schedule = PaymentSchedule.Create(command.Name!, command.ShortName!, command.Days!.Value, command.IsActive);
        if (await PaymentScheduleSupport.TakenAsync(reach, schedule, branchId, cancellationToken) is { } taken)
        {
            return taken;
        }

        db.PaymentSchedules.Add(schedule);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return PaymentScheduleSupport.NameTaken();
        }

        return await PaymentScheduleSupport.DetailAsync(db, schedule, cancellationToken);
    }
}

internal sealed class UpdatePaymentScheduleHandler(IAdministrationDb db, BranchReach reach) : IHandler<UpdatePaymentScheduleCommand, PaymentScheduleDetail>
{
    public async Task<Result<PaymentScheduleDetail>> HandleAsync(UpdatePaymentScheduleCommand command, CancellationToken cancellationToken)
    {
        var schedule = await (await reach.VisibleAsync<PaymentSchedule>(false, cancellationToken))
            .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (schedule is null)
        {
            return PaymentScheduleSupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(schedule) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(schedule, version);
        await reach.PrepareWriteAsync<PaymentSchedule>(cancellationToken);

        schedule.Update(command.Name!, command.ShortName!, command.Days!.Value);
        if (await PaymentScheduleSupport.TakenAsync(reach, schedule, schedule.BranchId, cancellationToken) is { } taken)
        {
            return taken;
        }

        _ = command.IsActive ? schedule.Activate() : schedule.Deactivate();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return PaymentScheduleSupport.NameTaken();
        }

        return await PaymentScheduleSupport.DetailAsync(db, schedule, cancellationToken);
    }
}

internal sealed class SetPaymentScheduleActiveHandler(IAdministrationDb db, BranchReach reach) : IHandler<SetPaymentScheduleActiveCommand, PaymentScheduleDetail>
{
    public Task<Result<PaymentScheduleDetail>> HandleAsync(SetPaymentScheduleActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<PaymentScheduleDetail>(db, async () =>
        {
            var schedule = await (await reach.VisibleAsync<PaymentSchedule>(false, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (schedule is null)
            {
                return PaymentScheduleSupport.NotFound;
            }

            await reach.PrepareWriteAsync<PaymentSchedule>(cancellationToken);
            _ = command.Active ? schedule.Activate() : schedule.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return await PaymentScheduleSupport.DetailAsync(db, schedule, cancellationToken);
        });
}

internal sealed class DeletePaymentScheduleHandler(IAdministrationDb db, BranchReach reach) : IHandler<DeletePaymentScheduleCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeletePaymentScheduleCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var schedule = await (await reach.VisibleAsync<PaymentSchedule>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (schedule is null)
            {
                return PaymentScheduleSupport.NotFound;
            }

            if (!schedule.IsDeleted)
            {
                var id = schedule.Id;
                if (await db.AcrossBranches<Customer>().AnyAsync(customer => customer.PaymentScheduleId == id, cancellationToken)
                    || await db.AcrossBranches<Supplier>().AnyAsync(supplier => supplier.PaymentScheduleId == id, cancellationToken))
                {
                    return PaymentScheduleSupport.InUse;
                }

                await reach.PrepareWriteAsync<PaymentSchedule>(cancellationToken);
                db.PaymentSchedules.Remove(schedule);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestorePaymentScheduleHandler(IAdministrationDb db, BranchReach reach) : IHandler<RestorePaymentScheduleCommand, PaymentScheduleDetail>
{
    public Task<Result<PaymentScheduleDetail>> HandleAsync(RestorePaymentScheduleCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<PaymentScheduleDetail>(db, async () =>
        {
            var schedule = await (await reach.VisibleAsync<PaymentSchedule>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (schedule is null)
            {
                return PaymentScheduleSupport.NotFound;
            }

            if (schedule.IsDeleted)
            {
                await reach.PrepareWriteAsync<PaymentSchedule>(cancellationToken);
                if (await PaymentScheduleSupport.TakenAsync(reach, schedule, schedule.BranchId, cancellationToken) is { } taken)
                {
                    return taken;
                }

                var restored = schedule.Restore();
                if (restored.IsFailure)
                {
                    return restored.Error;
                }

                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
                {
                    return PaymentScheduleSupport.NameTaken();
                }
            }

            return await PaymentScheduleSupport.DetailAsync(db, schedule, cancellationToken);
        });
}

internal abstract class PaymentScheduleInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : PaymentScheduleInput
{
    protected PaymentScheduleInputValidator()
    {
        RuleFor(schedule => schedule.Name).Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the name.")
            .Must(name => OrgText.CleanRequired(name).Length <= PaymentSchedule.MaxName).WithMessage($"The name can have at most {PaymentSchedule.MaxName} characters.");

        RuleFor(schedule => schedule.ShortName).Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the short name.")
            .Must(name => OrgText.CleanRequired(name).Length <= PaymentSchedule.MaxShortName).WithMessage($"The short name can have at most {PaymentSchedule.MaxShortName} characters.");

        RuleFor(schedule => schedule.Days).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Enter the number of days.")
            .InclusiveBetween(0, PaymentSchedule.MaxDays).WithMessage($"The days are between 0 and {PaymentSchedule.MaxDays}.");
    }
}

internal sealed class CreatePaymentScheduleCommandValidator : PaymentScheduleInputValidator<CreatePaymentScheduleCommand>;

internal sealed class UpdatePaymentScheduleCommandValidator : PaymentScheduleInputValidator<UpdatePaymentScheduleCommand>
{
    public UpdatePaymentScheduleCommandValidator() =>
        RuleFor(schedule => schedule.Version).NotNull().WithMessage("Send the version of the payment schedule you are changing.");
}

internal sealed class ListPaymentSchedulesQueryValidator : AbstractValidator<ListPaymentSchedulesQuery>
{
    public ListPaymentSchedulesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
