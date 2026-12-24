using System.Text.Json;
using CompanyERP.Administration.Application.Financial;
using CompanyERP.Administration.Application.Settings;
using CompanyERP.Administration.Domain.Countries;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Administration.Domain.Themes;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Administration.Infrastructure.Persistence;

/// <summary>Creating and filling Administration's schema. Used by the DbMigrator and by tests; never by the running service.</summary>
public static partial class AdministrationDatabase
{
    /// <summary>How many companies are given their first year in one save: a few thousand rows at a time, not one transaction for a whole group of companies.</summary>
    private const int CompaniesPerSave = 25;

    /// <summary>
    /// Brings the schema up to date and seeds it: the look a new installation starts with (<see cref="SeedOrganizationLookAsync"/>), and for every company that has no
    /// financial year the one a new company starts with (<see cref="SeedFirstFinancialYearsAsync"/>). The test databases are not seeded (<paramref name="seedData"/>
    /// false): what is in them is the tests' own, and a test that wants a year or a look makes it. What the schema's own migrations leave to be made exact is made so in every database,
    /// seeded or not (<see cref="NormalizeSupplierNamesAsync"/>).
    /// </summary>
    public static async Task MigrateAndSeedAsync(IServiceProvider services, ILogger logger, bool seedData = true, CancellationToken cancellationToken = default)
    {
        await DatabaseMigration.MigrateAsync<AdministrationDbContext>(services, DatabaseRoles.AdministrationApp, logger, cancellationToken);
        await NormalizeSupplierNamesAsync(services, logger, cancellationToken);
        if (seedData)
        {
            await SeedOrganizationLookAsync(services, logger, cancellationToken);
            await SeedCountriesAsync(services, logger, cancellationToken);
            await SeedEmiratesAsync(services, logger, cancellationToken);
            await SeedFirstFinancialYearsAsync(services, logger, cancellationToken: cancellationToken);
            await SeedRfqTypesAsync(services, logger, cancellationToken);
            await SeedSupplierCategoriesAsync(services, logger, cancellationToken);
            await SeedChargeTypesAsync(services, logger, cancellationToken);
        }
    }

    /// <summary>
    /// Makes the normalized name of every supplier what the application writes (<see cref="ProcurementText.Normalize"/>: tidied and upper-cased), for the suppliers whose stored value differs. The migration
    /// that gave suppliers the column filled it in SQL, which is exact for plain letters and not for every accented one (the database and .NET capitalise a few differently), and a person finds a
    /// manufacturer by exactly this text. It looks at every supplier, deleted ones too, in every company and branch, runs in the migrator's system scope, and changes nothing else: no stamp of who and
    /// when, no entry in the activity log (it is not a change anybody made). Safe to run again; the second time it finds nothing.
    /// </summary>
    /// <returns>How many suppliers were given another normalized name.</returns>
    public static async Task<int> NormalizeSupplierNamesAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var db = scope.ServiceProvider.GetRequiredService<AdministrationDbContext>();

        var every = db.Suppliers.IgnoreQueryFilters([ErpFilters.Company, ErpFilters.Branch, ErpFilters.SoftDelete]);
        var stored = await every.AsNoTracking().Select(supplier => new { supplier.Id, supplier.Name, supplier.NormalizedName }).ToListAsync(cancellationToken);
        var wrong = stored
            .Select(supplier => (supplier.Id, Right: ProcurementText.Normalize(supplier.Name), supplier.NormalizedName))
            .Where(supplier => !string.Equals(supplier.Right, supplier.NormalizedName, StringComparison.Ordinal))
            .ToList();

        foreach (var group in wrong.GroupBy(supplier => supplier.Right, StringComparer.Ordinal))
        {
            foreach (var batch in group.Select(supplier => supplier.Id).Chunk(1000))
            {
                var ids = batch.ToList();
                var normalized = group.Key;
                await every.Where(supplier => ids.Contains(supplier.Id)).ExecuteUpdateAsync(set => set.SetProperty(supplier => supplier.NormalizedName, normalized), cancellationToken);
            }
        }

        if (wrong.Count > 0)
        {
            LogSupplierNamesNormalized(logger, wrong.Count);
        }

