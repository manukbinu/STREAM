using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>An item category, as a row of the list and as one record.</summary>
public sealed record ItemCategoryDetail(long Id, string Name, bool IsActive, bool IsDeleted, uint Version);

/// <summary>An item category as a dropdown needs it.</summary>
public sealed record ItemCategoryOption(long Id, string Name);

public record ItemCategoryInput
{
    public string? Name { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateItemCategoryInput : ItemCategoryInput
{
    public uint? Version { get; init; }
}

public sealed record ListItemCategoriesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<ItemCategoryDetail>>;

public sealed record ListItemCategoryOptionsQuery : IQuery<IReadOnlyList<ItemCategoryOption>>;

public sealed record GetItemCategoryQuery(long Id, bool IncludeDeleted = false) : IQuery<ItemCategoryDetail>;

public sealed record CreateItemCategoryCommand : ItemCategoryInput, ICommand<ItemCategoryDetail>
{
    public CreateItemCategoryCommand(ItemCategoryInput input)
        : base(input)
    {
    }
}

public sealed record UpdateItemCategoryCommand : ItemCategoryInput, ICommand<ItemCategoryDetail>
{
    public UpdateItemCategoryCommand(long id, uint? version, ItemCategoryInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetItemCategoryActiveCommand(long Id, bool Active) : IRequest<ItemCategoryDetail>;

public sealed record DeleteItemCategoryCommand(long Id) : IRequest<Unit>;

public sealed record RestoreItemCategoryCommand(long Id) : IRequest<ItemCategoryDetail>;

internal static class ItemCategorySupport
{
    public static readonly Error NotFound = Error.NotFound("item_category.not_found", "The item category was not found.");

    public static Error NameTaken() => CommonErrors.ConflictOnField("item_category.name_taken", "name", "Another item category already has this name.");

    public static readonly Error InUse = Error.Conflict("item_category.in_use", "Items or suppliers use this item category. Make it inactive instead of deleting it.");

    public static ItemCategoryDetail DetailOf(IAdministrationDb db, ItemCategory category) =>
        new(category.Id, category.Name, category.IsActive, category.IsDeleted, db.VersionOf(category));

    public static Task<bool> TakenAsync(IAdministrationDb db, ItemCategory category, CancellationToken cancellationToken)
    {
        var id = category.Id;
        var name = category.NormalizedName;
        return db.ItemCategories.AnyAsync(other => other.Id != id && other.NormalizedName == name, cancellationToken);
    }
}

internal sealed class ListItemCategoriesHandler(IAdministrationDb db) : IHandler<ListItemCategoriesQuery, PagedResult<ItemCategoryDetail>>
{
    public async Task<Result<PagedResult<ItemCategoryDetail>>> HandleAsync(ListItemCategoriesQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (status == StatusFilter.Deleted ? db.ItemCategoriesIncludingDeleted() : db.ItemCategories).AsNoTracking();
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
            rows = rows.Where(row => EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            _ => rows.OrderedBy(row => row.NormalizedName, descending),
        };

        return await ListSupport.PageAsync(
            ordered.Select(row => new ItemCategoryDetail(row.Id, row.Name, row.IsActive, row.IsDeleted, EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);
    }
}

internal sealed class ListItemCategoryOptionsHandler(IAdministrationDb db) : IHandler<ListItemCategoryOptionsQuery, IReadOnlyList<ItemCategoryOption>>
{
    public async Task<Result<IReadOnlyList<ItemCategoryOption>>> HandleAsync(ListItemCategoryOptionsQuery query, CancellationToken cancellationToken) =>
        await db.ItemCategories.AsNoTracking()
            .Where(row => row.IsActive)
            .OrderBy(row => row.NormalizedName)
            .Select(row => new ItemCategoryOption(row.Id, row.Name))
            .ToListAsync(cancellationToken);
}

internal sealed class GetItemCategoryHandler(IAdministrationDb db) : IHandler<GetItemCategoryQuery, ItemCategoryDetail>
{
    public async Task<Result<ItemCategoryDetail>> HandleAsync(GetItemCategoryQuery query, CancellationToken cancellationToken)
    {
        var rows = (query.IncludeDeleted ? db.ItemCategoriesIncludingDeleted() : db.ItemCategories).AsNoTracking();
        var row = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new ItemCategoryDetail(candidate.Id, candidate.Name, candidate.IsActive, candidate.IsDeleted, EF.Property<uint>(candidate, OperationsReads.VersionColumn)))
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return ItemCategorySupport.NotFound;
        }

        return row;
    }
}

internal sealed class CreateItemCategoryHandler(IAdministrationDb db) : IHandler<CreateItemCategoryCommand, ItemCategoryDetail>
{
    public async Task<Result<ItemCategoryDetail>> HandleAsync(CreateItemCategoryCommand command, CancellationToken cancellationToken)
    {
        var category = ItemCategory.Create(command.Name!, command.IsActive);
        if (await ItemCategorySupport.TakenAsync(db, category, cancellationToken))
        {
            return ItemCategorySupport.NameTaken();
        }

        db.ItemCategories.Add(category);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ItemCategorySupport.NameTaken();
        }

        return ItemCategorySupport.DetailOf(db, category);
    }
}

internal sealed class UpdateItemCategoryHandler(IAdministrationDb db) : IHandler<UpdateItemCategoryCommand, ItemCategoryDetail>
{
    public async Task<Result<ItemCategoryDetail>> HandleAsync(UpdateItemCategoryCommand command, CancellationToken cancellationToken)
    {
        var category = await db.ItemCategories.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (category is null)
        {
            return ItemCategorySupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(category) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(category, version);

        category.Update(command.Name!);
        if (await ItemCategorySupport.TakenAsync(db, category, cancellationToken))
        {
            return ItemCategorySupport.NameTaken();
        }

        _ = command.IsActive ? category.Activate() : category.Deactivate();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ItemCategorySupport.NameTaken();
        }

        return ItemCategorySupport.DetailOf(db, category);
    }
}

internal sealed class SetItemCategoryActiveHandler(IAdministrationDb db) : IHandler<SetItemCategoryActiveCommand, ItemCategoryDetail>
{
    public Task<Result<ItemCategoryDetail>> HandleAsync(SetItemCategoryActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ItemCategoryDetail>(db, async () =>
        {
            var category = await db.ItemCategories.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (category is null)
            {
                return ItemCategorySupport.NotFound;
            }

            _ = command.Active ? category.Activate() : category.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return ItemCategorySupport.DetailOf(db, category);
        });
}

internal sealed class DeleteItemCategoryHandler(IAdministrationDb db) : IHandler<DeleteItemCategoryCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteItemCategoryCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var category = await db.ItemCategoriesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (category is null)
            {
                return ItemCategorySupport.NotFound;
            }

            if (!category.IsDeleted)
            {
                var id = category.Id;
                if (await db.Items.AnyAsync(item => item.CategoryId == id, cancellationToken)
                    || await db.SupplierItemCategories.AnyAsync(link => link.ItemCategoryId == id, cancellationToken))
                {
                    return ItemCategorySupport.InUse;
                }

                db.ItemCategories.Remove(category);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreItemCategoryHandler(IAdministrationDb db) : IHandler<RestoreItemCategoryCommand, ItemCategoryDetail>
{
    public Task<Result<ItemCategoryDetail>> HandleAsync(RestoreItemCategoryCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ItemCategoryDetail>(db, async () =>
        {
            var category = await db.ItemCategoriesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (category is null)
            {
                return ItemCategorySupport.NotFound;
            }

            if (category.IsDeleted)
            {
                if (await ItemCategorySupport.TakenAsync(db, category, cancellationToken))
                {
                    return ItemCategorySupport.NameTaken();
                }

                var restored = category.Restore();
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
                    return ItemCategorySupport.NameTaken();
                }
            }

            return ItemCategorySupport.DetailOf(db, category);
        });
}

internal abstract class ItemCategoryInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : ItemCategoryInput
{
    protected ItemCategoryInputValidator() =>
        RuleFor(category => category.Name).Cascade(CascadeMode.Stop)
            .Must(name => ProcurementText.TidyRequired(name).Length > 0).WithMessage("Enter the name.")
            .Must(name => ProcurementText.TidyRequired(name).Length <= ItemCategory.MaxName).WithMessage($"The name can have at most {ItemCategory.MaxName} characters.");
}

internal sealed class CreateItemCategoryCommandValidator : ItemCategoryInputValidator<CreateItemCategoryCommand>;

internal sealed class UpdateItemCategoryCommandValidator : ItemCategoryInputValidator<UpdateItemCategoryCommand>
{
    public UpdateItemCategoryCommandValidator() =>
        RuleFor(category => category.Version).NotNull().WithMessage("Send the version of the item category you are changing.");
}

internal sealed class ListItemCategoriesQueryValidator : AbstractValidator<ListItemCategoriesQuery>
{
    public ListItemCategoriesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
