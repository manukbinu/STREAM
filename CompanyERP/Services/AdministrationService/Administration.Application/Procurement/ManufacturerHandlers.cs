using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>A manufacturer, as a row of the list and as one record.</summary>
public sealed record ManufacturerDetail(long Id, string Name, string? CountryCode, string? EmirateCode, IReadOnlyList<string> Aliases, bool IsActive, bool IsDeleted, uint Version);

/// <summary>A manufacturer as a dropdown needs it.</summary>
public sealed record ManufacturerOption(long Id, string Name);

public record ManufacturerInput
{
    public string? Name { get; init; }

    public string? CountryCode { get; init; }

    /// <summary>One of the seven emirates, for a manufacturer in the United Arab Emirates. Sent for any other country it is dropped, as it is for suppliers and customers.</summary>
    public string? EmirateCode { get; init; }

    /// <summary>The other names the manufacturer goes by. Left out, it keeps the ones it has; an empty list takes them all away.</summary>
    public IReadOnlyList<string>? Aliases { get; init; }

    public bool IsActive { get; init; } = true;
}

public sealed record UpdateManufacturerInput : ManufacturerInput
{
    public uint? Version { get; init; }
}

public sealed record ListManufacturersQuery(PageRequest Page, string? Status) : IQuery<PagedResult<ManufacturerDetail>>;

public sealed record ListManufacturerOptionsQuery : IQuery<IReadOnlyList<ManufacturerOption>>;

public sealed record GetManufacturerQuery(long Id, bool IncludeDeleted = false) : IQuery<ManufacturerDetail>;

public sealed record CreateManufacturerCommand : ManufacturerInput, ICommand<ManufacturerDetail>
{
    public CreateManufacturerCommand(ManufacturerInput input)
        : base(input)
    {
    }
}

