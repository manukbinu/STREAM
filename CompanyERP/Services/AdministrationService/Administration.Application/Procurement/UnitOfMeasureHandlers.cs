using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>A unit of measure, as a row of the list and as one record.</summary>
public sealed record UnitOfMeasureDetail(long Id, string Code, string Name, IReadOnlyList<string> Aliases, bool IsActive, bool IsDeleted, uint Version);

/// <summary>A unit of measure as a dropdown needs it.</summary>
public sealed record UnitOfMeasureOption(long Id, string Code, string Name);

public record UnitOfMeasureInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    /// <summary>The other names the unit goes by. Left out, the unit keeps the ones it has; an empty list takes them all away.</summary>
    public IReadOnlyList<string>? Aliases { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateUnitOfMeasureInput : UnitOfMeasureInput
{
    public uint? Version { get; init; }
}

public sealed record ListUnitsOfMeasureQuery(PageRequest Page, string? Status) : IQuery<PagedResult<UnitOfMeasureDetail>>;

public sealed record ListUnitOfMeasureOptionsQuery : IQuery<IReadOnlyList<UnitOfMeasureOption>>;

public sealed record GetUnitOfMeasureQuery(long Id, bool IncludeDeleted = false) : IQuery<UnitOfMeasureDetail>;

public sealed record CreateUnitOfMeasureCommand : UnitOfMeasureInput, ICommand<UnitOfMeasureDetail>
{
    public CreateUnitOfMeasureCommand(UnitOfMeasureInput input)
        : base(input)
    {
    }
}

public sealed record UpdateUnitOfMeasureCommand : UnitOfMeasureInput, ICommand<UnitOfMeasureDetail>
{
    public UpdateUnitOfMeasureCommand(long id, uint? version, UnitOfMeasureInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetUnitOfMeasureActiveCommand(long Id, bool Active) : IRequest<UnitOfMeasureDetail>;

public sealed record DeleteUnitOfMeasureCommand(long Id) : IRequest<Unit>;

public sealed record RestoreUnitOfMeasureCommand(long Id) : IRequest<UnitOfMeasureDetail>;

internal sealed record UnitRow(long Id, string Code, string Name, bool IsActive, bool IsDeleted, uint Version);

internal static class UnitOfMeasureSupport
{
    public static readonly Error NotFound = Error.NotFound("unit_of_measure.not_found", "The unit of measure was not found.");

    public static Error CodeTaken() =>
        CommonErrors.ConflictOnField("unit_of_measure.code_taken", "code", "Another unit of measure already has this code, or goes by it as another name.");

    public static Error NameTaken() =>
        CommonErrors.ConflictOnField("unit_of_measure.name_taken", "name", "Another unit of measure already has this name, or goes by it as another name.");

    public static Error AliasTaken() =>
        CommonErrors.ConflictOnField("unit_of_measure.alias_taken", "aliases", "Another unit of measure already has, or goes by, one of these names.");

    public static readonly Error InUse = Error.Conflict("unit_of_measure.in_use", "Items, RFQs or supplier quotations use this unit of measure. Make it inactive instead of deleting it.");

    public static async Task<UnitOfMeasureDetail> DetailAsync(IAdministrationDb db, UnitOfMeasure unit, CancellationToken cancellationToken)
    {
        var aliases = await db.UnitAliasesAsync([unit.Id], cancellationToken);
        return new UnitOfMeasureDetail(unit.Id, unit.Code, unit.Name, aliases.GetValueOrDefault(unit.Id, []), unit.IsActive, unit.IsDeleted, db.VersionOf(unit));
    }

    /// <summary>The names the unit may be found by that are not its own: tidied, each once, without its code or its name.</summary>
    public static IReadOnlyList<string> OtherNames(UnitOfMeasure unit, IEnumerable<string>? typed) =>
        [.. ProcurementText.TidyAliases(typed).Where(alias => ProcurementText.Normalize(alias) is var key && key != unit.NormalizedCode && key != unit.NormalizedName)];

    /// <summary>
    /// Whether another live unit already goes by the code, the name or one of the other names: a unit is found by any of them, so each must find one unit. Units that are
    /// deleted keep their rows but are not looked at.
    /// </summary>
    public static async Task<Error?> TakenAsync(IAdministrationDb db, UnitOfMeasure unit, IReadOnlyList<string> otherNames, CancellationToken cancellationToken)
    {
        var id = unit.Id;
        var code = unit.NormalizedCode;
        var name = unit.NormalizedName;
        var keys = otherNames.Select(ProcurementText.Normalize).ToList();

        var others = db.UnitsOfMeasure.Where(other => other.Id != id);
        var theirNames = db.UnitAliases.Where(alias => alias.UnitOfMeasureId != id && others.Any(other => other.Id == alias.UnitOfMeasureId));

        if (await others.AnyAsync(other => other.NormalizedCode == code, cancellationToken) || await theirNames.AnyAsync(alias => alias.NormalizedAlias == code, cancellationToken))
        {
            return CodeTaken();
        }

        if (await others.AnyAsync(other => other.NormalizedName == name, cancellationToken) || await theirNames.AnyAsync(alias => alias.NormalizedAlias == name, cancellationToken))
        {
            return NameTaken();
        }

        if (keys.Count > 0
            && (await others.AnyAsync(other => keys.Contains(other.NormalizedCode) || keys.Contains(other.NormalizedName), cancellationToken)
                || await theirNames.AnyAsync(alias => keys.Contains(alias.NormalizedAlias), cancellationToken)))
        {
            return AliasTaken();
        }

        return null;
    }

    /// <summary>Makes the unit's other names what the form says. Does not save.</summary>
    public static async Task<RelatedChange?> ApplyAliasesAsync(IAdministrationDb db, UnitOfMeasure unit, IReadOnlyList<string> wanted, CancellationToken cancellationToken)
    {
        var id = unit.Id;
        var held = await db.UnitAliases.Where(alias => alias.UnitOfMeasureId == id).OrderBy(alias => alias.Alias).ToListAsync(cancellationToken);
        return ProcurementReads.SyncAliases(held, wanted, alias => alias.Alias, alias => db.UnitAliases.Remove(alias), alias => db.UnitAliases.Add(UnitAlias.Create(unit, alias)));
    }
}

internal sealed class ListUnitsOfMeasureHandler(IAdministrationDb db) : IHandler<ListUnitsOfMeasureQuery, PagedResult<UnitOfMeasureDetail>>
{
    public async Task<Result<PagedResult<UnitOfMeasureDetail>>> HandleAsync(ListUnitsOfMeasureQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (status == StatusFilter.Deleted ? db.UnitsOfMeasureIncludingDeleted() : db.UnitsOfMeasure).AsNoTracking();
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
            var names = db.UnitAliases.Where(alias => !alias.IsDeleted);
            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape)
                || names.Any(alias => alias.UnitOfMeasureId == row.Id && EF.Functions.Like(SqlText.Lower(alias.Alias), pattern, ListSupport.LikeEscape)));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "name" => rows.OrderedBy(row => SqlText.Lower(row.Name), descending),
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => row.NormalizedCode, descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => row.NormalizedCode, descending),
            _ => rows.OrderedBy(row => row.NormalizedCode, descending),
        };

        var page = await ListSupport.PageAsync(
            ordered.Select(row => new UnitRow(row.Id, row.Code, row.Name, row.IsActive, row.IsDeleted, EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);
        var aliases = await db.UnitAliasesAsync(page.Items.Select(item => item.Id), cancellationToken);
        var items = page.Items
            .Select(item => new UnitOfMeasureDetail(item.Id, item.Code, item.Name, aliases.GetValueOrDefault(item.Id, []), item.IsActive, item.IsDeleted, item.Version))
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class ListUnitOfMeasureOptionsHandler(IAdministrationDb db) : IHandler<ListUnitOfMeasureOptionsQuery, IReadOnlyList<UnitOfMeasureOption>>
{
    public async Task<Result<IReadOnlyList<UnitOfMeasureOption>>> HandleAsync(ListUnitOfMeasureOptionsQuery query, CancellationToken cancellationToken) =>
        await db.UnitsOfMeasure.AsNoTracking()
            .Where(row => row.IsActive)
            .OrderBy(row => row.NormalizedCode)
            .Select(row => new UnitOfMeasureOption(row.Id, row.Code, row.Name))
            .ToListAsync(cancellationToken);
}

internal sealed class GetUnitOfMeasureHandler(IAdministrationDb db) : IHandler<GetUnitOfMeasureQuery, UnitOfMeasureDetail>
{
    public async Task<Result<UnitOfMeasureDetail>> HandleAsync(GetUnitOfMeasureQuery query, CancellationToken cancellationToken)
    {
        var rows = (query.IncludeDeleted ? db.UnitsOfMeasureIncludingDeleted() : db.UnitsOfMeasure).AsNoTracking();
        var row = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new UnitRow(candidate.Id, candidate.Code, candidate.Name, candidate.IsActive, candidate.IsDeleted, EF.Property<uint>(candidate, OperationsReads.VersionColumn)))
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return UnitOfMeasureSupport.NotFound;
        }

        var aliases = await db.UnitAliasesAsync([row.Id], cancellationToken);
        return new UnitOfMeasureDetail(row.Id, row.Code, row.Name, aliases.GetValueOrDefault(row.Id, []), row.IsActive, row.IsDeleted, row.Version);
    }
}

internal sealed class CreateUnitOfMeasureHandler(IAdministrationDb db) : IHandler<CreateUnitOfMeasureCommand, UnitOfMeasureDetail>
{
    public async Task<Result<UnitOfMeasureDetail>> HandleAsync(CreateUnitOfMeasureCommand command, CancellationToken cancellationToken)
    {
        var unit = UnitOfMeasure.Create(command.Code!, command.Name!, command.IsActive);
        var otherNames = UnitOfMeasureSupport.OtherNames(unit, command.Aliases);
        if (await UnitOfMeasureSupport.TakenAsync(db, unit, otherNames, cancellationToken) is { } taken)
        {
            return taken;
        }

        db.UnitsOfMeasure.Add(unit);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return UnitOfMeasureSupport.CodeTaken();
        }

        // The unit has its company now, which the rows that belong to it take. Both saves are one transaction.
        if (await UnitOfMeasureSupport.ApplyAliasesAsync(db, unit, otherNames, cancellationToken) is { } added)
        {
            unit.RecordRelatedChange($"Added the other names of Unit of measure '{unit.Name}'", null, added.After);
            await db.SaveChangesAsync(cancellationToken);
        }

        return await UnitOfMeasureSupport.DetailAsync(db, unit, cancellationToken);
    }
}

