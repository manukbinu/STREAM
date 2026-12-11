using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>One of the seven emirates of the United Arab Emirates: global reference data, added by the seed and never changed on a screen.</summary>
[ActivityScope("Administration", "Basic")]
public sealed class Emirate : AuditableEntity, IHasAuditLabel
{
    public const int MaxCode = 3;
    public const int MaxName = 50;

    /// <summary>The one country whose records name an emirate.</summary>
    public const string Country = "AE";

    private Emirate()
    {
    }

    /// <summary>A short code such as AUH or DXB. Unique.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string AuditLabel => Name;

    public static Emirate Create(string code, string name) => new() { Code = code.Trim().ToUpperInvariant(), Name = name.Trim() };

    /// <summary>What a record keeps as its emirate: what was chosen, tidied, when its country is the Emirates, and nothing otherwise.</summary>
    public static string? CodeFor(string? countryCode, string? chosen) =>
        countryCode == Country && !string.IsNullOrWhiteSpace(chosen) ? chosen.Trim().ToUpperInvariant() : null;
}
