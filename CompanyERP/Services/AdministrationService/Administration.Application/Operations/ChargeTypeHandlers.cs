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

/// <summary>A charge type, as a row of the list and as one record.</summary>
public sealed record ChargeTypeDetail(long Id, string Code, string Name, string? Description, bool IsActive, bool IsDeleted, uint Version);

/// <summary>A charge type as a dropdown needs it.</summary>
public sealed record ChargeTypeOption(long Id, string Code, string Name);

public record ChargeTypeInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public string? Description { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateChargeTypeInput : ChargeTypeInput
{
    public uint? Version { get; init; }
}

public sealed record ListChargeTypesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<ChargeTypeDetail>>;

public sealed record ListChargeTypeOptionsQuery : IQuery<IReadOnlyList<ChargeTypeOption>>;

public sealed record GetChargeTypeQuery(long Id, bool IncludeDeleted = false) : IQuery<ChargeTypeDetail>;

public sealed record CreateChargeTypeCommand : ChargeTypeInput, ICommand<ChargeTypeDetail>
{
    public CreateChargeTypeCommand(ChargeTypeInput input)
        : base(input)
    {
    }
}

public sealed record UpdateChargeTypeCommand : ChargeTypeInput, ICommand<ChargeTypeDetail>
{
    public UpdateChargeTypeCommand(long id, uint? version, ChargeTypeInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetChargeTypeActiveCommand(long Id, bool Active) : IRequest<ChargeTypeDetail>;

public sealed record DeleteChargeTypeCommand(long Id) : IRequest<Unit>;

public sealed record RestoreChargeTypeCommand(long Id) : IRequest<ChargeTypeDetail>;

internal static class ChargeTypeSupport
{
    public static readonly Error NotFound = Error.NotFound("charge_type.not_found", "The charge type was not found.");

    public static Error CodeTaken() =>
        CommonErrors.ConflictOnField("charge_type.code_taken", "code", "Another charge type already has this code.");

    public static Error NameTaken() =>
        CommonErrors.ConflictOnField("charge_type.name_taken", "name", "Another charge type already has this name.");

    public static readonly Error InUse = Error.Conflict("charge_type.in_use", "Cost sheets use this type. Make it inactive instead of deleting it.");

    public static ChargeTypeDetail Row(ChargeType type, uint version) =>
        new(type.Id, type.Code, type.Name, type.Description, type.IsActive, type.IsDeleted, version);

    /// <summary>Whether another live type already has the code or the name. Deleted types keep their rows but are not looked at.</summary>
    public static async Task<Error?> TakenAsync(IAdministrationDb db, ChargeType type, CancellationToken cancellationToken)
    {
        var id = type.Id;
        var code = type.NormalizedCode;
        var name = type.NormalizedName;
        var others = db.ChargeTypes.Where(other => other.Id != id);

        if (await others.AnyAsync(other => other.NormalizedCode == code, cancellationToken))
        {
            return CodeTaken();
        }

        return await others.AnyAsync(other => other.NormalizedName == name, cancellationToken) ? NameTaken() : null;
    }
}

internal sealed class ListChargeTypesHandler(IAdministrationDb db) : IHandler<ListChargeTypesQuery, PagedResult<ChargeTypeDetail>>
{
    public async Task<Result<PagedResult<ChargeTypeDetail>>> HandleAsync(ListChargeTypesQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (status == StatusFilter.Deleted ? db.ChargeTypesIncludingDeleted() : db.ChargeTypes).AsNoTracking();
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
                EF.Functions.Like(SqlText.Lower(row.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape)
                || (row.Description != null && EF.Functions.Like(SqlText.Lower(row.Description), pattern, ListSupport.LikeEscape)));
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
            ordered.Select(row => new ChargeTypeDetail(row.Id, row.Code, row.Name, row.Description, row.IsActive, row.IsDeleted, EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);
        return PagedResult.Create(page.Items, query.Page, page.TotalCount);
    }
}

internal sealed class ListChargeTypeOptionsHandler(IAdministrationDb db) : IHandler<ListChargeTypeOptionsQuery, IReadOnlyList<ChargeTypeOption>>
{
    public async Task<Result<IReadOnlyList<ChargeTypeOption>>> HandleAsync(ListChargeTypeOptionsQuery query, CancellationToken cancellationToken) =>
        await db.ChargeTypes.AsNoTracking()
            .Where(row => row.IsActive)
            .OrderBy(row => row.NormalizedCode)
            .Select(row => new ChargeTypeOption(row.Id, row.Code, row.Name))
            .ToListAsync(cancellationToken);
}

internal sealed class GetChargeTypeHandler(IAdministrationDb db) : IHandler<GetChargeTypeQuery, ChargeTypeDetail>
{
    public async Task<Result<ChargeTypeDetail>> HandleAsync(GetChargeTypeQuery query, CancellationToken cancellationToken)
    {
        var rows = (query.IncludeDeleted ? db.ChargeTypesIncludingDeleted() : db.ChargeTypes).AsNoTracking();
        var row = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new ChargeTypeDetail(candidate.Id, candidate.Code, candidate.Name, candidate.Description, candidate.IsActive, candidate.IsDeleted, EF.Property<uint>(candidate, OperationsReads.VersionColumn)))
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? ChargeTypeSupport.NotFound : row;
    }
}

internal sealed class CreateChargeTypeHandler(IAdministrationDb db) : IHandler<CreateChargeTypeCommand, ChargeTypeDetail>
{
    public async Task<Result<ChargeTypeDetail>> HandleAsync(CreateChargeTypeCommand command, CancellationToken cancellationToken)
    {
        var type = ChargeType.Create(command.Code!, command.Name!, command.Description, command.IsActive);
        if (await ChargeTypeSupport.TakenAsync(db, type, cancellationToken) is { } taken)
        {
            return taken;
        }

        db.ChargeTypes.Add(type);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ChargeTypeSupport.CodeTaken();
        }

        return ChargeTypeSupport.Row(type, db.VersionOf(type));
    }
}

internal sealed class UpdateChargeTypeHandler(IAdministrationDb db) : IHandler<UpdateChargeTypeCommand, ChargeTypeDetail>
{
    public async Task<Result<ChargeTypeDetail>> HandleAsync(UpdateChargeTypeCommand command, CancellationToken cancellationToken)
    {
        var type = await db.ChargeTypes.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (type is null)
        {
            return ChargeTypeSupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(type) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(type, version);

        type.Update(command.Code!, command.Name!, command.Description);
        if (await ChargeTypeSupport.TakenAsync(db, type, cancellationToken) is { } taken)
        {
            return taken;
        }

        _ = command.IsActive ? type.Activate() : type.Deactivate();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ChargeTypeSupport.CodeTaken();
        }

        return ChargeTypeSupport.Row(type, db.VersionOf(type));
    }
}

internal sealed class SetChargeTypeActiveHandler(IAdministrationDb db) : IHandler<SetChargeTypeActiveCommand, ChargeTypeDetail>
{
    public Task<Result<ChargeTypeDetail>> HandleAsync(SetChargeTypeActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ChargeTypeDetail>(db, async () =>
        {
            var type = await db.ChargeTypes.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return ChargeTypeSupport.NotFound;
            }

            _ = command.Active ? type.Activate() : type.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return ChargeTypeSupport.Row(type, db.VersionOf(type));
        });
}

internal sealed class DeleteChargeTypeHandler(IAdministrationDb db) : IHandler<DeleteChargeTypeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteChargeTypeCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var type = await db.ChargeTypesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return ChargeTypeSupport.NotFound;
            }

