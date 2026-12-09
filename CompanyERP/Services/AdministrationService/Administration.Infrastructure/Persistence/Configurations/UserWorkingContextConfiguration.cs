using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.WorkingContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class UserWorkingContextConfiguration : IEntityTypeConfiguration<UserWorkingContext>
{
    public void Configure(EntityTypeBuilder<UserWorkingContext> builder)
    {
        builder.ToTable("user_working_contexts");

        // user_id names a user of the Identity service. It is a plain column, not a foreign key: no key crosses a service boundary.
        builder.Property(context => context.UserId).IsRequired();
        builder.Property(context => context.WorkingCompanyId).IsRequired();
        builder.Property(context => context.UsedAt).HasColumnType("timestamp with time zone").IsRequired();

        builder.HasOne<Company>().WithMany().HasForeignKey(context => context.WorkingCompanyId).OnDelete(DeleteBehavior.Restrict);

        // The remembered branch is a branch of the remembered company: the database refuses any other, whatever wrote the row. With no branch remembered the
        // key is not checked (a composite key with a null part is not), which is exactly what "none chosen" means.
        builder.HasOne<Branch>()
            .WithMany()
            .HasForeignKey(context => new { context.LastBranchId, context.WorkingCompanyId })
            .HasPrincipalKey(branch => new { branch.Id, branch.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // The remembered period is a period of the remembered company, in the same way: the database refuses any other, and with none remembered the key is not checked.
        builder.HasOne<FinancialPeriod>()
            .WithMany()
            .HasForeignKey(context => new { context.LastFinancialPeriodId, context.WorkingCompanyId })
            .HasPrincipalKey(period => new { period.Id, period.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // One live row per person and company. Reading a person's rows finds them by user, so the key starts with it.
        builder.HasIndex(context => new { context.UserId, context.WorkingCompanyId })
            .IsUnique()
            .HasDatabaseName("ux_user_working_contexts_user_id_working_company_id")
            .HasFilter("is_deleted = false");
    }
}
