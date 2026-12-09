using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CompanyERP.Audit.Infrastructure.Persistence;

/// <summary>Lets <c>dotnet ef migrations add</c> build the model; it never connects, so the connection string is a placeholder.</summary>
public sealed class AuditDesignTimeFactory : IDesignTimeDbContextFactory<AuditDbContext>
{
    public AuditDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ERP_EF_DESIGN_CONNECTION") ?? "Host=localhost;Database=design_time_only";

        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable(PersistenceConstants.MigrationsHistoryTable, DatabaseSchemas.Activity))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new AuditDbContext(options, new OrgContext());
    }
}
