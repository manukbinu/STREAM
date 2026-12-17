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

/// <summary>A supplier category, as a row of the list and as one record.</summary>
public sealed record SupplierCategoryDetail(long Id, string Code, string Name, string? Remarks, bool IsActive, bool IsDeleted, uint Version);

/// <summary>A supplier category as a dropdown needs it. <c>IsManufacturer</c> says it is the company's Manufacturer category (docs/adr/0063), which a screen must not guess from its code.</summary>
public sealed record SupplierCategoryOption(long Id, string Code, string Name, bool IsManufacturer);

public record SupplierCategoryInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public string? Remarks { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateSupplierCategoryInput : SupplierCategoryInput
{
    public uint? Version { get; init; }
}

public sealed record ListSupplierCategoriesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<SupplierCategoryDetail>>;

public sealed record ListSupplierCategoryOptionsQuery : IQuery<IReadOnlyList<SupplierCategoryOption>>;

public sealed record GetSupplierCategoryQuery(long Id, bool IncludeDeleted = false) : IQuery<SupplierCategoryDetail>;

public sealed record CreateSupplierCategoryCommand : SupplierCategoryInput, ICommand<SupplierCategoryDetail>
{
    public CreateSupplierCategoryCommand(SupplierCategoryInput input)
        : base(input)
    {
    }
}

public sealed record UpdateSupplierCategoryCommand : SupplierCategoryInput, ICommand<SupplierCategoryDetail>
{
    public UpdateSupplierCategoryCommand(long id, uint? version, SupplierCategoryInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetSupplierCategoryActiveCommand(long Id, bool Active) : IRequest<SupplierCategoryDetail>;

public sealed record DeleteSupplierCategoryCommand(long Id) : IRequest<Unit>;

public sealed record RestoreSupplierCategoryCommand(long Id) : IRequest<SupplierCategoryDetail>;

internal static class SupplierCategorySupport
{
    public static readonly Error NotFound = Error.NotFound("supplier_category.not_found", "The supplier category was not found.");

    public static Error CodeTaken() =>
        CommonErrors.ConflictOnField("supplier_category.code_taken", "code", "Another supplier category already has this code.");

    public static Error NameTaken() =>
        CommonErrors.ConflictOnField("supplier_category.name_taken", "name", "Another supplier category already has this name.");


    public static readonly Error Protected = Error.Conflict("supplier_category.protected", "The Manufacturer category is used by other menus and cannot be deleted.");

    public static readonly Error ProtectedActive = Error.Conflict("supplier_category.protected_active", "The Manufacturer category is used by other menus and cannot be made inactive.");

    /// <summary>The Manufacturer category is what makes a supplier a manufacturer (items, RFQs and the vendor list tie manufacturers to it), so its code is the one thing that never changes.</summary>
    public static Error CodeLocked() =>
        CommonErrors.ConflictOnField("supplier_category.code_locked", "code", "The code of the Manufacturer category cannot be changed: it is how the company's manufacturers are told from its other suppliers.");

    public static readonly Error InUse = Error.Conflict("supplier_category.in_use", "Suppliers use this category. Make it inactive instead of deleting it.");

    public static SupplierCategoryDetail Row(SupplierCategory type, uint version) =>
        new(type.Id, type.Code, type.Name, type.Remarks, type.IsActive, type.IsDeleted, version);

    /// <summary>Whether another live type already has the code or the name. Deleted types keep their rows but are not looked at.</summary>
    public static async Task<Error?> TakenAsync(IAdministrationDb db, SupplierCategory type, CancellationToken cancellationToken)
    {
        var id = type.Id;
        var code = type.NormalizedCode;
        var name = type.NormalizedName;
        var others = db.SupplierCategories.Where(other => other.Id != id);

        if (await others.AnyAsync(other => other.NormalizedCode == code, cancellationToken))
        {
            return CodeTaken();
        }

        return await others.AnyAsync(other => other.NormalizedName == name, cancellationToken) ? NameTaken() : null;
    }
}

internal sealed class ListSupplierCategoriesHandler(IAdministrationDb db) : IHandler<ListSupplierCategoriesQuery, PagedResult<SupplierCategoryDetail>>
{
    public async Task<Result<PagedResult<SupplierCategoryDetail>>> HandleAsync(ListSupplierCategoriesQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (status == StatusFilter.Deleted ? db.SupplierCategoriesIncludingDeleted() : db.SupplierCategories).AsNoTracking();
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
                || (row.Remarks != null && EF.Functions.Like(SqlText.Lower(row.Remarks), pattern, ListSupport.LikeEscape)));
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
            ordered.Select(row => new SupplierCategoryDetail(row.Id, row.Code, row.Name, row.Remarks, row.IsActive, row.IsDeleted, EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);
        return PagedResult.Create(page.Items, query.Page, page.TotalCount);
    }
}

internal sealed class ListSupplierCategoryOptionsHandler(IAdministrationDb db) : IHandler<ListSupplierCategoryOptionsQuery, IReadOnlyList<SupplierCategoryOption>>
{
    public async Task<Result<IReadOnlyList<SupplierCategoryOption>>> HandleAsync(ListSupplierCategoryOptionsQuery query, CancellationToken cancellationToken) =>
        await db.SupplierCategories.AsNoTracking()
            .Where(row => row.IsActive)
            .OrderBy(row => row.NormalizedCode)
            .Select(row => new SupplierCategoryOption(row.Id, row.Code, row.Name, row.NormalizedCode == SupplierCategory.ManufacturerCode))
            .ToListAsync(cancellationToken);
}

internal sealed class GetSupplierCategoryHandler(IAdministrationDb db) : IHandler<GetSupplierCategoryQuery, SupplierCategoryDetail>
{
    public async Task<Result<SupplierCategoryDetail>> HandleAsync(GetSupplierCategoryQuery query, CancellationToken cancellationToken)
    {
        var rows = (query.IncludeDeleted ? db.SupplierCategoriesIncludingDeleted() : db.SupplierCategories).AsNoTracking();
        var row = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new SupplierCategoryDetail(candidate.Id, candidate.Code, candidate.Name, candidate.Remarks, candidate.IsActive, candidate.IsDeleted, EF.Property<uint>(candidate, OperationsReads.VersionColumn)))
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? SupplierCategorySupport.NotFound : row;
    }
}

internal sealed class CreateSupplierCategoryHandler(IAdministrationDb db) : IHandler<CreateSupplierCategoryCommand, SupplierCategoryDetail>
{
    public async Task<Result<SupplierCategoryDetail>> HandleAsync(CreateSupplierCategoryCommand command, CancellationToken cancellationToken)
    {
        var type = SupplierCategory.Create(command.Code!, command.Name!, command.Remarks, command.IsActive);
        if (await SupplierCategorySupport.TakenAsync(db, type, cancellationToken) is { } taken)
        {
            return taken;
        }

        db.SupplierCategories.Add(type);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return SupplierCategorySupport.CodeTaken();
        }