        return wrong.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Made the normalized name of {Count} suppliers what the application writes.")]
    private static partial void LogSupplierNamesNormalized(ILogger logger, int count);

    /// <summary>
    /// Gives a new installation its look, from the seed file (<c>Persistence/Seed/organization-look.json</c>, written from a running system by
    /// <c>scripts/db/export-look.sh</c>): the organization's defaults, which every person starts with, and the organization's themes, which everybody may apply.
    /// <para>
    /// It never takes a choice away from anybody: the defaults are added only where the organization has said nothing about any setting (not even something since
    /// removed), and a theme only where the organization has never had one of that name, so an administrator's changes, and what they deleted, stay as they left them.
    /// It is safe to run again, and finds nothing to do the second time.
    /// </para>
    /// </summary>
    /// <returns>How many defaults and how many themes were added.</returns>
    public static async Task<(int Defaults, int Themes)> SeedOrganizationLookAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        var look = ReadOrganizationLook();

        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var db = scope.ServiceProvider.GetRequiredService<AdministrationDbContext>();

        var defaults = 0;
        if (look.Defaults.Count > 0 && !await db.AppearancePolicies.IgnoreQueryFilters([ErpFilters.SoftDelete]).AnyAsync(cancellationToken))
        {
            db.AppearancePolicies.AddRange(look.Defaults);
            defaults = look.Defaults.Count;
        }

        var themes = 0;
        foreach (var theme in look.Themes)
        {
            var everHad = await db.Themes.IgnoreQueryFilters([ErpFilters.SoftDelete])
                .AnyAsync(existing => existing.Scope == ThemeScopes.Organization && existing.NormalizedName == theme.NormalizedName, cancellationToken);
            if (!everHad)
            {
                db.Themes.Add(theme);
                themes++;
            }
        }

        if (defaults + themes > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            LogLookGiven(logger, defaults, themes);
        }

