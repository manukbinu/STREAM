using System.Reflection;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Audit.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Architecture.Tests;

/// <summary>
/// The persistence standards, enforced on the code so a new service or entity cannot quietly skip them:
/// every entity carries the eight audit columns, and every DbContext applies the platform conventions.
/// (The database itself is checked separately, against the real schema, by the persistence tests.)
/// </summary>
public sealed class PersistenceConventionRules
{
    public static TheoryData<string> Services => ["Identity", "Administration", "Audit"];

    [Theory]
    [MemberData(nameof(Services))]
    public void Every_entity_in_a_domain_project_derives_from_AuditableEntity(string service)
    {
        var offenders = Assembly.Load($"CompanyERP.{service}.Domain")
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(Entity).IsAssignableFrom(type))
            .Where(type => !typeof(AuditableEntity).IsAssignableFrom(type))
            .Select(type => type.FullName)
            .ToList();

        offenders.ShouldBeEmpty("an entity must derive from AuditableEntity so its table gets the eight standard audit columns");
    }

    [Theory]
    [MemberData(nameof(Services))]
    public void Every_DbContext_derives_from_ErpDbContext(string service)
    {
        var offenders = Assembly.Load($"CompanyERP.{service}.Infrastructure")
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(DbContext).IsAssignableFrom(type))
            .Where(type => !typeof(ErpDbContext).IsAssignableFrom(type))
            .Select(type => type.FullName)
            .ToList();

        offenders.ShouldBeEmpty("ErpDbContext applies the audit columns, soft delete, ids, concurrency, the outbox and the isolation filters");
    }

    [Fact]
    public void Every_entity_type_in_every_model_is_auditable()
    {
        var contexts = new DbContext[]
        {
            new IdentityDesignTimeFactory().CreateDbContext([]),
            new AdministrationDesignTimeFactory().CreateDbContext([]),
            new AuditDesignTimeFactory().CreateDbContext([]),
        };

        var offenders = new List<string>();
        foreach (var context in contexts)
        {
            using (context)
            {
                offenders.AddRange(context.Model.GetEntityTypes()
                    .Where(entityType => !typeof(AuditableEntity).IsAssignableFrom(entityType.ClrType))
                    .Select(entityType => $"{context.GetType().Name}: {entityType.ClrType.Name}"));
            }
        }

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Soft_delete_is_a_named_filter_on_every_entity_so_it_can_be_lifted_without_touching_isolation()
    {
        using var context = new IdentityDesignTimeFactory().CreateDbContext([]);

        foreach (var entityType in context.Model.GetEntityTypes())
        {
            entityType.GetDeclaredQueryFilters().Select(filter => filter.Key).ShouldContain(ErpFilters.SoftDelete, entityType.ClrType.Name);
        }
    }
}