        return SupplierCategorySupport.Row(type, db.VersionOf(type));
    }
}

internal sealed class UpdateSupplierCategoryHandler(IAdministrationDb db) : IHandler<UpdateSupplierCategoryCommand, SupplierCategoryDetail>
{
    public async Task<Result<SupplierCategoryDetail>> HandleAsync(UpdateSupplierCategoryCommand command, CancellationToken cancellationToken)
    {
        var type = await db.SupplierCategories.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (type is null)
        {
            return SupplierCategorySupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(type) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(type, version);

        // The Manufacturer category is judged as it is, before the form changes it: a form that renames the category and switches it off in one save is refused as the second alone would be.
        if (type.IsManufacturer)
        {
            if (OrgText.NormalizeCode(OrgText.CleanRequired(command.Code)) != type.NormalizedCode)
            {
                return SupplierCategorySupport.CodeLocked();
            }

            if (!command.IsActive)
            {
                return SupplierCategorySupport.ProtectedActive;
            }
        }

        type.Update(command.Code!, command.Name!, command.Remarks);
        if (await SupplierCategorySupport.TakenAsync(db, type, cancellationToken) is { } taken)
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
            return SupplierCategorySupport.CodeTaken();
        }

        return SupplierCategorySupport.Row(type, db.VersionOf(type));
    }
}

internal sealed class SetSupplierCategoryActiveHandler(IAdministrationDb db) : IHandler<SetSupplierCategoryActiveCommand, SupplierCategoryDetail>
{
    public Task<Result<SupplierCategoryDetail>> HandleAsync(SetSupplierCategoryActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<SupplierCategoryDetail>(db, async () =>
        {
            var type = await db.SupplierCategories.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return SupplierCategorySupport.NotFound;
            }

            if (!command.Active && type.IsManufacturer)
            {
                return SupplierCategorySupport.ProtectedActive;
            }

            _ = command.Active ? type.Activate() : type.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return SupplierCategorySupport.Row(type, db.VersionOf(type));
        });
}

internal sealed class DeleteSupplierCategoryHandler(IAdministrationDb db) : IHandler<DeleteSupplierCategoryCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteSupplierCategoryCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var type = await db.SupplierCategoriesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return SupplierCategorySupport.NotFound;
            }

            if (!type.IsDeleted)
            {
                if (type.IsManufacturer)
                {
                    return SupplierCategorySupport.Protected;
                }

                if (await db.AcrossBranches<Supplier>().AnyAsync(supplier => supplier.SupplierCategoryId == type.Id, cancellationToken))
                {
                    return SupplierCategorySupport.InUse;
                }

                db.SupplierCategories.Remove(type);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreSupplierCategoryHandler(IAdministrationDb db) : IHandler<RestoreSupplierCategoryCommand, SupplierCategoryDetail>
{
    public Task<Result<SupplierCategoryDetail>> HandleAsync(RestoreSupplierCategoryCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<SupplierCategoryDetail>(db, async () =>
        {
            var type = await db.SupplierCategoriesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return SupplierCategorySupport.NotFound;
            }

            if (type.IsDeleted)
            {
                if (await SupplierCategorySupport.TakenAsync(db, type, cancellationToken) is { } taken)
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
                    return SupplierCategorySupport.CodeTaken();
                }
            }

            return SupplierCategorySupport.Row(type, db.VersionOf(type));
        });
}