public sealed record UpdateManufacturerCommand : ManufacturerInput, ICommand<ManufacturerDetail>
{
    public UpdateManufacturerCommand(long id, uint? version, ManufacturerInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record SetManufacturerActiveCommand(long Id, bool Active) : IRequest<ManufacturerDetail>;

public sealed record DeleteManufacturerCommand(long Id) : IRequest<Unit>;

public sealed record RestoreManufacturerCommand(long Id) : IRequest<ManufacturerDetail>;

internal sealed record ManufacturerRow(long Id, string Name, string? CountryCode, string? EmirateCode, bool IsActive, bool IsDeleted, uint Version);

internal static class ManufacturerSupport
{
    public static readonly Error NotFound = Error.NotFound("manufacturer.not_found", "The manufacturer was not found.");

    public static Error NameTaken() =>
        CommonErrors.ConflictOnField("manufacturer.name_taken", "name", "Another manufacturer already has this name, or goes by it as another name.");

    public static Error AliasTaken() =>
        CommonErrors.ConflictOnField("manufacturer.alias_taken", "aliases", "Another manufacturer already has, or goes by, one of these names.");

    public static readonly Error InUse = Error.Conflict("manufacturer.in_use", "Items or suppliers use this manufacturer. Make it inactive instead of deleting it.");

    public static async Task<ManufacturerDetail> DetailAsync(IAdministrationDb db, Manufacturer manufacturer, CancellationToken cancellationToken)
    {
        var aliases = await db.ManufacturerAliasesAsync([manufacturer.Id], cancellationToken);
        return new ManufacturerDetail(
            manufacturer.Id,
            manufacturer.Name,
            manufacturer.CountryCode,
            manufacturer.EmirateCode,
            aliases.GetValueOrDefault(manufacturer.Id, []),
            manufacturer.IsActive,
            manufacturer.IsDeleted,
            db.VersionOf(manufacturer));
    }

    /// <summary>
    /// Why the emirate cannot be kept, or null: one that is not among the seven (they are reference data, <see cref="Emirate"/>). It is looked at only for the United Arab Emirates, because for any other
    /// country the emirate is dropped (<see cref="Emirate.CodeFor"/>), as it is for suppliers and customers.
    /// </summary>
    public static async Task<Error?> EmirateRefusalAsync(IAdministrationDb db, ManufacturerInput input, CancellationToken cancellationToken)
    {
        if (OrgText.CleanCountryCode(input.CountryCode) == Emirate.Country
            && OrgText.Clean(input.EmirateCode)?.ToUpperInvariant() is { } emirate
            && !await db.Emirates.AnyAsync(candidate => candidate.Code == emirate, cancellationToken))
        {
            return ProcurementErrors.OnField("manufacturer.emirate_unknown", "emirateCode", "Choose one of the emirates.");
        }

        return null;
    }

    /// <summary>The names the manufacturer may be found by that are not its own: tidied, each once, without its name.</summary>
    public static IReadOnlyList<string> OtherNames(Manufacturer manufacturer, IEnumerable<string>? typed) =>
        [.. ProcurementText.TidyAliases(typed).Where(alias => ProcurementText.Normalize(alias) != manufacturer.NormalizedName)];

    /// <summary>
    /// Whether another live manufacturer already goes by the name or one of the other names: a manufacturer is found by any of them, so each must find one. Manufacturers that
    /// are deleted keep their rows but are not looked at.
    /// </summary>
    public static async Task<Error?> TakenAsync(IAdministrationDb db, Manufacturer manufacturer, IReadOnlyList<string> otherNames, CancellationToken cancellationToken)
    {
        var id = manufacturer.Id;
        var name = manufacturer.NormalizedName;
        var keys = otherNames.Select(ProcurementText.Normalize).ToList();

        var others = db.Manufacturers.Where(other => other.Id != id);
        var theirNames = db.ManufacturerAliases.Where(alias => alias.ManufacturerId != id && others.Any(other => other.Id == alias.ManufacturerId));

        if (await others.AnyAsync(other => other.NormalizedName == name, cancellationToken) || await theirNames.AnyAsync(alias => alias.NormalizedAlias == name, cancellationToken))
        {
            return NameTaken();
        }

        if (keys.Count > 0
            && (await others.AnyAsync(other => keys.Contains(other.NormalizedName), cancellationToken)
                || await theirNames.AnyAsync(alias => keys.Contains(alias.NormalizedAlias), cancellationToken)))
        {
            return AliasTaken();
        }

        return null;
    }

    /// <summary>Makes the manufacturer's other names what the form says. Does not save.</summary>
    public static async Task<RelatedChange?> ApplyAliasesAsync(IAdministrationDb db, Manufacturer manufacturer, IReadOnlyList<string> wanted, CancellationToken cancellationToken)
    {
        var id = manufacturer.Id;
        var held = await db.ManufacturerAliases.Where(alias => alias.ManufacturerId == id).OrderBy(alias => alias.Alias).ToListAsync(cancellationToken);
        return ProcurementReads.SyncAliases(
            held,
            wanted,
            alias => alias.Alias,
            alias => db.ManufacturerAliases.Remove(alias),
            alias => db.ManufacturerAliases.Add(ManufacturerAlias.Create(manufacturer, alias)));
    }
}

internal sealed class ListManufacturersHandler(IAdministrationDb db) : IHandler<ListManufacturersQuery, PagedResult<ManufacturerDetail>>
{
    public async Task<Result<PagedResult<ManufacturerDetail>>> HandleAsync(ListManufacturersQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (status == StatusFilter.Deleted ? db.ManufacturersIncludingDeleted() : db.Manufacturers).AsNoTracking();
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
            var names = db.ManufacturerAliases.Where(alias => !alias.IsDeleted);
            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape)
                || names.Any(alias => alias.ManufacturerId == row.Id && EF.Functions.Like(SqlText.Lower(alias.Alias), pattern, ListSupport.LikeEscape)));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "countrycode" => rows.OrderedBy(row => row.CountryCode ?? string.Empty, descending),
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            _ => rows.OrderedBy(row => row.NormalizedName, descending),
        };

