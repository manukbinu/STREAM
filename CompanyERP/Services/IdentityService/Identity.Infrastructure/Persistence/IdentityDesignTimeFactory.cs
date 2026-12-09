using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CompanyERP.Identity.Infrastructure.Persistence;

/// <summary>
/// Lets <c>dotnet ef migrations add</c> build the model without the application's host. It never connects to a database to do
/// that, so the connection string is only a placeholder; override with <c>ERP_EF_DESIGN_CONNECTION</c> if a command needs a real one.
/// </summary>
public sealed class IdentityDesignTimeFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ERP_EF_DESIGN_CONNECTION") ?? "Host=localhost;Database=design_time_only";

        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable(PersistenceConstants.MigrationsHistoryTable, DatabaseSchemas.Identity))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new IdentityDbContext(options, new OrgContext());
    }
}
