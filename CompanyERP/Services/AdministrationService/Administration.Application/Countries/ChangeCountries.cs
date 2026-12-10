using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Countries;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Countries;

/// <summary>Adds a country. Neither its code nor its name may be one a live country has.</summary>
public sealed record CreateCountryCommand : CountryInput, ICommand<CountryDetail>
{
    public CreateCountryCommand(CountryInput input)
        : base(input)
    {
    }
}

internal sealed class CreateCountryHandler(IAdministrationDb db) : IHandler<CreateCountryCommand, CountryDetail>
{
    public async Task<Result<CountryDetail>> HandleAsync(CreateCountryCommand command, CancellationToken cancellationToken)
    {
        var country = Country.Create(command.ToProfile(), command.IsActive);

        if (await db.Countries.AnyAsync(other => other.Code == country.Code, cancellationToken))
        {
            return CountryErrors.CodeTaken();
        }

        if (await db.NameIsTakenAsync(country.Name, null, cancellationToken))
        {
            return CountryErrors.NameTaken();
        }

        db.Countries.Add(country);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return CountryErrors.CodeTaken();
        }

        return CountryMapping.ToDetail(db, country);
    }
}

/// <summary>Saves the form over a country, if the version is the one that was read. The code cannot be changed.</summary>
public sealed record UpdateCountryCommand : CountryInput, ICommand<CountryDetail>
{
    public UpdateCountryCommand(long id, uint? version, CountryInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

internal sealed class UpdateCountryHandler(IAdministrationDb db) : IHandler<UpdateCountryCommand, CountryDetail>
{
    public async Task<Result<CountryDetail>> HandleAsync(UpdateCountryCommand command, CancellationToken cancellationToken)
    {
        var country = await db.Countries.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
        if (country is null)
        {
            return CountryErrors.NotFound;
        }

        var version = command.Version!.Value;
        if (CountryMapping.VersionOf(db, country) != version)
        {
            return CommonErrors.StaleRecord;
        }

        CountryMapping.ExpectVersion(db, country, version);

        if (OrgText.CleanCountryCode(command.Code) != country.Code)
        {
            return CountryErrors.CodeFixed();
        }

        if (await db.NameIsTakenAsync(OrgText.CleanRequired(command.Name), country.Id, cancellationToken))
        {
            return CountryErrors.NameTaken();
        }

        country.Update(command.ToProfile());
        _ = command.IsActive ? country.Activate() : country.Deactivate();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return CountryErrors.NameTaken();
        }

        return CountryMapping.ToDetail(db, country);
    }
}

/// <summary>Switches a country on or off. Safe to repeat.</summary>
public sealed record SetCountryActiveCommand(long Id, bool Active) : IRequest<CountryDetail>;

internal sealed class SetCountryActiveHandler(IAdministrationDb db) : IHandler<SetCountryActiveCommand, CountryDetail>
{
    public Task<Result<CountryDetail>> HandleAsync(SetCountryActiveCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CountryDetail>(db, async () =>
        {
            var country = await db.Countries.FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (country is null)
            {
                return CountryErrors.NotFound;
            }

            _ = command.Active ? country.Activate() : country.Deactivate();
            await db.SaveChangesAsync(cancellationToken);
            return CountryMapping.ToDetail(db, country);
        });
}

/// <summary>Deletes a country (a soft delete). Records that have it keep it, and go on showing its name. Safe to repeat.</summary>
public sealed record DeleteCountryCommand(long Id) : IRequest<Unit>;

internal sealed class DeleteCountryHandler(IAdministrationDb db) : IHandler<DeleteCountryCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(DeleteCountryCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<Unit>(db, async () =>
        {
            var country = await db.CountriesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (country is null)
            {
                return CountryErrors.NotFound;
            }

            if (!country.IsDeleted)
            {
                db.Countries.Remove(country);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Unit.Value;
        });
}

/// <summary>Brings a deleted country back, unless a live one now has its code or name. Safe to repeat.</summary>
public sealed record RestoreCountryCommand(long Id) : IRequest<CountryDetail>;

internal sealed class RestoreCountryHandler(IAdministrationDb db) : IHandler<RestoreCountryCommand, CountryDetail>
{
    public Task<Result<CountryDetail>> HandleAsync(RestoreCountryCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<CountryDetail>(db, async () =>
        {
            var country = await db.CountriesIncludingDeleted().FirstOrDefaultAsync(candidate => candidate.Id == command.Id, cancellationToken);
            if (country is null)
            {
                return CountryErrors.NotFound;
            }

            if (country.IsDeleted)
            {
                if (await db.Countries.AnyAsync(other => other.Code == country.Code, cancellationToken))
                {
                    return CountryErrors.CodeTaken();
                }

                if (await db.NameIsTakenAsync(country.Name, country.Id, cancellationToken))
                {
                    return CountryErrors.NameTaken();
                }

                var restored = country.Restore();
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
                    return CountryErrors.CodeTaken();
                }
            }

            return CountryMapping.ToDetail(db, country);
        });
}

internal static class CountryQueries
{
    /// <summary>Whether a live country, other than the one named, has this name in any case.</summary>
    public static Task<bool> NameIsTakenAsync(this IAdministrationDb db, string name, long? except, CancellationToken cancellationToken)
    {
        var lowered = name.ToLowerInvariant();
        return db.Countries.AnyAsync(other => SqlText.Lower(other.Name) == lowered && other.Id != except, cancellationToken);
    }
}
