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

/// <summary>A product group another is shown by: its number and description, whatever has become of it since (a group that was deleted or switched off is still named).</summary>
public sealed record ProductGroupReference(long Id, string Number, string Description);

/// <summary>
/// A product group, as a row of the list and as one record. <c>Level</c> is <c>main</c>, <c>sub</c> or <c>product</c>. A sub group names its <c>MainGroup</c>; a product group names its
/// <c>SubGroup</c> and that sub group's <c>MainGroup</c>. <c>ParentId</c> is the group it sits directly under.
/// </summary>
public sealed record ProductGroupDetail(
    long Id,
    string Level,
    string Number,
    string Description,
    bool IsActive,
    bool IsDeleted,
    uint Version,
    long? ParentId,
    ProductGroupReference? MainGroup,
    ProductGroupReference? SubGroup);

/// <summary>A product group as a dropdown needs it. A sub group carries its main group, so that two sub groups with the same description can be told apart.</summary>
public sealed record ProductGroupOption(long Id, string Level, string Number, string Description, ProductGroupReference? MainGroup);

public record ProductGroupInput
{
    public string? Level { get; init; }

    public string? Number { get; init; }

    public string? Description { get; init; }

    /// <summary>The group it sits under: a sub group's main group, a product group's sub group. A main group has none.</summary>
    public long? ParentId { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateProductGroupInput : ProductGroupInput
{
    public uint? Version { get; init; }
}

/// <param name="Level"><c>all</c> (or nothing), <c>main</c>, <c>sub</c> or <c>product</c>.</param>
/// <param name="MainGroupId">A main group: the list holds that group and everything that sits under it.</param>
public sealed record ListProductGroupsQuery(PageRequest Page, string? Status, string? Level = null, long? MainGroupId = null) : IQuery<PagedResult<ProductGroupDetail>>;

/// <param name="Level"><c>main</c>, <c>sub</c> or <c>product</c>: the active groups of that kind. Nothing: the main groups and the sub groups, which are the ones another group can sit under.</param>
public sealed record ListProductGroupOptionsQuery(string? Level = null) : IQuery<IReadOnlyList<ProductGroupOption>>;

public sealed record GetProductGroupQuery(long Id, bool IncludeDeleted = false) : IQuery<ProductGroupDetail>;

public sealed record CreateProductGroupCommand : ProductGroupInput, ICommand<ProductGroupDetail>
{
    public CreateProductGroupCommand(ProductGroupInput input)
        : base(input)
    {
    }
}

public sealed record UpdateProductGroupCommand : ProductGroupInput, ICommand<ProductGroupDetail>
{
    public UpdateProductGroupCommand(long id, uint? version, ProductGroupInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetProductGroupActiveCommand(long Id, bool Active) : IRequest<ProductGroupDetail>;

public sealed record DeleteProductGroupCommand(long Id) : IRequest<Unit>;

public sealed record RestoreProductGroupCommand(long Id) : IRequest<ProductGroupDetail>;

/// <summary>What a list or a record is read as, before the groups it names are looked up.</summary>
internal sealed record ProductGroupRow(long Id, ProductGroupLevel Level, string Number, string Description, bool IsActive, bool IsDeleted, uint Version, long? ParentId);

internal static class ProductGroupSupport
{
    public static readonly Error NotFound = Error.NotFound("product_group.not_found", "The product group was not found.");

    public static readonly Error InUse = Error.Conflict("product_group.in_use", "Other product groups sit under this one. Delete them first, or make this one inactive instead of deleting it.");

    public static readonly Error UsedByItems = Error.Conflict("product_group.used_by_items", "Items or suppliers are listed under this group. Make it inactive instead of deleting it.");

    public static readonly Error UsedByCertificates = Error.Conflict("product_group.used_by_certificates", "Product certificates are for this group. Take the group off them first, or make it inactive instead of deleting it.");

    public static readonly Error ParentDeleted = Error.Conflict("product_group.parent_deleted", "The group this one sat under was deleted. Bring that back first.");

    public static Error NumberTaken() => CommonErrors.ConflictOnField("product_group.number_taken", "number", "Another product group already has this number.");

    public static Error LevelFixed() => ProcurementErrors.OnField("product_group.level_fixed", "level", "A product group cannot become another kind. Delete it and add it again.");

    public static Error ParentUnavailable(ProductGroupLevel level) =>
        ProcurementErrors.OnField(
            "product_group.parent_unavailable",
            "parentId",
            $"This {ProductGroupLevels.Name(ProductGroupLevels.ParentOf(level) ?? ProductGroupLevel.Main).ToLowerInvariant()} cannot be chosen.");

    public static ProductGroupRow RowOf(IAdministrationDb db, ProductGroup group) =>
        new(group.Id, group.Level, group.Number, group.Description, group.IsActive, group.IsDeleted, db.VersionOf(group), group.ParentId);

    public static async Task<ProductGroupDetail> DetailOfAsync(IAdministrationDb db, ProductGroup group, CancellationToken cancellationToken) =>
        (await ProductGroupReads.DetailsAsync(db, [RowOf(db, group)], cancellationToken))[0];

    public static Task<bool> TakenAsync(IAdministrationDb db, ProductGroup group, CancellationToken cancellationToken)
    {
        var id = group.Id;
        var number = group.NormalizedNumber;
        return db.ProductGroups.AnyAsync(other => other.Id != id && other.NormalizedNumber == number, cancellationToken);
    }

    /// <summary>
    /// The group a group is to sit under, or why it cannot: it must exist, be of the kind that group sits under, and be switched on, unless it is the one the group sits under already.
    /// A main group has none, and the validators have seen to it that none is named.
    /// </summary>
    public static async Task<(ProductGroupParent? Parent, Error? Refusal)> ParentAsync(IAdministrationDb db, ProductGroupLevel level, long? parentId, long? currentParentId, CancellationToken cancellationToken)
    {
        var wanted = ProductGroupLevels.ParentOf(level);
        if (wanted is null)
        {
            return (null, null);
        }

        if (parentId is not { } id)
        {
            return (null, ParentUnavailable(level));
        }

        if (id == currentParentId)
        {
            return (new ProductGroupParent(id, wanted.Value), null);
        }

        var found = await db.ProductGroups.AsNoTracking()
            .Where(candidate => candidate.Id == id)
            .Select(candidate => new { candidate.Id, candidate.Level, candidate.IsActive })
            .FirstOrDefaultAsync(cancellationToken);
        return found is { IsActive: true } && found.Level == wanted
            ? (new ProductGroupParent(found.Id, found.Level), null)
            : (null, ParentUnavailable(level));
    }
}

internal static class ProductGroupReads
{
    private sealed record Node(long Id, string Number, string Description, long? ParentId);

    /// <summary>
    /// The groups these rows sit under, and the groups those sit under, read with the deleted ones: a row names the group it sits under whatever has become of it. The rows are not changed.
    /// </summary>
    public static async Task<IReadOnlyList<ProductGroupDetail>> DetailsAsync(IAdministrationDb db, IReadOnlyList<ProductGroupRow> rows, CancellationToken cancellationToken)
    {
        var nodes = await NodesAsync(db, rows.Select(row => row.ParentId), cancellationToken);
        return [.. rows.Select(row => DetailOf(row, nodes))];
    }

    /// <summary>The main groups the sub groups sit under, by the sub group's id: how a dropdown of sub groups shows them.</summary>
    public static async Task<IReadOnlyDictionary<long, ProductGroupReference>> ReferencesAsync(IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var nodes = await NodesAsync(db, ids, cancellationToken, depth: 1);
        return nodes.ToDictionary(pair => pair.Key, pair => new ProductGroupReference(pair.Value.Id, pair.Value.Number, pair.Value.Description));
    }

    private static ProductGroupDetail DetailOf(ProductGroupRow row, IReadOnlyDictionary<long, Node> nodes)
    {
        ProductGroupReference? Reference(long? id) => id is { } known && nodes.TryGetValue(known, out var node) ? new ProductGroupReference(node.Id, node.Number, node.Description) : null;

        ProductGroupReference? main = null;
        ProductGroupReference? sub = null;
        switch (row.Level)
        {
            case ProductGroupLevel.Sub:
                main = Reference(row.ParentId);
                break;
            case ProductGroupLevel.Product:
                sub = Reference(row.ParentId);
                main = Reference(row.ParentId is { } parent && nodes.TryGetValue(parent, out var above) ? above.ParentId : null);
                break;
        }

        return new ProductGroupDetail(row.Id, ProductGroupLevels.Word(row.Level), row.Number, row.Description, row.IsActive, row.IsDeleted, row.Version, row.ParentId, main, sub);
    }

    private static async Task<Dictionary<long, Node>> NodesAsync(IAdministrationDb db, IEnumerable<long?> firstIds, CancellationToken cancellationToken, int depth = 2)
    {
        var nodes = new Dictionary<long, Node>();
        var wanted = firstIds.OfType<long>().Distinct().ToList();
        for (var step = 0; step < depth && wanted.Count > 0; step++)
        {
            var found = await db.ProductGroupsIncludingDeleted().AsNoTracking()
                .Where(group => wanted.Contains(group.Id))
                .Select(group => new Node(group.Id, group.Number, group.Description, group.ParentId))
                .ToListAsync(cancellationToken);
            foreach (var node in found)
            {
                nodes[node.Id] = node;
            }

            wanted = [.. found.Select(node => node.ParentId).OfType<long>().Where(id => !nodes.ContainsKey(id)).Distinct()];
        }

        return nodes;
    }
}

internal sealed class ListProductGroupsHandler(IAdministrationDb db) : IHandler<ListProductGroupsQuery, PagedResult<ProductGroupDetail>>
{
    public async Task<Result<PagedResult<ProductGroupDetail>>> HandleAsync(ListProductGroupsQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (status == StatusFilter.Deleted ? db.ProductGroupsIncludingDeleted() : db.ProductGroups).AsNoTracking();
        rows = status switch
        {
            StatusFilter.Active => rows.Where(row => row.IsActive),
            StatusFilter.Inactive => rows.Where(row => !row.IsActive),
            StatusFilter.Deleted => rows.Where(row => row.IsDeleted),
            _ => rows,
        };

        if (ProductGroupLevels.TryParse(query.Level, out var level))
        {
            rows = rows.Where(row => row.Level == level);
        }

        if (query.MainGroupId is { } main)
        {
            // The main group itself, what sits directly under it, and what sits under that: the tree has three levels. The groups above are read as they are, deleted or not.
            var every = db.ProductGroupsIncludingDeleted();
            rows = rows.Where(row => row.Id == main || row.ParentId == main || every.Any(parent => parent.Id == row.ParentId && parent.ParentId == main));
        }

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            rows = rows.Where(row => EF.Functions.Like(SqlText.Lower(row.Number), pattern, ListSupport.LikeEscape) || EF.Functions.Like(SqlText.Lower(row.Description), pattern, ListSupport.LikeEscape));
        }

        // By number, a main group comes before its sub groups and a sub group before its product groups: each number starts with the number of the group above it.
        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "description" => rows.OrderedBy(row => row.Description, descending),
            "level" => rows.OrderedBy(row => row.Level == ProductGroupLevel.Main ? 0 : row.Level == ProductGroupLevel.Sub ? 1 : 2, descending),
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => row.NormalizedNumber, descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => row.NormalizedNumber, descending),
            _ => rows.OrderedBy(row => row.NormalizedNumber, descending),
        };

        var page = await ListSupport.PageAsync(
            ordered.Select(row => new ProductGroupRow(row.Id, row.Level, row.Number, row.Description, row.IsActive, row.IsDeleted, EF.Property<uint>(row, OperationsReads.VersionColumn), row.ParentId)),
            query.Page,
            cancellationToken);
        var details = await ProductGroupReads.DetailsAsync(db, page.Items, cancellationToken);
        return new PagedResult<ProductGroupDetail>(details, page.Page, page.PageSize, page.TotalCount);
    }
}

internal sealed class ListProductGroupOptionsHandler(IAdministrationDb db) : IHandler<ListProductGroupOptionsQuery, IReadOnlyList<ProductGroupOption>>
{
    public async Task<Result<IReadOnlyList<ProductGroupOption>>> HandleAsync(ListProductGroupOptionsQuery query, CancellationToken cancellationToken)
    {
        var rows = db.ProductGroups.AsNoTracking().Where(group => group.IsActive);
        rows = ProductGroupLevels.TryParse(query.Level, out var level)
            ? rows.Where(group => group.Level == level)
            : rows.Where(group => group.Level != ProductGroupLevel.Product);

        var found = await rows
            .OrderBy(group => group.NormalizedNumber)
            .Select(group => new { group.Id, group.Level, group.Number, group.Description, group.ParentId })
            .ToListAsync(cancellationToken);

        var mains = await ProductGroupReads.ReferencesAsync(db, found.Where(group => group.Level == ProductGroupLevel.Sub).Select(group => group.ParentId), cancellationToken);
        return found
            .Select(group => new ProductGroupOption(
                group.Id,
                ProductGroupLevels.Word(group.Level),
                group.Number,
                group.Description,
                group.Level == ProductGroupLevel.Sub && group.ParentId is { } parent ? mains.GetValueOrDefault(parent) : null))
            .ToList();
    }
}

internal sealed class GetProductGroupHandler(IAdministrationDb db) : IHandler<GetProductGroupQuery, ProductGroupDetail>
{
    public async Task<Result<ProductGroupDetail>> HandleAsync(GetProductGroupQuery query, CancellationToken cancellationToken)
    {
        var rows = (query.IncludeDeleted ? db.ProductGroupsIncludingDeleted() : db.ProductGroups).AsNoTracking();
        var row = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new ProductGroupRow(candidate.Id, candidate.Level, candidate.Number, candidate.Description, candidate.IsActive, candidate.IsDeleted, EF.Property<uint>(candidate, OperationsReads.VersionColumn), candidate.ParentId))
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return ProductGroupSupport.NotFound;
        }

