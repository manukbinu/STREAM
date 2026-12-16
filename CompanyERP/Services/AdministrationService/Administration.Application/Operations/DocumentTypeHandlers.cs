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

/// <summary>A document type, as a row of the list and as one record.</summary>
public sealed record DocumentTypeDetail(
    long Id,
    string Name,
    bool IsActive,
    bool IsDeleted,
    long BranchId,
    string BranchName,
    uint Version);

/// <summary>A document type as a dropdown needs it.</summary>
public sealed record DocumentTypeOption(long Id, string Name);

public record DocumentTypeInput
{
    public string? Name { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateDocumentTypeInput : DocumentTypeInput
{
    public uint? Version { get; init; }
}

public sealed record ListDocumentTypesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<DocumentTypeDetail>>;

public sealed record ListDocumentTypeOptionsQuery : IQuery<IReadOnlyList<DocumentTypeOption>>;

public sealed record GetDocumentTypeQuery(long Id, bool IncludeDeleted = false) : IQuery<DocumentTypeDetail>;

public sealed record CreateDocumentTypeCommand : DocumentTypeInput, ICommand<DocumentTypeDetail>
{
    public CreateDocumentTypeCommand(DocumentTypeInput input)
        : base(input)
    {
    }
}

public sealed record UpdateDocumentTypeCommand : DocumentTypeInput, ICommand<DocumentTypeDetail>
{
    public UpdateDocumentTypeCommand(long id, uint? version, DocumentTypeInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetDocumentTypeActiveCommand(long Id, bool Active) : IRequest<DocumentTypeDetail>;

public sealed record DeleteDocumentTypeCommand(long Id) : IRequest<Unit>;

public sealed record RestoreDocumentTypeCommand(long Id) : IRequest<DocumentTypeDetail>;

internal static class DocumentTypeSupport
{
    public static readonly Error NotFound = Error.NotFound("document_type.not_found", "The document type was not found.");

    public static Error NameTaken() =>
        CommonErrors.ConflictOnField("document_type.name_taken", "name", "Another document type already has this name.");

    public static readonly Error InUse = Error.Conflict("document_type.in_use", "Customer, supplier or RFQ documents use this type. Make it inactive instead of deleting it.");

    /// <summary>A row without the name of its branch, which is filled in afterwards.</summary>
    public static readonly Expression<Func<DocumentType, DocumentTypeDetail>> RowOf = type => new DocumentTypeDetail(
        type.Id,
        type.Name,
        type.IsActive,
        type.IsDeleted,
        type.BranchId,
        string.Empty,
        EF.Property<uint>(type, OperationsReads.VersionColumn));

    public static async Task<DocumentTypeDetail> DetailAsync(IAdministrationDb db, DocumentType type, CancellationToken cancellationToken)
    {
        var branches = await db.BranchNamesAsync([type.BranchId], cancellationToken);
        return new DocumentTypeDetail(
            type.Id,
            type.Name,
            type.IsActive,
            type.IsDeleted,
            type.BranchId,
            branches.GetValueOrDefault(type.BranchId, string.Empty),
            db.VersionOf(type));
    }

    public static async Task<Error?> TakenAsync(BranchReach reach, DocumentType type, long branchId, CancellationToken cancellationToken)
    {
        var id = type.Id;
        var name = type.NormalizedName;
        var others = (await reach.NamesakesAsync<DocumentType>(branchId, cancellationToken)).Where(other => other.Id != id);

        return await others.AnyAsync(other => other.NormalizedName == name, cancellationToken) ? NameTaken() : null;
    }
}

internal sealed class ListDocumentTypesHandler(IAdministrationDb db, BranchReach reach)
    : IHandler<ListDocumentTypesQuery, PagedResult<DocumentTypeDetail>>
{
    public async Task<Result<PagedResult<DocumentTypeDetail>>> HandleAsync(ListDocumentTypesQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (await reach.VisibleAsync<DocumentType>(status == StatusFilter.Deleted, cancellationToken)).AsNoTracking();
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
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => SqlText.Lower(row.Name), descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => SqlText.Lower(row.Name), descending),
            _ => rows.OrderedBy(row => SqlText.Lower(row.Name), descending),
        };

        var page = await ListSupport.PageAsync(ordered.Select(DocumentTypeSupport.RowOf), query.Page, cancellationToken);
        var branches = await db.BranchNamesAsync(page.Items.Select(item => item.BranchId), cancellationToken);
        var items = page.Items.Select(item => item with { BranchName = branches.GetValueOrDefault(item.BranchId, string.Empty) }).ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class ListDocumentTypeOptionsHandler(BranchReach reach)
    : IHandler<ListDocumentTypeOptionsQuery, IReadOnlyList<DocumentTypeOption>>
{
    public async Task<Result<IReadOnlyList<DocumentTypeOption>>> HandleAsync(ListDocumentTypeOptionsQuery query, CancellationToken cancellationToken) =>
        await (await reach.VisibleAsync<DocumentType>(false, cancellationToken)).AsNoTracking()
            .Where(row => row.IsActive)
            .OrderBy(row => row.Name)
            .Select(row => new DocumentTypeOption(row.Id, row.Name))
            .ToListAsync(cancellationToken);
}

internal sealed class GetDocumentTypeHandler(IAdministrationDb db, BranchReach reach) : IHandler<GetDocumentTypeQuery, DocumentTypeDetail>
{
    public async Task<Result<DocumentTypeDetail>> HandleAsync(GetDocumentTypeQuery query, CancellationToken cancellationToken)
    {
        var row = await (await reach.VisibleAsync<DocumentType>(query.IncludeDeleted, cancellationToken)).AsNoTracking()
            .Where(candidate => candidate.Id == query.Id)
            .Select(DocumentTypeSupport.RowOf)
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return DocumentTypeSupport.NotFound;
        }

        var branches = await db.BranchNamesAsync([row.BranchId], cancellationToken);
        return row with { BranchName = branches.GetValueOrDefault(row.BranchId, string.Empty) };
    }
}

internal sealed class CreateDocumentTypeHandler(IAdministrationDb db, BranchReach reach) : IHandler<CreateDocumentTypeCommand, DocumentTypeDetail>
{
    public async Task<Result<DocumentTypeDetail>> HandleAsync(CreateDocumentTypeCommand command, CancellationToken cancellationToken)
    {
        if (reach.SelectedBranch is not { } branchId)
        {
            return OperationsErrors.BranchRequired;
        }

        var type = DocumentType.Create(command.Name!, command.IsActive);
        if (await DocumentTypeSupport.TakenAsync(reach, type, branchId, cancellationToken) is { } taken)
        {
            return taken;
        }

        db.DocumentTypes.Add(type);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return DocumentTypeSupport.NameTaken();
        }

        return await DocumentTypeSupport.DetailAsync(db, type, cancellationToken);
    }
}

internal sealed class UpdateDocumentTypeHandler(IAdministrationDb db, BranchReach reach) : IHandler<UpdateDocumentTypeCommand, DocumentTypeDetail>
{
    public async Task<Result<DocumentTypeDetail>> HandleAsync(UpdateDocumentTypeCommand command, CancellationToken cancellationToken)
    {
        var type = await (await reach.VisibleAsync<DocumentType>(false, cancellationToken))
            .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (type is null)
        {
            return DocumentTypeSupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(type) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(type, version);
        await reach.PrepareWriteAsync<DocumentType>(cancellationToken);

        type.Update(command.Name!);
        if (await DocumentTypeSupport.TakenAsync(reach, type, type.BranchId, cancellationToken) is { } taken)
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
            return DocumentTypeSupport.NameTaken();
        }

        return await DocumentTypeSupport.DetailAsync(db, type, cancellationToken);
    }
}

internal sealed class SetDocumentTypeActiveHandler(IAdministrationDb db, BranchReach reach) : IHandler<SetDocumentTypeActiveCommand, DocumentTypeDetail>
{
    public Task<Result<DocumentTypeDetail>> HandleAsync(SetDocumentTypeActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<DocumentTypeDetail>(db, async () =>
        {
            var type = await (await reach.VisibleAsync<DocumentType>(false, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return DocumentTypeSupport.NotFound;
            }

            await reach.PrepareWriteAsync<DocumentType>(cancellationToken);
            _ = command.Active ? type.Activate() : type.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return await DocumentTypeSupport.DetailAsync(db, type, cancellationToken);
        });
}

internal sealed class DeleteDocumentTypeHandler(IAdministrationDb db, BranchReach reach) : IHandler<DeleteDocumentTypeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteDocumentTypeCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var type = await (await reach.VisibleAsync<DocumentType>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return DocumentTypeSupport.NotFound;
            }

            if (!type.IsDeleted)
            {
                var id = type.Id;
                var customers = db.AcrossBranches<Customer>();
                var suppliers = db.AcrossBranches<Supplier>();
                if (await db.CustomerDocuments.AnyAsync(document => document.DocumentTypeId == id && customers.Any(customer => customer.Id == document.CustomerId), cancellationToken)
                    || await db.SupplierDocuments.AnyAsync(document => document.DocumentTypeId == id && suppliers.Any(supplier => supplier.Id == document.SupplierId), cancellationToken)
                    || await db.UsesDocumentTypeAsync(id, cancellationToken))
                {
                    return DocumentTypeSupport.InUse;
                }

                await reach.PrepareWriteAsync<DocumentType>(cancellationToken);
                db.DocumentTypes.Remove(type);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreDocumentTypeHandler(IAdministrationDb db, BranchReach reach) : IHandler<RestoreDocumentTypeCommand, DocumentTypeDetail>
{
    public Task<Result<DocumentTypeDetail>> HandleAsync(RestoreDocumentTypeCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<DocumentTypeDetail>(db, async () =>
        {
            var type = await (await reach.VisibleAsync<DocumentType>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (type is null)
            {
                return DocumentTypeSupport.NotFound;
            }

            if (type.IsDeleted)
            {
                await reach.PrepareWriteAsync<DocumentType>(cancellationToken);
                if (await DocumentTypeSupport.TakenAsync(reach, type, type.BranchId, cancellationToken) is { } taken)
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
                    return DocumentTypeSupport.NameTaken();
                }
            }

            return await DocumentTypeSupport.DetailAsync(db, type, cancellationToken);
        });
}

internal abstract class DocumentTypeInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : DocumentTypeInput
{
    protected DocumentTypeInputValidator() =>
        RuleFor(type => type.Name).Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the name.")
            .Must(name => OrgText.CleanRequired(name).Length <= DocumentType.MaxName).WithMessage($"The name can have at most {DocumentType.MaxName} characters.");
}

internal sealed class CreateDocumentTypeCommandValidator : DocumentTypeInputValidator<CreateDocumentTypeCommand>;

internal sealed class UpdateDocumentTypeCommandValidator : DocumentTypeInputValidator<UpdateDocumentTypeCommand>
{
    public UpdateDocumentTypeCommandValidator() =>
        RuleFor(type => type.Version).NotNull().WithMessage("Send the version of the document type you are changing.");
}

internal sealed class ListDocumentTypesQueryValidator : AbstractValidator<ListDocumentTypesQuery>
{
    public ListDocumentTypesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