internal sealed class UpdateUnitOfMeasureHandler(IAdministrationDb db) : IHandler<UpdateUnitOfMeasureCommand, UnitOfMeasureDetail>
{
    public async Task<Result<UnitOfMeasureDetail>> HandleAsync(UpdateUnitOfMeasureCommand command, CancellationToken cancellationToken)
    {
        var unit = await db.UnitsOfMeasure.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (unit is null)
        {
            return UnitOfMeasureSupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(unit) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(unit, version);

        unit.Update(command.Code!, command.Name!);
        var id = unit.Id;
        var held = await db.UnitAliases.AsNoTracking().Where(alias => alias.UnitOfMeasureId == id).Select(alias => alias.Alias).ToListAsync(cancellationToken);
        var otherNames = UnitOfMeasureSupport.OtherNames(unit, command.Aliases ?? held);
        if (await UnitOfMeasureSupport.TakenAsync(db, unit, otherNames, cancellationToken) is { } taken)
        {
            return taken;
        }

        _ = command.IsActive ? unit.Activate() : unit.Deactivate();

        if (command.Aliases is not null && await UnitOfMeasureSupport.ApplyAliasesAsync(db, unit, otherNames, cancellationToken) is { } changed)
        {
            unit.RecordRelatedChange($"Updated the other names of Unit of measure '{unit.Name}'", changed.Before, changed.After);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return UnitOfMeasureSupport.CodeTaken();
        }

        return await UnitOfMeasureSupport.DetailAsync(db, unit, cancellationToken);
    }
}

internal sealed class SetUnitOfMeasureActiveHandler(IAdministrationDb db) : IHandler<SetUnitOfMeasureActiveCommand, UnitOfMeasureDetail>
{
    public Task<Result<UnitOfMeasureDetail>> HandleAsync(SetUnitOfMeasureActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<UnitOfMeasureDetail>(db, async () =>
        {
            var unit = await db.UnitsOfMeasure.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (unit is null)
            {
                return UnitOfMeasureSupport.NotFound;
            }

            _ = command.Active ? unit.Activate() : unit.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return await UnitOfMeasureSupport.DetailAsync(db, unit, cancellationToken);
        });
}

internal sealed class DeleteUnitOfMeasureHandler(IAdministrationDb db) : IHandler<DeleteUnitOfMeasureCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteUnitOfMeasureCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var unit = await db.UnitsOfMeasureIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (unit is null)
            {
                return UnitOfMeasureSupport.NotFound;
            }