        return (await ProductGroupReads.DetailsAsync(db, [row], cancellationToken))[0];
    }
}

internal sealed class CreateProductGroupHandler(IAdministrationDb db) : IHandler<CreateProductGroupCommand, ProductGroupDetail>
{
    public async Task<Result<ProductGroupDetail>> HandleAsync(CreateProductGroupCommand command, CancellationToken cancellationToken)
    {
        _ = ProductGroupLevels.TryParse(command.Level, out var level);
        var (parent, refusal) = await ProductGroupSupport.ParentAsync(db, level, command.ParentId, null, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        var group = ProductGroup.Create(level, command.Number!, command.Description!, parent, command.IsActive);
        if (await ProductGroupSupport.TakenAsync(db, group, cancellationToken))
        {
            return ProductGroupSupport.NumberTaken();
        }

        db.ProductGroups.Add(group);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ProductGroupSupport.NumberTaken();
        }

        return await ProductGroupSupport.DetailOfAsync(db, group, cancellationToken);
    }
}

internal sealed class UpdateProductGroupHandler(IAdministrationDb db) : IHandler<UpdateProductGroupCommand, ProductGroupDetail>
{
    public async Task<Result<ProductGroupDetail>> HandleAsync(UpdateProductGroupCommand command, CancellationToken cancellationToken)
    {
        var group = await db.ProductGroups.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (group is null)
        {
            return ProductGroupSupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(group) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(group, version);

        if (!ProductGroupLevels.TryParse(command.Level, out var level) || level != group.Level)
        {
            return ProductGroupSupport.LevelFixed();
        }

        var (parent, refusal) = await ProductGroupSupport.ParentAsync(db, group.Level, command.ParentId, group.ParentId, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        group.Update(command.Number!, command.Description!);
        group.MoveUnder(parent);
        if (await ProductGroupSupport.TakenAsync(db, group, cancellationToken))
        {
            return ProductGroupSupport.NumberTaken();
        }

        _ = command.IsActive ? group.Activate() : group.Deactivate();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ProductGroupSupport.NumberTaken();
        }

        return await ProductGroupSupport.DetailOfAsync(db, group, cancellationToken);
    }
}

internal sealed class SetProductGroupActiveHandler(IAdministrationDb db) : IHandler<SetProductGroupActiveCommand, ProductGroupDetail>
{
    public Task<Result<ProductGroupDetail>> HandleAsync(SetProductGroupActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProductGroupDetail>(db, async () =>
        {
            var group = await db.ProductGroups.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (group is null)
            {
                return ProductGroupSupport.NotFound;
            }

            _ = command.Active ? group.Activate() : group.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return await ProductGroupSupport.DetailOfAsync(db, group, cancellationToken);
        });
}

internal sealed class DeleteProductGroupHandler(IAdministrationDb db) : IHandler<DeleteProductGroupCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteProductGroupCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var group = await db.ProductGroupsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (group is null)
            {
                return ProductGroupSupport.NotFound;
            }

