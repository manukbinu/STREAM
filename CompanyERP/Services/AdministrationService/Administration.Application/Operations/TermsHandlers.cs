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

/// <summary>A set of terms and conditions, as a row of the list and as one record.</summary>
public sealed record TermsDetail(
    long Id,
    string Title,
    string Body,
    string AppliesTo,
    bool IsActive,
    bool IsDeleted,
    long BranchId,
    string BranchName,
    uint Version);

/// <summary>A set of terms as a form offers it: the title for a dropdown, the wording for a table.</summary>
public sealed record TermsOption(long Id, string Title, string AppliesTo, string Body);

public record TermsInput
{
    public string? Title { get; init; }

    public string? Body { get; init; }

    public string? AppliesTo { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateTermsInput : TermsInput
{
    public uint? Version { get; init; }
}

public sealed record ListTermsListQuery(PageRequest Page, string? Status) : IQuery<PagedResult<TermsDetail>>;

/// <param name="For">"customer" or "supplier" for the terms that apply to one of them; nothing for all.</param>
public sealed record ListTermsOptionsQuery(string? For = null) : IQuery<IReadOnlyList<TermsOption>>;

public sealed record GetTermsQuery(long Id, bool IncludeDeleted = false) : IQuery<TermsDetail>;

public sealed record CreateTermsCommand : TermsInput, ICommand<TermsDetail>
{
    public CreateTermsCommand(TermsInput input)
        : base(input)
    {
    }
}

public sealed record UpdateTermsCommand : TermsInput, ICommand<TermsDetail>
{
    public UpdateTermsCommand(long id, uint? version, TermsInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetTermsActiveCommand(long Id, bool Active) : IRequest<TermsDetail>;

public sealed record DeleteTermsCommand(long Id) : IRequest<Unit>;

public sealed record RestoreTermsCommand(long Id) : IRequest<TermsDetail>;

internal static class TermsSupport
{
    public static readonly Error NotFound = Error.NotFound("terms.not_found", "The terms were not found.");

    public static Error TitleTaken() =>
        CommonErrors.ConflictOnField("terms.title_taken", "title", "Other terms already have this title.");

    public static readonly Error InUse = Error.Conflict("terms.in_use", "Customers or suppliers use these terms. Make them inactive instead of deleting them.");

    /// <summary>A row without the name of its branch, which is filled in afterwards.</summary>
    public static readonly Expression<Func<TermsAndConditions, TermsDetail>> RowOf = terms => new TermsDetail(
        terms.Id,
        terms.Title,
        terms.Body,
        terms.AppliesTo,
        terms.IsActive,
        terms.IsDeleted,
        terms.BranchId,
        string.Empty,
        EF.Property<uint>(terms, OperationsReads.VersionColumn));

    public static async Task<TermsDetail> DetailAsync(IAdministrationDb db, TermsAndConditions terms, CancellationToken cancellationToken)
    {
        var branches = await db.BranchNamesAsync([terms.BranchId], cancellationToken);
        return new TermsDetail(
            terms.Id,
            terms.Title,
            terms.Body,
            terms.AppliesTo,
            terms.IsActive,
            terms.IsDeleted,
            terms.BranchId,
            branches.GetValueOrDefault(terms.BranchId, string.Empty),
            db.VersionOf(terms));
    }

    public static async Task<Error?> TakenAsync(BranchReach reach, TermsAndConditions terms, long branchId, CancellationToken cancellationToken)
    {
        var id = terms.Id;
        var title = terms.NormalizedTitle;
        var others = (await reach.NamesakesAsync<TermsAndConditions>(branchId, cancellationToken)).Where(other => other.Id != id);

        return await others.AnyAsync(other => other.NormalizedTitle == title, cancellationToken) ? TitleTaken() : null;
    }
}

internal sealed class ListTermsListHandler(IAdministrationDb db, BranchReach reach)
    : IHandler<ListTermsListQuery, PagedResult<TermsDetail>>
{
    public async Task<Result<PagedResult<TermsDetail>>> HandleAsync(ListTermsListQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (await reach.VisibleAsync<TermsAndConditions>(status == StatusFilter.Deleted, cancellationToken)).AsNoTracking();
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
                EF.Functions.Like(SqlText.Lower(row.Title), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(row.Body), pattern, ListSupport.LikeEscape));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "appliesto" => rows.OrderedBy(row => row.AppliesTo, descending),
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => SqlText.Lower(row.Title), descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => SqlText.Lower(row.Title), descending),
            _ => rows.OrderedBy(row => SqlText.Lower(row.Title), descending),
        };

        var page = await ListSupport.PageAsync(ordered.Select(TermsSupport.RowOf), query.Page, cancellationToken);
        var branches = await db.BranchNamesAsync(page.Items.Select(item => item.BranchId), cancellationToken);
        var items = page.Items.Select(item => item with { BranchName = branches.GetValueOrDefault(item.BranchId, string.Empty) }).ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class ListTermsOptionsHandler(BranchReach reach)
    : IHandler<ListTermsOptionsQuery, IReadOnlyList<TermsOption>>
{
    public async Task<Result<IReadOnlyList<TermsOption>>> HandleAsync(ListTermsOptionsQuery query, CancellationToken cancellationToken)
    {
        var rows = (await reach.VisibleAsync<TermsAndConditions>(false, cancellationToken)).AsNoTracking().Where(row => row.IsActive);

        if (query.For is { Length: > 0 } audience)
        {
            var wanted = audience.Trim().ToLowerInvariant();
            rows = rows.Where(row => row.AppliesTo == wanted || row.AppliesTo == TermsAudiences.Both);
        }

        return await rows.OrderBy(row => row.Title)
            .Select(row => new TermsOption(row.Id, row.Title, row.AppliesTo, row.Body))
            .ToListAsync(cancellationToken);
    }
}

internal sealed class GetTermsHandler(IAdministrationDb db, BranchReach reach) : IHandler<GetTermsQuery, TermsDetail>
{
    public async Task<Result<TermsDetail>> HandleAsync(GetTermsQuery query, CancellationToken cancellationToken)
    {
        var row = await (await reach.VisibleAsync<TermsAndConditions>(query.IncludeDeleted, cancellationToken)).AsNoTracking()
            .Where(candidate => candidate.Id == query.Id)
            .Select(TermsSupport.RowOf)
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return TermsSupport.NotFound;
        }

        var branches = await db.BranchNamesAsync([row.BranchId], cancellationToken);
        return row with { BranchName = branches.GetValueOrDefault(row.BranchId, string.Empty) };
    }
}

internal sealed class CreateTermsHandler(IAdministrationDb db, BranchReach reach) : IHandler<CreateTermsCommand, TermsDetail>
{
    public async Task<Result<TermsDetail>> HandleAsync(CreateTermsCommand command, CancellationToken cancellationToken)
    {
        if (reach.SelectedBranch is not { } branchId)
        {
            return OperationsErrors.BranchRequired;
        }

        var terms = TermsAndConditions.Create(command.Title!, command.Body!, command.AppliesTo!, command.IsActive);
        if (await TermsSupport.TakenAsync(reach, terms, branchId, cancellationToken) is { } taken)
        {
            return taken;
        }

        db.TermsAndConditions.Add(terms);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return TermsSupport.TitleTaken();
        }

        return await TermsSupport.DetailAsync(db, terms, cancellationToken);
    }
}

internal sealed class UpdateTermsHandler(IAdministrationDb db, BranchReach reach) : IHandler<UpdateTermsCommand, TermsDetail>
{
    public async Task<Result<TermsDetail>> HandleAsync(UpdateTermsCommand command, CancellationToken cancellationToken)
    {
        var terms = await (await reach.VisibleAsync<TermsAndConditions>(false, cancellationToken))
            .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (terms is null)
        {
            return TermsSupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(terms) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(terms, version);
        await reach.PrepareWriteAsync<TermsAndConditions>(cancellationToken);

        terms.Update(command.Title!, command.Body!, command.AppliesTo!);
        if (await TermsSupport.TakenAsync(reach, terms, terms.BranchId, cancellationToken) is { } taken)
        {
            return taken;
        }

        _ = command.IsActive ? terms.Activate() : terms.Deactivate();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return TermsSupport.TitleTaken();
        }

        return await TermsSupport.DetailAsync(db, terms, cancellationToken);
    }
}

internal sealed class SetTermsActiveHandler(IAdministrationDb db, BranchReach reach) : IHandler<SetTermsActiveCommand, TermsDetail>
{
    public Task<Result<TermsDetail>> HandleAsync(SetTermsActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<TermsDetail>(db, async () =>
        {
            var terms = await (await reach.VisibleAsync<TermsAndConditions>(false, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (terms is null)
            {
                return TermsSupport.NotFound;
            }

            await reach.PrepareWriteAsync<TermsAndConditions>(cancellationToken);
            _ = command.Active ? terms.Activate() : terms.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return await TermsSupport.DetailAsync(db, terms, cancellationToken);
        });
}

internal sealed class DeleteTermsHandler(IAdministrationDb db, BranchReach reach) : IHandler<DeleteTermsCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteTermsCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var terms = await (await reach.VisibleAsync<TermsAndConditions>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (terms is null)
            {
                return TermsSupport.NotFound;
            }

            if (!terms.IsDeleted)
            {
                var id = terms.Id;
                var customers = db.AcrossBranches<Customer>();
                var suppliers = db.AcrossBranches<Supplier>();
                if (await db.CustomerTerms.AnyAsync(link => link.TermsId == id && customers.Any(customer => customer.Id == link.CustomerId), cancellationToken)
                    || await db.SupplierTerms.AnyAsync(link => link.TermsId == id && suppliers.Any(supplier => supplier.Id == link.SupplierId), cancellationToken))
                {
                    return TermsSupport.InUse;
                }

                await reach.PrepareWriteAsync<TermsAndConditions>(cancellationToken);
                db.TermsAndConditions.Remove(terms);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreTermsHandler(IAdministrationDb db, BranchReach reach) : IHandler<RestoreTermsCommand, TermsDetail>
{
    public Task<Result<TermsDetail>> HandleAsync(RestoreTermsCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<TermsDetail>(db, async () =>
        {
            var terms = await (await reach.VisibleAsync<TermsAndConditions>(true, cancellationToken))
                .FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (terms is null)
            {
                return TermsSupport.NotFound;
            }

            if (terms.IsDeleted)
            {
                await reach.PrepareWriteAsync<TermsAndConditions>(cancellationToken);
                if (await TermsSupport.TakenAsync(reach, terms, terms.BranchId, cancellationToken) is { } taken)
                {
                    return taken;
                }

                var restored = terms.Restore();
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
                    return TermsSupport.TitleTaken();
                }
            }

            return await TermsSupport.DetailAsync(db, terms, cancellationToken);
        });
}

internal abstract class TermsInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : TermsInput
{
    protected TermsInputValidator()
    {
        RuleFor(terms => terms.Title).Cascade(CascadeMode.Stop)
            .Must(title => OrgText.CleanRequired(title).Length > 0).WithMessage("Enter the title.")
            .Must(title => OrgText.CleanRequired(title).Length <= TermsAndConditions.MaxTitle).WithMessage($"The title can have at most {TermsAndConditions.MaxTitle} characters.");

        RuleFor(terms => terms.Body).Cascade(CascadeMode.Stop)
            .Must(body => OrgText.CleanRequired(body).Length > 0).WithMessage("Enter the terms.")
            .Must(body => OrgText.CleanRequired(body).Length <= TermsAndConditions.MaxBody).WithMessage($"The terms can have at most {TermsAndConditions.MaxBody} characters.");

        RuleFor(terms => terms.AppliesTo)
            .Must(value => TermsAudiences.All.Contains(OrgText.CleanRequired(value).ToLowerInvariant()))
            .WithMessage("Choose whether the terms apply to the customer, the supplier or both.");
    }
}

internal sealed class CreateTermsCommandValidator : TermsInputValidator<CreateTermsCommand>;

internal sealed class UpdateTermsCommandValidator : TermsInputValidator<UpdateTermsCommand>
{
    public UpdateTermsCommandValidator() =>
        RuleFor(terms => terms.Version).NotNull().WithMessage("Send the version of the terms you are changing.");
}

internal sealed class ListTermsListQueryValidator : AbstractValidator<ListTermsListQuery>
{
    public ListTermsListQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}

internal sealed class ListTermsOptionsQueryValidator : AbstractValidator<ListTermsOptionsQuery>
{
    public ListTermsOptionsQueryValidator() =>
        RuleFor(query => query.For)
            .Must(value => string.IsNullOrWhiteSpace(value) || value.Trim().ToLowerInvariant() is TermsAudiences.Customer or TermsAudiences.Supplier)
            .WithMessage("Ask for the terms of the customer or of the supplier.");
}
