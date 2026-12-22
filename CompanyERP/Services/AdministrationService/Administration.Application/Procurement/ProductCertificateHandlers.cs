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

/// <summary>A product certificate, as a row of the list and as one record.</summary>
/// <param name="MainGroups">The main groups it is for. With no main group and no sub group, it is for every product.</param>
/// <param name="SubGroups">The sub groups it is for.</param>
public sealed record ProductCertificateDetail(
    long Id,
    string Code,
    string Name,
    string? Description,
    string? Remarks,
    IReadOnlyList<ProductGroupReference> MainGroups,
    IReadOnlyList<ProductGroupReference> SubGroups,
    bool IsActive,
    bool IsDeleted,
    uint Version);

/// <summary>A certificate as a line of an RFQ offers it.</summary>
public sealed record ProductCertificateOption(long Id, string Code, string Name, string? Description);

public record ProductCertificateInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public string? Description { get; init; }

    public string? Remarks { get; init; }

    /// <summary>The main groups it is for. Left out, the certificate keeps the ones it has; an empty list takes them all away.</summary>
    public IReadOnlyList<long>? MainGroupIds { get; init; }

    /// <summary>The sub groups it is for. Left out, the certificate keeps the ones it has; an empty list takes them all away.</summary>
    public IReadOnlyList<long>? SubGroupIds { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateProductCertificateInput : ProductCertificateInput
{
    public uint? Version { get; init; }
}

public sealed record ListProductCertificatesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<ProductCertificateDetail>>;

/// <summary>
/// The certificates a line can ask for. With an item, or the group an item about to be made will be listed under, only the ones for that product (see <see cref="CertificateCoverage"/>);
/// with neither, every one that is switched on.
/// </summary>
public sealed record ListProductCertificateOptionsQuery(long? ItemId = null, long? ProductGroupId = null) : IQuery<IReadOnlyList<ProductCertificateOption>>;

public sealed record GetProductCertificateQuery(long Id, bool IncludeDeleted = false) : IQuery<ProductCertificateDetail>;

public sealed record CreateProductCertificateCommand : ProductCertificateInput, ICommand<ProductCertificateDetail>
{
    public CreateProductCertificateCommand(ProductCertificateInput input)
        : base(input)
    {
    }
}

public sealed record UpdateProductCertificateCommand : ProductCertificateInput, ICommand<ProductCertificateDetail>
{
    public UpdateProductCertificateCommand(long id, uint? version, ProductCertificateInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetProductCertificateActiveCommand(long Id, bool Active) : IRequest<ProductCertificateDetail>;

public sealed record DeleteProductCertificateCommand(long Id) : IRequest<Unit>;

public sealed record RestoreProductCertificateCommand(long Id) : IRequest<ProductCertificateDetail>;

internal sealed record CertificateRow(long Id, string Code, string Name, string? Description, string? Remarks, bool IsActive, bool IsDeleted, uint Version);

/// <summary>The main groups and sub groups a certificate is for, as the screens name them.</summary>
internal sealed record CertificateGroups(IReadOnlyList<ProductGroupReference> Main, IReadOnlyList<ProductGroupReference> Sub)
{
    public static CertificateGroups None { get; } = new([], []);
}

internal static class ProductCertificateReads
{
    /// <summary>What each of these certificates is for, by certificate, the groups ordered by number. A group keeps being named after it is deleted.</summary>
    public static async Task<IReadOnlyDictionary<long, CertificateGroups>> CertificateGroupsAsync(this IAdministrationDb db, IEnumerable<long> certificateIds, CancellationToken cancellationToken)
    {
        var wanted = certificateIds.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<long, CertificateGroups>();
        }

        var links = await db.ProductCertificateGroups.AsNoTracking()
            .Where(link => wanted.Contains(link.CertificateId))
            .Select(link => new { link.CertificateId, link.ProductGroupId })
            .ToListAsync(cancellationToken);
        var groupIds = links.Select(link => link.ProductGroupId).Distinct().ToList();
        var groups = groupIds.Count == 0
            ? new Dictionary<long, (ProductGroupLevel Level, ProductGroupReference Reference)>()
            : await db.ProductGroupsIncludingDeleted().AsNoTracking()
                .Where(group => groupIds.Contains(group.Id))
                .Select(group => new { group.Id, group.Level, group.Number, group.Description })
                .ToDictionaryAsync(group => group.Id, group => (Level: group.Level, Reference: new ProductGroupReference(group.Id, group.Number, group.Description)), cancellationToken);

        return links.GroupBy(link => link.CertificateId).ToDictionary(
            group => group.Key,
            group => new CertificateGroups(
                Named(group.Select(link => link.ProductGroupId), ProductGroupLevel.Main),
                Named(group.Select(link => link.ProductGroupId), ProductGroupLevel.Sub)));

        IReadOnlyList<ProductGroupReference> Named(IEnumerable<long> ids, ProductGroupLevel level) =>
            [.. ids.Where(id => groups.TryGetValue(id, out var found) && found.Level == level)
                .Select(id => groups[id].Reference)
                .OrderBy(reference => reference.Number, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The main group and sub group of each of these product groups, as a product listed under it has them: a main group alone, or a sub group with its main group. Deleted ones included.</summary>
    public static async Task<IReadOnlyDictionary<long, (long? Main, long? Sub)>> ProductPlacesAsync(this IAdministrationDb db, IEnumerable<long?> productGroupIds, CancellationToken cancellationToken)
    {
        var wanted = productGroupIds.OfType<long>().Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new Dictionary<long, (long? Main, long? Sub)>();
        }

        var groups = await db.ProductGroupsIncludingDeleted().AsNoTracking()
            .Where(group => wanted.Contains(group.Id))
            .Select(group => new { group.Id, group.Level, group.ParentId })
            .ToListAsync(cancellationToken);
        return groups.ToDictionary(
            group => group.Id,
            group => group.Level == ProductGroupLevel.Sub ? (group.ParentId, (long?)group.Id) : ((long?)group.Id, (long?)null));
    }

    /// <summary>The groups each of these certificates names, main and sub together, as <see cref="CertificateCoverage"/> reads them.</summary>
    public static async Task<ILookup<long, long>> CertificateGroupIdsAsync(this IAdministrationDb db, IEnumerable<long> certificateIds, CancellationToken cancellationToken)
    {
        var wanted = certificateIds.Distinct().ToList();
        var links = await db.ProductCertificateGroups.AsNoTracking()
            .Where(link => wanted.Contains(link.CertificateId))
            .Select(link => new { link.CertificateId, link.ProductGroupId })
            .ToListAsync(cancellationToken);
        return links.ToLookup(link => link.CertificateId, link => link.ProductGroupId);
    }
}

internal static class ProductCertificateSupport
{
    public static readonly Error NotFound = Error.NotFound("product_certificate.not_found", "The certificate was not found.");

    public static Error CodeTaken() => CommonErrors.ConflictOnField("product_certificate.code_taken", "code", "Another certificate already has this code.");

    public static Error NameTaken() => CommonErrors.ConflictOnField("product_certificate.name_taken", "name", "Another certificate already has this name.");

    public static readonly Error InUse = Error.Conflict("product_certificate.in_use", "RFQs ask for this certificate. Make it inactive instead of deleting it.");

    public static async Task<ProductCertificateDetail> DetailAsync(IAdministrationDb db, ProductCertificate certificate, CancellationToken cancellationToken)
    {
        var groups = (await db.CertificateGroupsAsync([certificate.Id], cancellationToken)).GetValueOrDefault(certificate.Id, CertificateGroups.None);
        return new ProductCertificateDetail(
            certificate.Id,
            certificate.Code,
            certificate.Name,
            certificate.Description,
            certificate.Remarks,
            groups.Main,
            groups.Sub,
            certificate.IsActive,
            certificate.IsDeleted,
            db.VersionOf(certificate));
    }

    /// <summary>Whether another live certificate of the company has the code or the name.</summary>
    public static async Task<Error?> TakenAsync(IAdministrationDb db, ProductCertificate certificate, CancellationToken cancellationToken)
    {
        var id = certificate.Id;
        var code = certificate.NormalizedCode;
        var name = certificate.NormalizedName;
        var others = db.ProductCertificates.Where(other => other.Id != id);

        if (await others.AnyAsync(other => other.NormalizedCode == code, cancellationToken))
        {
            return CodeTaken();
        }

        return await others.AnyAsync(other => other.NormalizedName == name, cancellationToken) ? NameTaken() : null;
    }

    /// <summary>
    /// Why the groups cannot be the certificate's, or null: a group that is new on the certificate must be a main group (in the main groups) or a sub group (in the sub groups) of the company
    /// that is switched on. One the certificate already names may stay, even if it has since been switched off or deleted.
    /// </summary>
    public static async Task<Error?> GroupRefusalAsync(IAdministrationDb db, ProductCertificate? current, IReadOnlyList<long>? mainGroupIds, IReadOnlyList<long>? subGroupIds, CancellationToken cancellationToken)
    {
        var held = new HashSet<long>();
        if (current is not null)
        {
            held.UnionWith((await db.CertificateGroupIdsAsync([current.Id], cancellationToken))[current.Id]);
        }

        return await RefusalOfAsync(mainGroupIds, ProductGroupLevel.Main, "mainGroupIds", "main groups")
            ?? await RefusalOfAsync(subGroupIds, ProductGroupLevel.Sub, "subGroupIds", "sub groups");

        async Task<Error?> RefusalOfAsync(IReadOnlyList<long>? wanted, ProductGroupLevel level, string field, string what)
        {
            if (wanted is null)
            {
                return null;
            }

            // A held group counts only for the level it has: a sub group cannot slip into the main groups because it is already on the certificate.
            var levelled = await db.ProductGroupsIncludingDeleted().AsNoTracking()
                .Where(group => wanted.Contains(group.Id) && group.Level == level)
                .Select(group => new { group.Id, Offered = !group.IsDeleted && group.IsActive })
                .ToDictionaryAsync(group => group.Id, group => group.Offered, cancellationToken);
            var allowed = wanted.Distinct().All(id => levelled.TryGetValue(id, out var offered) && (offered || held.Contains(id)));
            return allowed ? null : ProcurementErrors.OnField("product_certificate.group_unavailable", field, $"Some of these {what} cannot be chosen.");
        }
    }

    /// <summary>Makes the certificate's groups what the form says. A list that is left out keeps the groups of that level. Does not save.</summary>
    public static async Task<RelatedChange?> ApplyGroupsAsync(IAdministrationDb db, ProductCertificate certificate, IReadOnlyList<long>? mainGroupIds, IReadOnlyList<long>? subGroupIds, CancellationToken cancellationToken)
    {
        if (mainGroupIds is null && subGroupIds is null)
        {
            return null;
        }

        var id = certificate.Id;
        var held = await db.ProductCertificateGroups.Where(link => link.CertificateId == id).ToListAsync(cancellationToken);
        var involved = held.Select(link => link.ProductGroupId).Concat(mainGroupIds ?? []).Concat(subGroupIds ?? []).Distinct().ToList();
        var known = await db.ProductGroupsIncludingDeleted().AsNoTracking()
            .Where(group => involved.Contains(group.Id))
            .Select(group => new { group.Id, group.Level, group.Number })
            .ToDictionaryAsync(group => group.Id, cancellationToken);

        IEnumerable<long> HeldOf(ProductGroupLevel level) => held.Select(link => link.ProductGroupId).Where(group => known.TryGetValue(group, out var found) && found.Level == level);
        var wanted = (mainGroupIds ?? HeldOf(ProductGroupLevel.Main)).Concat(subGroupIds ?? HeldOf(ProductGroupLevel.Sub)).Distinct().ToHashSet();

        var removed = held.Where(link => !wanted.Contains(link.ProductGroupId)).ToList();
        var added = wanted.Where(group => held.All(link => link.ProductGroupId != group)).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return null;
        }

        db.ProductCertificateGroups.RemoveRange(removed);
        foreach (var group in added)
        {
            db.ProductCertificateGroups.Add(ProductCertificateGroup.Create(certificate, group));
        }

        List<string> Numbers(IEnumerable<long> groups, ProductGroupLevel level) =>
            [.. groups.Where(group => known.TryGetValue(group, out var found) && found.Level == level).Select(group => known[group].Number).Order(StringComparer.OrdinalIgnoreCase)];

        var change = new RelatedChange([], [], []);
        var before = held.Select(link => link.ProductGroupId).ToList();
        foreach (var (part, level) in new[] { ("main groups", ProductGroupLevel.Main), ("sub groups", ProductGroupLevel.Sub) })
        {
            var (was, now) = (Numbers(before, level), Numbers(wanted, level));
            if (!was.SequenceEqual(now))
            {
                change.Add(part, was, now);
            }
        }

        return change;
    }
}

internal sealed class ListProductCertificatesHandler(IAdministrationDb db) : IHandler<ListProductCertificatesQuery, PagedResult<ProductCertificateDetail>>
{
    public async Task<Result<PagedResult<ProductCertificateDetail>>> HandleAsync(ListProductCertificatesQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (status == StatusFilter.Deleted ? db.ProductCertificatesIncludingDeleted() : db.ProductCertificates).AsNoTracking();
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
            ordered.Select(row => new CertificateRow(row.Id, row.Code, row.Name, row.Description, row.Remarks, row.IsActive, row.IsDeleted, EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);
        var groups = await db.CertificateGroupsAsync(page.Items.Select(item => item.Id), cancellationToken);
        var items = page.Items
            .Select(item =>
            {
                var placed = groups.GetValueOrDefault(item.Id, CertificateGroups.None);
                return new ProductCertificateDetail(item.Id, item.Code, item.Name, item.Description, item.Remarks, placed.Main, placed.Sub, item.IsActive, item.IsDeleted, item.Version);
            })
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class ListProductCertificateOptionsHandler(IAdministrationDb db) : IHandler<ListProductCertificateOptionsQuery, IReadOnlyList<ProductCertificateOption>>
{
    public async Task<Result<IReadOnlyList<ProductCertificateOption>>> HandleAsync(ListProductCertificateOptionsQuery query, CancellationToken cancellationToken)
    {
        var offered = await db.ProductCertificates.AsNoTracking()
            .Where(row => row.IsActive)
            .OrderBy(row => row.NormalizedCode)
            .Select(row => new ProductCertificateOption(row.Id, row.Code, row.Name, row.Description))
            .ToListAsync(cancellationToken);

        long? groupId = query.ProductGroupId;
        if (query.ItemId is { } itemId)
        {
            // An item keeps naming the group it has, deleted or not, so the lookup is the same whatever became of the item.
            var item = await db.ItemsIncludingDeleted().AsNoTracking().Where(candidate => candidate.Id == itemId).Select(candidate => new { candidate.ProductGroupId }).FirstOrDefaultAsync(cancellationToken);
            if (item is null)
            {
                return Error.NotFound("item.not_found", "The item was not found.");
            }

            groupId = item.ProductGroupId;
        }
        else if (groupId is null)
        {
            return offered;
        }

        var places = await db.ProductPlacesAsync([groupId], cancellationToken);
        var (main, sub) = groupId is { } named ? places.GetValueOrDefault(named) : default;
        var groups = await db.CertificateGroupIdsAsync(offered.Select(option => option.Id), cancellationToken);
        return offered.Where(option => CertificateCoverage.Covers([.. groups[option.Id]], main, sub)).ToList();
    }
}

internal sealed class GetProductCertificateHandler(IAdministrationDb db) : IHandler<GetProductCertificateQuery, ProductCertificateDetail>
{
    public async Task<Result<ProductCertificateDetail>> HandleAsync(GetProductCertificateQuery query, CancellationToken cancellationToken)
    {
        var rows = (query.IncludeDeleted ? db.ProductCertificatesIncludingDeleted() : db.ProductCertificates).AsNoTracking();
        var row = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new CertificateRow(candidate.Id, candidate.Code, candidate.Name, candidate.Description, candidate.Remarks, candidate.IsActive, candidate.IsDeleted, EF.Property<uint>(candidate, OperationsReads.VersionColumn)))
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return ProductCertificateSupport.NotFound;
        }

        var groups = (await db.CertificateGroupsAsync([row.Id], cancellationToken)).GetValueOrDefault(row.Id, CertificateGroups.None);
        return new ProductCertificateDetail(row.Id, row.Code, row.Name, row.Description, row.Remarks, groups.Main, groups.Sub, row.IsActive, row.IsDeleted, row.Version);
    }
}

internal sealed class CreateProductCertificateHandler(IAdministrationDb db) : IHandler<CreateProductCertificateCommand, ProductCertificateDetail>
{
    public async Task<Result<ProductCertificateDetail>> HandleAsync(CreateProductCertificateCommand command, CancellationToken cancellationToken)
    {
        var certificate = ProductCertificate.Create(command.Code!, command.Name!, command.Description, command.Remarks, command.IsActive);
        if (await ProductCertificateSupport.TakenAsync(db, certificate, cancellationToken) is { } taken)
        {
            return taken;
        }

        if (await ProductCertificateSupport.GroupRefusalAsync(db, null, command.MainGroupIds, command.SubGroupIds, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        db.ProductCertificates.Add(certificate);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ProductCertificateSupport.CodeTaken();
        }

        // The certificate has its company now, which the rows that belong to it take. Both saves are one transaction.
        if (await ProductCertificateSupport.ApplyGroupsAsync(db, certificate, command.MainGroupIds, command.SubGroupIds, cancellationToken) is { } added)
        {
            certificate.RecordRelatedChange($"Added the groups of Product certificate '{certificate.Name}'", null, added.After);
            await db.SaveChangesAsync(cancellationToken);
        }

        return await ProductCertificateSupport.DetailAsync(db, certificate, cancellationToken);
    }
}

internal sealed class UpdateProductCertificateHandler(IAdministrationDb db) : IHandler<UpdateProductCertificateCommand, ProductCertificateDetail>
{
    public async Task<Result<ProductCertificateDetail>> HandleAsync(UpdateProductCertificateCommand command, CancellationToken cancellationToken)
    {
        var certificate = await db.ProductCertificates.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (certificate is null)
        {
            return ProductCertificateSupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(certificate) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(certificate, version);

        certificate.Update(command.Code!, command.Name!, command.Description, command.Remarks);
        if (await ProductCertificateSupport.TakenAsync(db, certificate, cancellationToken) is { } taken)
        {
            return taken;
        }

        if (await ProductCertificateSupport.GroupRefusalAsync(db, certificate, command.MainGroupIds, command.SubGroupIds, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        _ = command.IsActive ? certificate.Activate() : certificate.Deactivate();

        if (await ProductCertificateSupport.ApplyGroupsAsync(db, certificate, command.MainGroupIds, command.SubGroupIds, cancellationToken) is { } changed)
        {
            certificate.RecordRelatedChange($"Updated the groups of Product certificate '{certificate.Name}'", changed.Before, changed.After);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ProductCertificateSupport.CodeTaken();
        }

        return await ProductCertificateSupport.DetailAsync(db, certificate, cancellationToken);
    }
}

internal sealed class SetProductCertificateActiveHandler(IAdministrationDb db) : IHandler<SetProductCertificateActiveCommand, ProductCertificateDetail>
{
    public Task<Result<ProductCertificateDetail>> HandleAsync(SetProductCertificateActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProductCertificateDetail>(db, async () =>
        {
            var certificate = await db.ProductCertificates.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (certificate is null)
            {
                return ProductCertificateSupport.NotFound;
            }

            _ = command.Active ? certificate.Activate() : certificate.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return await ProductCertificateSupport.DetailAsync(db, certificate, cancellationToken);
        });
}

internal sealed class DeleteProductCertificateHandler(IAdministrationDb db) : IHandler<DeleteProductCertificateCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteProductCertificateCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var certificate = await db.ProductCertificatesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (certificate is null)
            {
                return ProductCertificateSupport.NotFound;
            }

            if (!certificate.IsDeleted)
            {
                if (await db.UsesCertificateAsync(certificate.Id, cancellationToken))
                {
                    return ProductCertificateSupport.InUse;
                }

                db.ProductCertificates.Remove(certificate);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreProductCertificateHandler(IAdministrationDb db) : IHandler<RestoreProductCertificateCommand, ProductCertificateDetail>
{
    public Task<Result<ProductCertificateDetail>> HandleAsync(RestoreProductCertificateCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ProductCertificateDetail>(db, async () =>
        {
            var certificate = await db.ProductCertificatesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (certificate is null)
            {
                return ProductCertificateSupport.NotFound;
            }

            if (certificate.IsDeleted)
            {
                if (await ProductCertificateSupport.TakenAsync(db, certificate, cancellationToken) is { } taken)
                {
                    return taken;
                }

                var restored = certificate.Restore();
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
                    return ProductCertificateSupport.CodeTaken();
                }
            }

            return await ProductCertificateSupport.DetailAsync(db, certificate, cancellationToken);
        });
}

internal abstract class ProductCertificateInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : ProductCertificateInput
{
    protected ProductCertificateInputValidator()
    {
        RuleFor(certificate => certificate.Code).Cascade(CascadeMode.Stop)
            .Must(code => OrgText.CleanRequired(code).Length > 0).WithMessage("Enter the code.")
            .Must(ProductCertificate.IsCode).WithMessage($"The code is 1 to {ProductCertificate.MaxCode} letters, digits, hyphens or underscores, with no spaces.");

        RuleFor(certificate => certificate.Name).Cascade(CascadeMode.Stop)
            .Must(name => ProcurementText.TidyRequired(name).Length > 0).WithMessage("Enter the name.")
            .Must(name => ProcurementText.TidyRequired(name).Length <= ProductCertificate.MaxName).WithMessage($"The name can have at most {ProductCertificate.MaxName} characters.");

        RuleFor(certificate => certificate.Description)
            .Must(description => OrgText.CleanRequired(description).Length <= ProductCertificate.MaxDescription)
            .WithMessage($"The description can have at most {ProductCertificate.MaxDescription} characters.");

        RuleFor(certificate => certificate.Remarks)
            .Must(remarks => OrgText.CleanRequired(remarks).Length <= ProductCertificate.MaxRemarks)
            .WithMessage($"The remarks can have at most {ProductCertificate.MaxRemarks} characters.");

        RuleFor(certificate => certificate.MainGroupIds)
            .Must(ids => ids is null || ids.Count <= ProductCertificate.MaxGroups)
            .WithMessage($"A certificate can name at most {ProductCertificate.MaxGroups} main groups.");

        RuleFor(certificate => certificate.SubGroupIds)
            .Must(ids => ids is null || ids.Count <= ProductCertificate.MaxGroups)
            .WithMessage($"A certificate can name at most {ProductCertificate.MaxGroups} sub groups.");
    }
}

internal sealed class CreateProductCertificateCommandValidator : ProductCertificateInputValidator<CreateProductCertificateCommand>;

internal sealed class UpdateProductCertificateCommandValidator : ProductCertificateInputValidator<UpdateProductCertificateCommand>
{
    public UpdateProductCertificateCommandValidator() =>
        RuleFor(certificate => certificate.Version).NotNull().WithMessage("Send the version of the certificate you are changing.");
}

internal sealed class ListProductCertificatesQueryValidator : AbstractValidator<ListProductCertificatesQuery>
{
    public ListProductCertificatesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