            if (!group.IsDeleted)
            {
                var id = group.Id;
                if (await db.ProductGroups.AnyAsync(child => child.ParentId == id, cancellationToken))
                {
                    return ProductGroupSupport.InUse;
                }

                if (await db.Items.AnyAsync(item => item.ProductGroupId == id, cancellationToken)
                    || await db.SupplierProductGroups.AnyAsync(link => link.ProductGroupId == id, cancellationToken))
                {
                    return ProductGroupSupport.UsedByItems;
                }

                // A certificate that lost its only group would be offered for every product, so a group that certificates are for stays (docs/adr/0065).
                if (await db.ProductCertificateGroups.AnyAsync(link => link.ProductGroupId == id && db.ProductCertificates.Any(certificate => certificate.Id == link.CertificateId), cancellationToken))
                {
                    return ProductGroupSupport.UsedByCertificates;
                }

                db.ProductGroups.Remove(group);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreProductGroupHandler(IAdministrationDb db) : IHandler<RestoreProductGroupCommand, ProductGroupDetail>
{
    public Task<Result<ProductGroupDetail>> HandleAsync(RestoreProductGroupCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProductGroupDetail>(db, async () =>
        {
            var group = await db.ProductGroupsIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (group is null)
            {
                return ProductGroupSupport.NotFound;
            }

            if (group.IsDeleted)
            {
                if (await ProductGroupSupport.TakenAsync(db, group, cancellationToken))
                {
                    return ProductGroupSupport.NumberTaken();
                }

                if (group.ParentId is { } parentId && !await db.ProductGroups.AnyAsync(parent => parent.Id == parentId, cancellationToken))
                {
                    return ProductGroupSupport.ParentDeleted;
                }

                var restored = group.Restore();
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
                    return ProductGroupSupport.NumberTaken();
                }
            }

            return await ProductGroupSupport.DetailOfAsync(db, group, cancellationToken);
        });
}

internal abstract class ProductGroupInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : ProductGroupInput
{
    protected ProductGroupInputValidator()
    {
        RuleFor(group => group.Level)
            .Must(level => ProductGroupLevels.TryParse(level, out var parsed) && parsed != ProductGroupLevel.Product).WithMessage("Choose main group or sub group.");

        RuleFor(group => group.Number).Cascade(CascadeMode.Stop)
            .Must(number => ProcurementText.TidyRequired(number).Length > 0).WithMessage("Enter the number.")
            .Must(number => ProcurementText.TidyRequired(number).Length <= ProductGroup.MaxNumber).WithMessage($"The number can have at most {ProductGroup.MaxNumber} characters.");

        RuleFor(group => group.Description).Cascade(CascadeMode.Stop)
            .Must(description => ProcurementText.TidyRequired(description).Length > 0).WithMessage("Enter the description.")
            .Must(description => ProcurementText.TidyRequired(description).Length <= ProductGroup.MaxDescription).WithMessage($"The description can have at most {ProductGroup.MaxDescription} characters.");

        // What a group sits under depends on what it is: the level rule says if it is not one of the three, and this one has nothing to say then.
        RuleFor(group => group.ParentId).Custom((parentId, context) =>
        {
            if (!ProductGroupLevels.TryParse(context.InstanceToValidate.Level, out var level) || level == ProductGroupLevel.Product)
            {
                return;
            }

            var wanted = ProductGroupLevels.ParentOf(level);
            if (wanted is null && parentId is not null)
            {
                context.AddFailure("A main group sits under no other group.");
            }
            else if (wanted is { } kind && parentId is null)
            {
                context.AddFailure($"Choose the {ProductGroupLevels.Name(kind).ToLowerInvariant()}.");
            }
        });
    }
}

internal sealed class CreateProductGroupCommandValidator : ProductGroupInputValidator<CreateProductGroupCommand>;

internal sealed class UpdateProductGroupCommandValidator : ProductGroupInputValidator<UpdateProductGroupCommand>
{
    public UpdateProductGroupCommandValidator() =>
        RuleFor(group => group.Version).NotNull().WithMessage("Send the version of the product group you are changing.");
}

internal sealed class ListProductGroupsQueryValidator : AbstractValidator<ListProductGroupsQuery>
{
    public ListProductGroupsQueryValidator()
    {
        RuleFor(query => query.Status).MustBeAStatus();
        RuleFor(query => query.Level)
            .Must(level => string.IsNullOrWhiteSpace(level) || string.Equals(level.Trim(), "all", StringComparison.OrdinalIgnoreCase) || ProductGroupLevels.TryParse(level, out _))
            .WithMessage("The type is all, main, sub or product.");
    }
}