        return (defaults, themes);
    }

    /// <summary>
    /// Adds the countries of ISO 3166-1 (<c>Persistence/Seed/countries.json</c>: code, name and ISO 4217 currency), so the country dropdowns have
    /// something to offer from the first day; the other details are for an administrator to fill in. A country whose code the table has ever had
    /// is not added again, deleted ones included. One that is there without a currency, and that nobody has ever changed, is given its
    /// currency; what an administrator has saved stays as they left it. So the seed is safe to run again.
    /// </summary>
    /// <returns>How many countries were added.</returns>
    public static async Task<int> SeedCountriesAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var stream = typeof(AdministrationDatabase).Assembly.GetManifestResourceStream("countries.json")
            ?? throw new InvalidOperationException("The seed file of the countries is not in the assembly.");
        var seed = await JsonSerializer.DeserializeAsync<List<SeedCountry>>(stream, JsonSerializerOptions.Web, cancellationToken) ?? [];

        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var db = scope.ServiceProvider.GetRequiredService<AdministrationDbContext>();

        var existing = await db.Countries.IgnoreQueryFilters([ErpFilters.SoftDelete]).ToListAsync(cancellationToken);
        var codes = existing.Select(country => country.Code).ToHashSet(StringComparer.Ordinal);
        var names = existing.Select(country => country.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var added = seed.Where(country => !codes.Contains(country.Code) && !names.Contains(country.Name))
            .Select(country => Country.Create(new CountryProfile(country.Code, country.Name, CurrencyCode: country.CurrencyCode)))
            .ToList();

        var currencies = seed.ToDictionary(country => country.Code, country => country.CurrencyCode, StringComparer.Ordinal);
        var filled = 0;
        foreach (var country in existing.Where(country => !country.IsDeleted && country.CurrencyCode is null && country.ModifiedAt is null))
        {
            if (currencies.GetValueOrDefault(country.Code) is { } currency)
            {
                country.Update(new CountryProfile(country.Code, country.Name, country.Alpha3Code, country.DialingCode, currency));
                filled++;
            }
        }

        if (added.Count > 0 || filled > 0)
        {
            db.Countries.AddRange(added);
            await db.SaveChangesAsync(cancellationToken);
            LogCountriesGiven(logger, added.Count, filled);
        }

        return added.Count;
    }

    private sealed record SeedCountry(string Code, string Name, string? CurrencyCode = null);

    /// <summary>Adds the emirates of <c>Persistence/Seed/emirates.json</c> that the table does not have yet. Safe to run again.</summary>
    /// <returns>How many emirates were added.</returns>
    public static async Task<int> SeedEmiratesAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var stream = typeof(AdministrationDatabase).Assembly.GetManifestResourceStream("emirates.json")
            ?? throw new InvalidOperationException("The seed file of the emirates is not in the assembly.");
        var seed = await JsonSerializer.DeserializeAsync<List<SeedEmirate>>(stream, JsonSerializerOptions.Web, cancellationToken) ?? [];

        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var db = scope.ServiceProvider.GetRequiredService<AdministrationDbContext>();

        var codes = (await db.Emirates.IgnoreQueryFilters([ErpFilters.SoftDelete]).Select(emirate => emirate.Code).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        var added = seed.Where(emirate => !codes.Contains(emirate.Code)).Select(emirate => Emirate.Create(emirate.Code, emirate.Name)).ToList();

        if (added.Count > 0)
        {
            db.Emirates.AddRange(added);
            await db.SaveChangesAsync(cancellationToken);
            LogEmiratesGiven(logger, added.Count);
        }

        return added.Count;
    }

    private sealed record SeedEmirate(string Code, string Name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Added {Count} emirates.")]
    private static partial void LogEmiratesGiven(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Added {Count} countries and gave {Filled} their currency.")]
    private static partial void LogCountriesGiven(ILogger logger, int count, int filled);

    /// <summary>The seed file, read from the assembly and judged by the settings registry.</summary>
    internal static OrganizationLook ReadOrganizationLook()
    {
        using var stream = typeof(AdministrationDatabase).Assembly.GetManifestResourceStream("organization-look.json")
            ?? throw new InvalidOperationException("The seed file of the organization's look is not in the assembly.");
        using var reader = new StreamReader(stream);
        return OrganizationLook.Read(reader.ReadToEnd());
    }

    /// <summary>
    /// Gives every company that has no financial year the year a company is made with (<see cref="FirstFinancialYear"/>): the calendar year that holds today, Open, with its
    /// monthly periods and the current one Open, so that the header has a year and a period to offer for it. A company that has any year at all keeps what it has, a deleted
    /// one included (somebody made that year and took it away: the seed does not bring it back); so the seed is safe to run again, and finds nothing to do the second time.
    /// It runs in the migrator's system scope, which states its reason, and is made by the system identity.
    /// </summary>
    /// <param name="services">Where the context, the clock and the organization scope come from.</param>
    /// <param name="logger">Says how many companies were given a year.</param>
    /// <param name="onlyCompanies">When given, only these companies are looked at (the tests', which share their database with other tests); the migrator gives none, and every company is.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>How many companies were given their year.</returns>
    public static async Task<int> SeedFirstFinancialYearsAsync(IServiceProvider services, ILogger logger, IReadOnlyCollection<long>? onlyCompanies = null, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var db = scope.ServiceProvider.GetRequiredService<AdministrationDbContext>();
        var time = scope.ServiceProvider.GetRequiredService<TimeProvider>();

        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var change = new StatusChange(now, SystemIdentity.SystemUserId, "System");

        var withYears = db.FinancialYears.IgnoreQueryFilters([ErpFilters.Company, ErpFilters.SoftDelete]).Select(year => year.CompanyId).Distinct();
        var companies = onlyCompanies is null ? db.Companies : db.Companies.Where(company => onlyCompanies.Contains(company.Id));
        var lacking = await companies.Where(company => !withYears.Contains(company.Id)).OrderBy(company => company.Id).Select(company => company.Id).ToListAsync(cancellationToken);

        foreach (var batch in lacking.Chunk(CompaniesPerSave))
        {
            foreach (var companyId in batch)
            {
                FirstFinancialYear.Add(db, companyId, today, change);
            }

            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
        }

        if (lacking.Count > 0)
        {
            LogFirstYearsGiven(logger, lacking.Count);
        }

        return lacking.Count;
    }

    /// <summary>
    /// Gives every company that has never had an RFQ type (deleted ones count) the four it starts with: EOI, RFQ, LTPA and FWA. A company that has any, or deleted them all, keeps
    /// what it has, so the seed is safe to run again and never brings back what somebody removed.
    /// </summary>
    /// <returns>How many companies were given the types.</returns>
    public static async Task<int> SeedRfqTypesAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var db = scope.ServiceProvider.GetRequiredService<AdministrationDbContext>();

        var withTypes = db.RfqTypes.IgnoreQueryFilters([ErpFilters.Company, ErpFilters.SoftDelete]).Select(type => type.CompanyId).Distinct();
        var lacking = await db.Companies.Where(company => !withTypes.Contains(company.Id)).OrderBy(company => company.Id).Select(company => company.Id).ToListAsync(cancellationToken);

        foreach (var companyId in lacking)
        {
            foreach (var (code, name, description) in RfqType.Defaults)
            {
                db.RfqTypes.Add(RfqType.CreateForCompany(companyId, code, name, description));
            }
        }

        if (lacking.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            LogRfqTypesGiven(logger, lacking.Count);
        }

        return lacking.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Gave {Count} companies the four RFQ types they start with.")]
    private static partial void LogRfqTypesGiven(ILogger logger, int count);

    /// <summary>
    /// Gives every company that has never had a charge type (deleted ones count) the six it starts with: Shipping, Handling, Customs duty, Insurance, Bank charges and Other. A company that has any, or deleted them all, keeps
    /// what it has, so the seed is safe to run again and never brings back what somebody removed.
    /// </summary>
    /// <returns>How many companies were given the types.</returns>
    public static async Task<int> SeedChargeTypesAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var db = scope.ServiceProvider.GetRequiredService<AdministrationDbContext>();

        var withTypes = db.ChargeTypes.IgnoreQueryFilters([ErpFilters.Company, ErpFilters.SoftDelete]).Select(type => type.CompanyId).Distinct();
        var lacking = await db.Companies.Where(company => !withTypes.Contains(company.Id)).OrderBy(company => company.Id).Select(company => company.Id).ToListAsync(cancellationToken);

        foreach (var companyId in lacking)
        {
            foreach (var (code, name, description) in ChargeType.Defaults)
            {
                db.ChargeTypes.Add(ChargeType.CreateForCompany(companyId, code, name, description));
            }
        }

        if (lacking.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            LogChargeTypesGiven(logger, lacking.Count);
        }

        return lacking.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Gave {Count} companies the six charge types they start with.")]
    private static partial void LogChargeTypesGiven(ILogger logger, int count);

    /// <summary>
    /// Gives every company that has never had a supplier category (deleted ones count) the five it starts with: Manufacturer, Exclusive, Stockist, Distributer and Local supplier. A company that has any, or deleted them all, keeps
    /// what it has, so the seed is safe to run again and never brings back what somebody removed.
    /// </summary>
    /// <returns>How many companies were given the types.</returns>
    public static async Task<int> SeedSupplierCategoriesAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var db = scope.ServiceProvider.GetRequiredService<AdministrationDbContext>();

        var withTypes = db.SupplierCategories.IgnoreQueryFilters([ErpFilters.Company, ErpFilters.SoftDelete]).Select(type => type.CompanyId).Distinct();
        var lacking = await db.Companies.Where(company => !withTypes.Contains(company.Id)).OrderBy(company => company.Id).Select(company => company.Id).ToListAsync(cancellationToken);

        foreach (var companyId in lacking)
        {
            foreach (var (code, name, description) in SupplierCategory.Defaults)
            {
                db.SupplierCategories.Add(SupplierCategory.CreateForCompany(companyId, code, name, description));
            }
        }

        if (lacking.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            LogSupplierCategoriesGiven(logger, lacking.Count);
        }

        return lacking.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Gave {Count} companies the five supplier categories they start with.")]
    private static partial void LogSupplierCategoriesGiven(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Gave {Count} companies the current financial year and period they did not have.")]
    private static partial void LogFirstYearsGiven(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Gave the installation its look: {Defaults} organization defaults and {Themes} organization theme(s).")]
    private static partial void LogLookGiven(ILogger logger, int defaults, int themes);
}
