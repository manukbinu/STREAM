using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Options;

namespace CompanyERP.Administration.Infrastructure.Persistence;

/// <summary>Lets <c>dotnet ef migrations add</c> build the model; it never connects, so the connection string is a placeholder.</summary>
public sealed class AdministrationDesignTimeFactory : IDesignTimeDbContextFactory<AdministrationDbContext>
{
    public AdministrationDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ERP_EF_DESIGN_CONNECTION") ?? "Host=localhost;Database=design_time_only";

        var options = new DbContextOptionsBuilder<AdministrationDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable(PersistenceConstants.MigrationsHistoryTable, DatabaseSchemas.Administration))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new AdministrationDbContext(options, new OrgContext(), TimeProvider.System, new NullCurrentUser(), Options.Create(new OutboxOptions()));
    }
}