        var page = await ListSupport.PageAsync(
            ordered.Select(row => new ManufacturerRow(row.Id, row.Name, row.CountryCode, row.EmirateCode, row.IsActive, row.IsDeleted, EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);
        var aliases = await db.ManufacturerAliasesAsync(page.Items.Select(item => item.Id), cancellationToken);
        var items = page.Items
            .Select(item => new ManufacturerDetail(item.Id, item.Name, item.CountryCode, item.EmirateCode, aliases.GetValueOrDefault(item.Id, []), item.IsActive, item.IsDeleted, item.Version))
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class ListManufacturerOptionsHandler(IAdministrationDb db) : IHandler<ListManufacturerOptionsQuery, IReadOnlyList<ManufacturerOption>>
{
    public async Task<Result<IReadOnlyList<ManufacturerOption>>> HandleAsync(ListManufacturerOptionsQuery query, CancellationToken cancellationToken) =>
        await db.Manufacturers.AsNoTracking()
            .Where(row => row.IsActive)
            .OrderBy(row => row.NormalizedName)
            .Select(row => new ManufacturerOption(row.Id, row.Name))
            .ToListAsync(cancellationToken);
}

internal sealed class GetManufacturerHandler(IAdministrationDb db) : IHandler<GetManufacturerQuery, ManufacturerDetail>
{
    public async Task<Result<ManufacturerDetail>> HandleAsync(GetManufacturerQuery query, CancellationToken cancellationToken)
    {
        var rows = (query.IncludeDeleted ? db.ManufacturersIncludingDeleted() : db.Manufacturers).AsNoTracking();
        var row = await rows
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => new ManufacturerRow(candidate.Id, candidate.Name, candidate.CountryCode, candidate.EmirateCode, candidate.IsActive, candidate.IsDeleted, EF.Property<uint>(candidate, OperationsReads.VersionColumn)))
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return ManufacturerSupport.NotFound;
        }

        var aliases = await db.ManufacturerAliasesAsync([row.Id], cancellationToken);
        return new ManufacturerDetail(row.Id, row.Name, row.CountryCode, row.EmirateCode, aliases.GetValueOrDefault(row.Id, []), row.IsActive, row.IsDeleted, row.Version);
    }
}

internal sealed class CreateManufacturerHandler(IAdministrationDb db) : IHandler<CreateManufacturerCommand, ManufacturerDetail>
{
    public async Task<Result<ManufacturerDetail>> HandleAsync(CreateManufacturerCommand command, CancellationToken cancellationToken)
    {
        if (await ManufacturerSupport.EmirateRefusalAsync(db, command, cancellationToken) is { } unknown)
        {
            return unknown;
        }

        var manufacturer = Manufacturer.Create(command.Name!, command.CountryCode, command.IsActive, command.EmirateCode);
        var otherNames = ManufacturerSupport.OtherNames(manufacturer, command.Aliases);
        if (await ManufacturerSupport.TakenAsync(db, manufacturer, otherNames, cancellationToken) is { } taken)
        {
            return taken;
        }

        db.Manufacturers.Add(manufacturer);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ManufacturerSupport.NameTaken();
        }

        // The manufacturer has its company now, which the rows that belong to it take. Both saves are one transaction.
        if (await ManufacturerSupport.ApplyAliasesAsync(db, manufacturer, otherNames, cancellationToken) is { } added)
        {
            manufacturer.RecordRelatedChange($"Added the other names of Manufacturer '{manufacturer.Name}'", null, added.After);
            await db.SaveChangesAsync(cancellationToken);
        }

        return await ManufacturerSupport.DetailAsync(db, manufacturer, cancellationToken);
    }
}

internal sealed class UpdateManufacturerHandler(IAdministrationDb db) : IHandler<UpdateManufacturerCommand, ManufacturerDetail>
{
    public async Task<Result<ManufacturerDetail>> HandleAsync(UpdateManufacturerCommand command, CancellationToken cancellationToken)
    {
        var manufacturer = await db.Manufacturers.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (manufacturer is null)
        {
            return ManufacturerSupport.NotFound;
        }

        var version = command.Version!.Value;
        if (db.VersionOf(manufacturer) != version)
        {
            return CommonErrors.StaleRecord;
        }

        db.ExpectVersion(manufacturer, version);

        if (await ManufacturerSupport.EmirateRefusalAsync(db, command, cancellationToken) is { } unknown)
        {
            return unknown;
        }

        manufacturer.Update(command.Name!, command.CountryCode, command.EmirateCode);
        var id = manufacturer.Id;
        var held = await db.ManufacturerAliases.AsNoTracking().Where(alias => alias.ManufacturerId == id).Select(alias => alias.Alias).ToListAsync(cancellationToken);
        var otherNames = ManufacturerSupport.OtherNames(manufacturer, command.Aliases ?? held);
        if (await ManufacturerSupport.TakenAsync(db, manufacturer, otherNames, cancellationToken) is { } taken)
        {
            return taken;
        }

        _ = command.IsActive ? manufacturer.Activate() : manufacturer.Deactivate();

        if (command.Aliases is not null && await ManufacturerSupport.ApplyAliasesAsync(db, manufacturer, otherNames, cancellationToken) is { } changed)
        {
            manufacturer.RecordRelatedChange($"Updated the other names of Manufacturer '{manufacturer.Name}'", changed.Before, changed.After);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return ManufacturerSupport.NameTaken();
        }

        return await ManufacturerSupport.DetailAsync(db, manufacturer, cancellationToken);
    }
}

