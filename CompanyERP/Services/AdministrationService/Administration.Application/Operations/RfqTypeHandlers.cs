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

/// <summary>An RFQ type, as a row of the list and as one record.</summary>
public sealed record RfqTypeDetail(long Id, string Code, string Name, string? Description, bool IsActive, bool IsDeleted, uint Version);

/// <summary>An RFQ type as a dropdown needs it.</summary>
public sealed record RfqTypeOption(long Id, string Code, string Name);

public record RfqTypeInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public string? Description { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateRfqTypeInput : RfqTypeInput
{
    public uint? Version { get; init; }
}

public sealed record ListRfqTypesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<RfqTypeDetail>>;

public sealed record ListRfqTypeOptionsQuery : IQuery<IReadOnlyList<RfqTypeOption>>;

public sealed record GetRfqTypeQuery(long Id, bool IncludeDeleted = false) : IQuery<RfqTypeDetail>;

public sealed record CreateRfqTypeCommand : RfqTypeInput, ICommand<RfqTypeDetail>
{
    public CreateRfqTypeCommand(RfqTypeInput input)
        : base(input)
    {
    }
}

public sealed record UpdateRfqTypeCommand : RfqTypeInput, ICommand<RfqTypeDetail>
{
    public UpdateRfqTypeCommand(long id, uint? version, RfqTypeInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetRfqTypeActiveCommand(long Id, bool Active) : IRequest<RfqTypeDetail>;

public sealed record DeleteRfqTypeCommand(long Id) : IRequest<Unit>;

public sealed record RestoreRfqTypeCommand(long Id) : IRequest<RfqTypeDetail>;

internal static class RfqTypeSupport
{
    public static readonly Error NotFound = Error.NotFound("rfq_type.not_found", "The RFQ type was not found.");

    public static Error CodeTaken() =>
        CommonErrors.ConflictOnField("rfq_type.code_taken", "code", "Another RFQ type already has this code.");

    public static Error NameTaken() =>
        CommonErrors.ConflictOnField("rfq_type.name_taken", "name", "Another RFQ type already has this name.");

    public static readonly Error InUse = Error.Conflict("rfq_type.in_use", "RFQs use this type. Make it inactive instead of deleting it.");

    public static RfqTypeDetail Row(RfqType type, uint version) =>
        new(type.Id, type.Code, type.Name, type.Description, type.IsActive, type.IsDeleted, version);

    /// <summary>Whether another live type already has the code or the name. Deleted types keep their rows but are not looked at.</summary>
    public static async Task<Error?> TakenAsync(IAdministrationDb db, RfqType type, CancellationToken cancellationToken)
    {
        var id = type.Id;
        var code = type.NormalizedCode;
        var name = type.NormalizedName;
        var others = db.RfqTypes.Where(other => other.Id != id);

        if (await others.AnyAsync(other => other.NormalizedCode == code, cancellationToken))
        {
            return CodeTaken();
        }

        return await others.AnyAsync(other => other.NormalizedName == name, cancellationToken) ? NameTaken() : null;
    }
}

internal sealed class ListRfqTypesHandler(IAdministrationDb db) : IHandler<ListRfqTypesQuery, PagedResult<RfqTypeDetail>>
{
    public async Task<Result<PagedResult<RfqTypeDetail>>> HandleAsync(ListRfqTypesQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (status == StatusFilter.Deleted ? db.RfqTypesIncludingDeleted() : db.RfqTypes).AsNoTracking();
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
            ordered.Select(row => new RfqTypeDetail(row.Id, row.Code, row.Name, row.Description, row.IsActive, row.IsDeleted, EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);
        return PagedResult.Create(page.Items, query.Page, page.TotalCount);
    }
}

internal sealed class ListRfqTypeOptionsHandler(IAdministrationDb db) : IHandler<ListRfqTypeOptionsQuery, IReadOnlyList<RfqTypeOption>>
{
    public async Task<Result<IReadOnlyList<RfqTypeOption>>> HandleAsync(ListRfqTypeOptionsQuery query, CancellationToken cancellationToken) =>
        await db.RfqTypes.AsNoTracking()
            .Where(row => row.IsActive)
            .OrderBy(row => row.NormalizedCode)
            .Select(row => new RfqTypeOption(row.Id, row.Code, row.Name))
            .ToListAsync(cancellationToken);
}

internal sealed class GetRfqTypeHandler(IAdministrationDb db) : IHandler<GetRfqTypeQuery, RfqTypeDetail>
{
    public async Task<Result<RfqTypeDetail>> HandleAsync(GetRfqTypeQuery query, CancellationToken cancellationToken)
    {
        var rows = (query.IncludeDeleted ? db.RfqTypesIncludingDeleted() : db.RfqTypes).AsNoTracking();
        var row = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new RfqTypeDetail(candidate.Id, candidate.Code, candidate.Name, candidate.Description, candidate.IsActive, candidate.IsDeleted, EF.Property<uint>(candidate, OperationsReads.VersionColumn)))
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? RfqTypeSupport.NotFound : row;
    }
}

internal sealed class CreateRfqTypeHandler(IAdministrationDb db) : IHandler<CreateRfqTypeCommand, RfqTypeDetail>
{
    public async Task<Result<RfqTypeDetail>> HandleAsync(CreateRfqTypeCommand command, CancellationToken cancellationToken)
    {
        var type = RfqType.Create(command.Code!, command.Name!, command.Description, command.IsActive);
        if (await RfqTypeSupport.TakenAsync(db, type, cancellationToken) is { } taken)
        {
            return taken;
        }

        db.RfqTypes.Add(type);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return RfqTypeSupport.CodeTaken();
        }

        return RfqTypeSupport.Row(type, db.VersionOf(type));
    }
}

internal sealed class UpdateRfqTypeHandler(IAdministrationDb db) : IHandler<UpdateRfqTypeCommand, RfqTypeDetail>
{
    public async Task<Result<RfqTypeDetail>> HandleAsync(UpdateRfqTypeCommand command, CancellationToken cancellationToken)
    {
        var type = await db.RfqTypes.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (type is null)
        {
            return RfqTypeSupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(type) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(type, version);

        type.Update(command.Code!, command.Name!, command.Description);
        if (await RfqTypeSupport.TakenAsync(db, type, cancellationToken) is { } taken)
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
            return RfqTypeSupport.CodeTaken();
        }

        return RfqTypeSupport.Row(type, db.VersionOf(type));
    }
}

internal sealed class SetRfqTypeActiveHandler(IAdministrationDb db) : IHandler<SetRfqTypeActiveCommand, RfqTypeDetail>
{
    public Task<Result<RfqTypeDetail>> HandleAsync(SetRfqTypeActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqTypeDetail>(db, async () =>
        {
            var type = await db.RfqTypes.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return RfqTypeSupport.NotFound;
            }

            _ = command.Active ? type.Activate() : type.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return RfqTypeSupport.Row(type, db.VersionOf(type));
        });
}

internal sealed class DeleteRfqTypeHandler(IAdministrationDb db) : IHandler<DeleteRfqTypeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteRfqTypeCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var type = await db.RfqTypesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return RfqTypeSupport.NotFound;
            }