internal abstract class SupplierCategoryInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : SupplierCategoryInput
{
    protected SupplierCategoryInputValidator()
    {
        RuleFor(type => type.Code).Cascade(CascadeMode.Stop)
            .Must(code => OrgText.CleanRequired(code).Length > 0).WithMessage("Enter the code.")
            .Must(SupplierCategory.IsCode).WithMessage($"The code is 1 to {SupplierCategory.MaxCode} letters, digits, hyphens or underscores, with no spaces.");

        RuleFor(type => type.Name).Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the name.")
            .Must(name => OrgText.CleanRequired(name).Length <= SupplierCategory.MaxName).WithMessage($"The name can have at most {SupplierCategory.MaxName} characters.");

        RuleFor(type => type.Remarks)
            .Must(remarks => (OrgText.Clean(remarks)?.Length ?? 0) <= SupplierCategory.MaxRemarks)
            .WithMessage($"The remarks can have at most {SupplierCategory.MaxRemarks} characters.");
    }
}

internal sealed class CreateSupplierCategoryCommandValidator : SupplierCategoryInputValidator<CreateSupplierCategoryCommand>;

internal sealed class UpdateSupplierCategoryCommandValidator : SupplierCategoryInputValidator<UpdateSupplierCategoryCommand>
{
    public UpdateSupplierCategoryCommandValidator() =>
        RuleFor(type => type.Version).NotNull().WithMessage("Send the version of the supplier category you are changing.");
}

internal sealed class ListSupplierCategoriesQueryValidator : AbstractValidator<ListSupplierCategoriesQuery>
{
    public ListSupplierCategoriesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