internal sealed class SetManufacturerActiveHandler(IAdministrationDb db) : IHandler<SetManufacturerActiveCommand, ManufacturerDetail>
{
    public Task<Result<ManufacturerDetail>> HandleAsync(SetManufacturerActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ManufacturerDetail>(db, async () =>
        {
            var manufacturer = await db.Manufacturers.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (manufacturer is null)
            {
                return ManufacturerSupport.NotFound;
            }

            _ = command.Active ? manufacturer.Activate() : manufacturer.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return await ManufacturerSupport.DetailAsync(db, manufacturer, cancellationToken);
        });
}

internal sealed class DeleteManufacturerHandler(IAdministrationDb db) : IHandler<DeleteManufacturerCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteManufacturerCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var manufacturer = await db.ManufacturersIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (manufacturer is null)
            {
                return ManufacturerSupport.NotFound;
            }

            if (!manufacturer.IsDeleted)
            {
                var id = manufacturer.Id;
                if (await db.Items.AnyAsync(item => item.ManufacturerId == id, cancellationToken)
                    || await db.SupplierManufacturers.AnyAsync(link => link.ManufacturerId == id, cancellationToken))
                {
                    return ManufacturerSupport.InUse;
                }

                db.Manufacturers.Remove(manufacturer);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

internal sealed class RestoreManufacturerHandler(IAdministrationDb db) : IHandler<RestoreManufacturerCommand, ManufacturerDetail>
{
    public Task<Result<ManufacturerDetail>> HandleAsync(RestoreManufacturerCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<ManufacturerDetail>(db, async () =>
        {
            var manufacturer = await db.ManufacturersIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (manufacturer is null)
            {
                return ManufacturerSupport.NotFound;
            }

            if (manufacturer.IsDeleted)
            {
                var id = manufacturer.Id;
                var held = await db.ManufacturerAliases.AsNoTracking().Where(alias => alias.ManufacturerId == id).Select(alias => alias.Alias).ToListAsync(cancellationToken);
                if (await ManufacturerSupport.TakenAsync(db, manufacturer, ManufacturerSupport.OtherNames(manufacturer, held), cancellationToken) is { } taken)
                {
                    return taken;
                }

                var restored = manufacturer.Restore();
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
                    return ManufacturerSupport.NameTaken();
                }
            }

            return await ManufacturerSupport.DetailAsync(db, manufacturer, cancellationToken);
        });
}

internal abstract class ManufacturerInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : ManufacturerInput
{
    protected ManufacturerInputValidator()
    {
        RuleFor(manufacturer => manufacturer.Name).Cascade(CascadeMode.Stop)
            .Must(name => ProcurementText.TidyRequired(name).Length > 0).WithMessage("Enter the name.")
            .Must(name => ProcurementText.TidyRequired(name).Length <= Manufacturer.MaxName).WithMessage($"The name can have at most {Manufacturer.MaxName} characters.");

        RuleFor(manufacturer => manufacturer.CountryCode)
            .Must(value => OrgText.Clean(value) is null || OrgText.IsCountryCode(value))
            .WithMessage("Choose a country.");

        RuleFor(manufacturer => manufacturer.Aliases)
            .Must(aliases => aliases is null || aliases.Count <= ProcurementText.MaxAliases)
            .WithMessage($"A manufacturer can have at most {ProcurementText.MaxAliases} other names.");
        RuleForEach(manufacturer => manufacturer.Aliases)
            .Must(alias => ProcurementText.TidyRequired(alias).Length <= ProcurementText.MaxAlias)
            .WithMessage($"A name can have at most {ProcurementText.MaxAlias} characters.");
    }
}

internal sealed class CreateManufacturerCommandValidator : ManufacturerInputValidator<CreateManufacturerCommand>;

internal sealed class UpdateManufacturerCommandValidator : ManufacturerInputValidator<UpdateManufacturerCommand>
{
    public UpdateManufacturerCommandValidator() =>
        RuleFor(manufacturer => manufacturer.Version).NotNull().WithMessage("Send the version of the manufacturer you are changing.");
}

internal sealed class ListManufacturersQueryValidator : AbstractValidator<ListManufacturersQuery>
{
    public ListManufacturersQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
