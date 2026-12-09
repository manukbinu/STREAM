using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Identity.Infrastructure.Persistence.Configurations;

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");

        builder.Property(role => role.Code).HasMaxLength(100).IsRequired();
        builder.Property(role => role.Name).HasMaxLength(100).IsRequired();
        builder.Property(role => role.Description).HasMaxLength(500);

        builder.HasIndex(role => role.Code).IsUnique().HasDatabaseName("ux_roles_code").HasFilter("is_deleted = false");
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles");

        builder.HasOne<User>().WithMany().HasForeignKey(assignment => assignment.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Role>().WithMany().HasForeignKey(assignment => assignment.RoleId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(assignment => new { assignment.UserId, assignment.RoleId })
            .IsUnique()
            .HasDatabaseName("ux_user_roles_user_role")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class PermissionActionConfiguration : IEntityTypeConfiguration<PermissionAction>
{
    public void Configure(EntityTypeBuilder<PermissionAction> builder)
    {
        builder.ToTable("permission_actions");

        builder.Property(action => action.Code).HasMaxLength(50).IsRequired();
        builder.Property(action => action.Name).HasMaxLength(100).IsRequired();

        builder.HasIndex(action => action.Code).IsUnique().HasDatabaseName("ux_permission_actions_code").HasFilter("is_deleted = false");
    }
}

internal sealed class PermissionNodeConfiguration : IEntityTypeConfiguration<PermissionNode>
{
    public void Configure(EntityTypeBuilder<PermissionNode> builder)
    {
        builder.ToTable("permission_nodes");

        builder.Property(node => node.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(node => node.Code).HasMaxLength(200).IsRequired();
        builder.Property(node => node.Name).HasMaxLength(100).IsRequired();
        builder.Property(node => node.Icon).HasMaxLength(50);
        builder.Property(node => node.Route).HasMaxLength(200);
        builder.Property(node => node.IsPersonal).IsRequired().HasDefaultValue(false);

        builder.HasOne<PermissionNode>().WithMany().HasForeignKey(node => node.ParentId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(node => node.Code).IsUnique().HasDatabaseName("ux_permission_nodes_code").HasFilter("is_deleted = false");
        builder.HasIndex(node => node.ParentId).HasDatabaseName("ix_permission_nodes_parent_id");
    }
}

internal sealed class PermissionEntryConfiguration : IEntityTypeConfiguration<PermissionEntry>
{
    public void Configure(EntityTypeBuilder<PermissionEntry> builder)
    {
        builder.ToTable("permissions");

        builder.Property(permission => permission.Code).HasMaxLength(260).IsRequired();

        builder.HasOne<PermissionNode>().WithMany().HasForeignKey(permission => permission.PageNodeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PermissionAction>().WithMany().HasForeignKey(permission => permission.ActionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(permission => permission.Code).IsUnique().HasDatabaseName("ux_permissions_code").HasFilter("is_deleted = false");
        builder.HasIndex(permission => new { permission.PageNodeId, permission.ActionId })
            .IsUnique()
            .HasDatabaseName("ux_permissions_page_action")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class RoleGrantConfiguration : IEntityTypeConfiguration<RoleGrant>
{
    public void Configure(EntityTypeBuilder<RoleGrant> builder)
    {
        builder.ToTable("role_permissions");

        builder.HasOne<Role>().WithMany().HasForeignKey(grant => grant.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PermissionNode>().WithMany().HasForeignKey(grant => grant.NodeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PermissionAction>().WithMany().HasForeignKey(grant => grant.ActionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(grant => new { grant.RoleId, grant.NodeId, grant.ActionId })
            .IsUnique()
            .HasDatabaseName("ux_role_permissions_role_node_action")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class UserPermissionRuleConfiguration : IEntityTypeConfiguration<UserPermissionRule>
{
    public void Configure(EntityTypeBuilder<UserPermissionRule> builder)
    {
        builder.ToTable("user_permissions");

        builder.Property(rule => rule.Effect).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(rule => rule.Reason).HasMaxLength(500);

        builder.HasOne<User>().WithMany().HasForeignKey(rule => rule.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PermissionNode>().WithMany().HasForeignKey(rule => rule.NodeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PermissionAction>().WithMany().HasForeignKey(rule => rule.ActionId).OnDelete(DeleteBehavior.Restrict);

        // One effect per user, node and action: turning a grant into a denial replaces it rather than adding a contradiction.
        builder.HasIndex(rule => new { rule.UserId, rule.NodeId, rule.ActionId })
            .IsUnique()
            .HasDatabaseName("ux_user_permissions_user_node_action")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class AuthzChangeConfiguration : IEntityTypeConfiguration<AuthzChange>
{
    public void Configure(EntityTypeBuilder<AuthzChange> builder)
    {
        builder.ToTable("authz_changes");

        builder.Property(change => change.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();

        // PostgreSQL fills this in with the inserting transaction's id; the application never sets it.
        builder.Property(change => change.TransactionId)
            .HasColumnType("bigint")
            .ValueGeneratedOnAdd()
            .HasDefaultValueSql("(pg_current_xact_id()::text)::bigint");

        builder.HasIndex(change => change.TransactionId).HasDatabaseName("ix_authz_changes_transaction_id");
    }
}
