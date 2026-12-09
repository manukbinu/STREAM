using System.Reflection;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;

namespace CompanyERP.Architecture.Tests;

/// <summary>
/// The table standard for company, branch and financial period columns, enforced on the code so a module cannot drift from it. A table takes the
/// base entity that matches what it is (<c>CompanyEntity</c>, <c>BranchEntity</c>, <c>FinancialPeriodEntity</c>, <c>BranchFinancialPeriodEntity</c>)
/// and the platform adds the columns, the keys, the indexes, the stamping and the write guards. Nobody writes the columns by hand.
/// </summary>
public sealed class ScopeRules
{
    private static readonly string[] DomainAssemblies = ["CompanyERP.Identity.Domain", "CompanyERP.Administration.Domain", "CompanyERP.Audit.Domain"];

    /// <summary>Entities allowed to hold the scope as plain values, each for a stated reason.</summary>
    private static readonly Dictionary<string, string> PlainByDesign = new()
    {
        ["ActivityLog"] = "it lives in its own database and records what was: the values are history, not references",
    };

    private static readonly (string Property, Type Interface)[] ScopeColumns =
    [
        (nameof(ICompanyScoped.CompanyId), typeof(ICompanyScoped)),
        (nameof(IBranchScoped.BranchId), typeof(IBranchScoped)),
        (nameof(IFinancialPeriodScoped.FinancialPeriodId), typeof(IFinancialPeriodScoped)),
    ];

    private static List<Type> Entities(IEnumerable<Type> types) =>
        [.. types.Where(type => type is { IsClass: true, IsAbstract: false } && typeof(AuditableEntity).IsAssignableFrom(type) && !PlainByDesign.ContainsKey(type.Name))];

    private static List<Type> ProductionEntities() =>
        Entities(DomainAssemblies.Select(Assembly.Load).SelectMany(assembly => assembly.GetTypes()));

    /// <summary>An entity with a column named like a scope column must implement the matching interface, or the platform cannot guard it.</summary>
    internal static List<string> HandWrittenColumns(IEnumerable<Type> types) =>
    [
        .. Entities(types).SelectMany(type => ScopeColumns
            .Where(column => type.GetProperty(column.Property, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) is not null
                && !column.Interface.IsAssignableFrom(type))
            .Select(column => $"{type.FullName} has {column.Property} but does not implement {column.Interface.Name}")),
    ];

    /// <summary>A company-scoped entity derives from <c>CompanyEntity</c>, whose setters are protected: the company is stamped, never bound from a request.</summary>
    internal static List<string> NotDerivedFromTheBaseEntities(IEnumerable<Type> types) =>
    [
        .. Entities(types)
            .Where(type => typeof(ICompanyScoped).IsAssignableFrom(type) && !typeof(CompanyEntity).IsAssignableFrom(type))
            .Select(type => $"{type.FullName} implements a scope interface without deriving from CompanyEntity (or BranchEntity, FinancialPeriodEntity, BranchFinancialPeriodEntity)"),
    ];

    /// <summary>A period-scoped entity says on which date it is posted, or which record does (its parent), so the date can be checked against the period.</summary>
    internal static List<string> PeriodScopedWithoutADate(IEnumerable<Type> types) =>
    [
        .. Entities(types)
            .Where(type => typeof(IFinancialPeriodScoped).IsAssignableFrom(type)
                && !typeof(ITransactionDated).IsAssignableFrom(type)
                && !typeof(IPostingChild).IsAssignableFrom(type))
            .Select(type => $"{type.FullName} belongs to a financial period but implements neither ITransactionDated nor IPostingChild"),
    ];

    /// <summary>Settlement data belongs to a period-scoped record: anywhere else the attribute means nothing.</summary>
    internal static List<string> SettlementDataOutsideAPeriod(IEnumerable<Type> types) =>
    [
        .. Entities(types)
            .Where(type => !typeof(IFinancialPeriodScoped).IsAssignableFrom(type))
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(property => property.GetCustomAttribute<SettlementDataAttribute>() is not null)
                .Select(property => $"{type.FullName}.{property.Name} is settlement data on a record that belongs to no financial period")),
    ];

    [Fact]
    public void The_rules_see_the_entities_they_are_meant_to_check()
    {
        ProductionEntities().Count.ShouldBeGreaterThan(5);
    }

    [Fact]
    public void Nobody_writes_a_company_branch_or_period_column_by_hand()
    {
        HandWrittenColumns(ProductionEntities().Select(type => type)).ShouldBeEmpty("take CompanyEntity, BranchEntity, FinancialPeriodEntity or BranchFinancialPeriodEntity instead");
    }

    [Fact]
    public void Scoped_entities_derive_from_the_base_entities_so_the_platform_alone_sets_their_scope()
    {
        NotDerivedFromTheBaseEntities(ProductionEntities()).ShouldBeEmpty();
    }

    [Fact]
    public void Period_scoped_entities_say_which_date_they_are_posted_on()
    {
        PeriodScopedWithoutADate(ProductionEntities()).ShouldBeEmpty();
    }

    [Fact]
    public void Settlement_data_is_only_marked_on_records_of_a_financial_period()
    {
        SettlementDataOutsideAPeriod(ProductionEntities()).ShouldBeEmpty();
    }

    // ---- Proof that the rules can fail ------------------------------------------------------------------------------------------

    private sealed class HandWrittenBranch : AuditableEntity
    {
        public long BranchId { get; set; }
    }

    private sealed class HandImplemented : AuditableEntity, ICompanyScoped
    {
        public long CompanyId { get; set; }
    }

    private sealed class UndatedLedger : FinancialPeriodEntity;

    private sealed class DatedLedger : BranchFinancialPeriodEntity, ITransactionDated
    {
        public DateOnly TransactionDate => default;

        [SettlementData]
        public decimal Paid { get; set; }
    }

    private sealed class LedgerLine : FinancialPeriodEntity, IPostingChild
    {
        public ITransactionDated? PostingParent => null;
    }

    private sealed class MisplacedSettlement : CompanyEntity
    {
        [SettlementData]
        public decimal Paid { get; set; }
    }

    [Fact]
    public void The_rules_catch_what_they_are_there_to_catch_and_pass_what_follows_the_standard()
    {
        HandWrittenColumns([typeof(HandWrittenBranch)]).ShouldHaveSingleItem().ShouldContain("BranchId");
        HandWrittenColumns([typeof(HandImplemented), typeof(DatedLedger), typeof(LedgerLine)]).ShouldBeEmpty();

        NotDerivedFromTheBaseEntities([typeof(HandImplemented)]).ShouldHaveSingleItem().ShouldContain("HandImplemented");
        NotDerivedFromTheBaseEntities([typeof(DatedLedger), typeof(LedgerLine), typeof(UndatedLedger)]).ShouldBeEmpty();

        PeriodScopedWithoutADate([typeof(UndatedLedger)]).ShouldHaveSingleItem().ShouldContain("UndatedLedger");
        PeriodScopedWithoutADate([typeof(DatedLedger), typeof(LedgerLine)]).ShouldBeEmpty("a date of its own, or the date of its parent, is enough");

        SettlementDataOutsideAPeriod([typeof(MisplacedSettlement)]).ShouldHaveSingleItem().ShouldContain("MisplacedSettlement.Paid");
        SettlementDataOutsideAPeriod([typeof(DatedLedger)]).ShouldBeEmpty();
    }
}
