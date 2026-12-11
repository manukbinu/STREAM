using System.Linq.Expressions;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Countries;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Countries;

/// <summary>A country, as a row of the list and as one record: there is nothing more to it.</summary>
public sealed record CountryDetail(
    long Id,
    string Code,
    string Name,
    string? Alpha3Code,
    string? DialingCode,
    string? CurrencyCode,
    bool IsActive,
    bool IsDeleted,
    uint Version);

/// <summary>A country as a dropdown needs it, with its currency. One that is inactive or deleted is not offered, but still names the records that have it.</summary>
public sealed record CountryOption(string Code, string Name, bool IsActive, string? CurrencyCode);

/// <summary>What the form of a country sends.</summary>
public record CountryInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public string? Alpha3Code { get; init; }

    public string? DialingCode { get; init; }

    public string? CurrencyCode { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>The body of a save: the form, and the row version it was based on.</summary>
public sealed record UpdateCountryInput : CountryInput
{
    public uint? Version { get; init; }
}

internal static class CountryMapping
{
    private const string VersionProperty = "xmin";

    public static readonly Expression<Func<Country, CountryDetail>> DetailOf = country => new CountryDetail(
        country.Id,
        country.Code,
        country.Name,
        country.Alpha3Code,
        country.DialingCode,
        country.CurrencyCode,
        country.IsActive,
        country.IsDeleted,
        EF.Property<uint>(country, VersionProperty));

    public static CountryProfile ToProfile(this CountryInput input) => new(
        input.Code ?? string.Empty,
        input.Name ?? string.Empty,
        input.Alpha3Code,
        input.DialingCode,
        input.CurrencyCode);

    public static uint VersionOf(IAdministrationDb db, Country country) => db.Entry(country).Property<uint>(VersionProperty).CurrentValue;

    public static void ExpectVersion(IAdministrationDb db, Country country, uint version) =>
        db.Entry(country).Property<uint>(VersionProperty).OriginalValue = version;

    public static CountryDetail ToDetail(IAdministrationDb db, Country country) => new(
        country.Id,
        country.Code,
        country.Name,
        country.Alpha3Code,
        country.DialingCode,
        country.CurrencyCode,
        country.IsActive,
        country.IsDeleted,
        VersionOf(db, country));
}

internal static class CountryErrors
{
    public static readonly Error NotFound = Error.NotFound("country.not_found", "The country was not found.");

    public static Error CodeTaken() =>
        CommonErrors.ConflictOnField("country.code_taken", "code", "Another country already has this code.");

    public static Error NameTaken() =>
        CommonErrors.ConflictOnField("country.name_taken", "name", "Another country already has this name.");

    public static Error CodeFixed() =>
        CommonErrors.ConflictOnField("country.code_fixed", "code", "The code of a country cannot be changed, because records refer to it.");
}