            if (!type.IsDeleted)
            {
                if (await db.UsesRfqTypeAsync(type.Id, cancellationToken))
                {
                    return RfqTypeSupport.InUse;
                }

                db.RfqTypes.Remove(type);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreRfqTypeHandler(IAdministrationDb db) : IHandler<RestoreRfqTypeCommand, RfqTypeDetail>
{
    public Task<Result<RfqTypeDetail>> HandleAsync(RestoreRfqTypeCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<RfqTypeDetail>(db, async () =>
        {
            var type = await db.RfqTypesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return RfqTypeSupport.NotFound;
            }

            if (type.IsDeleted)
            {
                if (await RfqTypeSupport.TakenAsync(db, type, cancellationToken) is { } taken)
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
                    return RfqTypeSupport.CodeTaken();
                }
            }

            return RfqTypeSupport.Row(type, db.VersionOf(type));
        });
}

internal abstract class RfqTypeInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : RfqTypeInput
{
    protected RfqTypeInputValidator()
    {
        RuleFor(type => type.Code).Cascade(CascadeMode.Stop)
            .Must(code => OrgText.CleanRequired(code).Length > 0).WithMessage("Enter the code.")
            .Must(RfqType.IsCode).WithMessage($"The code is 1 to {RfqType.MaxCode} letters, digits, hyphens or underscores, with no spaces.");

        RuleFor(type => type.Name).Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the name.")
            .Must(name => OrgText.CleanRequired(name).Length <= RfqType.MaxName).WithMessage($"The name can have at most {RfqType.MaxName} characters.");

        RuleFor(type => type.Description)
            .Must(description => (OrgText.Clean(description)?.Length ?? 0) <= RfqType.MaxDescription)
            .WithMessage($"The description can have at most {RfqType.MaxDescription} characters.");
    }
}

internal sealed class CreateRfqTypeCommandValidator : RfqTypeInputValidator<CreateRfqTypeCommand>;

internal sealed class UpdateRfqTypeCommandValidator : RfqTypeInputValidator<UpdateRfqTypeCommand>
{
    public UpdateRfqTypeCommandValidator() =>
        RuleFor(type => type.Version).NotNull().WithMessage("Send the version of the RFQ type you are changing.");
}

internal sealed class ListRfqTypesQueryValidator : AbstractValidator<ListRfqTypesQuery>
{
    public ListRfqTypesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