            if (!type.IsDeleted)
            {
                if (await db.UsesChargeTypeAsync(type.Id, cancellationToken))
                {
                    return ChargeTypeSupport.InUse;
                }

                db.ChargeTypes.Remove(type);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreChargeTypeHandler(IAdministrationDb db) : IHandler<RestoreChargeTypeCommand, ChargeTypeDetail>
{
    public Task<Result<ChargeTypeDetail>> HandleAsync(RestoreChargeTypeCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ChargeTypeDetail>(db, async () =>
        {
            var type = await db.ChargeTypesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return ChargeTypeSupport.NotFound;
            }

            if (type.IsDeleted)
            {
                if (await ChargeTypeSupport.TakenAsync(db, type, cancellationToken) is { } taken)
                {
                    return taken;
                }

                var restored = type.Restore();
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
                    return ChargeTypeSupport.CodeTaken();
                }
            }

            return ChargeTypeSupport.Row(type, db.VersionOf(type));
        });
}

internal abstract class ChargeTypeInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : ChargeTypeInput
{
    protected ChargeTypeInputValidator()
    {
        RuleFor(type => type.Code).Cascade(CascadeMode.Stop)
            .Must(code => OrgText.CleanRequired(code).Length > 0).WithMessage("Enter the code.")
            .Must(ChargeType.IsCode).WithMessage($"The code is 1 to {ChargeType.MaxCode} letters, digits, hyphens or underscores, with no spaces.");

        RuleFor(type => type.Name).Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the name.")
            .Must(name => OrgText.CleanRequired(name).Length <= ChargeType.MaxName).WithMessage($"The name can have at most {ChargeType.MaxName} characters.");

        RuleFor(type => type.Description)
            .Must(description => (OrgText.Clean(description)?.Length ?? 0) <= ChargeType.MaxDescription)
            .WithMessage($"The description can have at most {ChargeType.MaxDescription} characters.");
    }
}

internal sealed class CreateChargeTypeCommandValidator : ChargeTypeInputValidator<CreateChargeTypeCommand>;

internal sealed class UpdateChargeTypeCommandValidator : ChargeTypeInputValidator<UpdateChargeTypeCommand>
{
    public UpdateChargeTypeCommandValidator() =>
        RuleFor(type => type.Version).NotNull().WithMessage("Send the version of the charge type you are changing.");
}

internal sealed class ListChargeTypesQueryValidator : AbstractValidator<ListChargeTypesQuery>
{
    public ListChargeTypesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