            if (!unit.IsDeleted)
            {
                var id = unit.Id;
                if (await db.Items.AnyAsync(item => item.UnitId == id, cancellationToken) || await db.UsesUnitAsync(id, cancellationToken))
                {
                    return UnitOfMeasureSupport.InUse;
                }

                db.UnitsOfMeasure.Remove(unit);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreUnitOfMeasureHandler(IAdministrationDb db) : IHandler<RestoreUnitOfMeasureCommand, UnitOfMeasureDetail>
{
    public Task<Result<UnitOfMeasureDetail>> HandleAsync(RestoreUnitOfMeasureCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<UnitOfMeasureDetail>(db, async () =>
        {
            var unit = await db.UnitsOfMeasureIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (unit is null)
            {
                return UnitOfMeasureSupport.NotFound;
            }

            if (unit.IsDeleted)
            {
                var id = unit.Id;
                var held = await db.UnitAliases.AsNoTracking().Where(alias => alias.UnitOfMeasureId == id).Select(alias => alias.Alias).ToListAsync(cancellationToken);
                if (await UnitOfMeasureSupport.TakenAsync(db, unit, UnitOfMeasureSupport.OtherNames(unit, held), cancellationToken) is { } taken)
                {
                    return taken;
                }

                var restored = unit.Restore();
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
                    return UnitOfMeasureSupport.CodeTaken();
                }
            }

            return await UnitOfMeasureSupport.DetailAsync(db, unit, cancellationToken);
        });
}

internal abstract class UnitOfMeasureInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : UnitOfMeasureInput
{
    protected UnitOfMeasureInputValidator()
    {
        RuleFor(unit => unit.Code).Cascade(CascadeMode.Stop)
            .Must(code => OrgText.CleanRequired(code).Length > 0).WithMessage("Enter the code.")
            .Must(UnitOfMeasure.IsCode).WithMessage($"The code is 1 to {UnitOfMeasure.MaxCode} letters, digits, hyphens or underscores, with no spaces.");

        RuleFor(unit => unit.Name).Cascade(CascadeMode.Stop)
            .Must(name => ProcurementText.TidyRequired(name).Length > 0).WithMessage("Enter the name.")
            .Must(name => ProcurementText.TidyRequired(name).Length <= UnitOfMeasure.MaxName).WithMessage($"The name can have at most {UnitOfMeasure.MaxName} characters.");

        RuleFor(unit => unit.Aliases)
            .Must(aliases => aliases is null || aliases.Count <= ProcurementText.MaxAliases)
            .WithMessage($"A unit of measure can have at most {ProcurementText.MaxAliases} other names.");
        RuleForEach(unit => unit.Aliases)
            .Must(alias => ProcurementText.TidyRequired(alias).Length <= ProcurementText.MaxAlias)
            .WithMessage($"A name can have at most {ProcurementText.MaxAlias} characters.");
    }
}

internal sealed class CreateUnitOfMeasureCommandValidator : UnitOfMeasureInputValidator<CreateUnitOfMeasureCommand>;

internal sealed class UpdateUnitOfMeasureCommandValidator : UnitOfMeasureInputValidator<UpdateUnitOfMeasureCommand>
{
    public UpdateUnitOfMeasureCommandValidator() =>
        RuleFor(unit => unit.Version).NotNull().WithMessage("Send the version of the unit of measure you are changing.");
}

internal sealed class ListUnitsOfMeasureQueryValidator : AbstractValidator<ListUnitsOfMeasureQuery>
{
    public ListUnitsOfMeasureQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
