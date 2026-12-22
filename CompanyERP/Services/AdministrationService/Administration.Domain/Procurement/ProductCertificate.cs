using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>
/// A certificate that may be asked for with a product: a CE mark, an ISO 9001, a mill test certificate. A person picks it on a line of an RFQ, and a supplier is told its code,
/// name and description, never its remarks (docs/adr/0065). It names the main groups and sub groups of products it is for (<see cref="ProductCertificateGroup"/>); one that names none
/// is for every product (<see cref="CertificateCoverage"/>). A change to its groups is written in the log as a change of the certificate.
/// </summary>
[ActivityScope("Procurement", "Basic")]
public sealed class ProductCertificate : ProcurementEntry
{
    public const int MaxCode = 30;
    public const int MaxName = 150;
    public const int MaxDescription = 1000;
    public const int MaxRemarks = 1000;

    /// <summary>The most groups of one level (main or sub) a certificate can name.</summary>
    public const int MaxGroups = 200;

    private ProductCertificate()
    {
    }

    public string Code { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    /// <summary>What it certifies, as a supplier is told it.</summary>
    public string? Description { get; private set; }

    /// <summary>The company's own note about it. It is never part of what a supplier is sent.</summary>
    public string? Remarks { get; private set; }

    /// <summary>Goes up when only the groups change, so that the row's version moves with them.</summary>
    [OperationalData]
    public int Revision { get; private set; }

    public override string AuditLabel => Name;

    protected override string Noun => "Product certificate";

    /// <summary>A certificate code is 1 to <see cref="MaxCode"/> letters, digits, hyphens or underscores.</summary>
    public static bool IsCode(string? value)
    {
        var code = OrgText.CleanRequired(value);
        return code.Length is >= 1 and <= MaxCode && code.All(character => character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_');
    }

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static ProductCertificate Create(string code, string name, string? description = null, string? remarks = null, bool isActive = true)
    {
        var certificate = new ProductCertificate { IsActive = isActive };
        certificate.Update(code, name, description, remarks);
        return certificate;
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(string code, string name, string? description, string? remarks)
    {
        var cleanCode = OrgText.CleanRequired(code);
        var cleanName = ProcurementText.TidyRequired(name);
        var cleanDescription = OrgText.Clean(description)?.ReplaceLineEndings("\n");
        var cleanRemarks = OrgText.Clean(remarks)?.ReplaceLineEndings("\n");

        if (!IsCode(cleanCode))
        {
            throw new DomainException("product_certificate.invalid_code", $"A certificate code is 1 to {MaxCode} letters, digits, hyphens or underscores.");
        }

        if (cleanName.Length is 0 or > MaxName)
        {
            throw new DomainException("product_certificate.invalid_name", $"A certificate needs a name of at most {MaxName} characters.");
        }

        if (cleanDescription is { Length: > MaxDescription })
        {
            throw new DomainException("product_certificate.invalid_description", $"The description can have at most {MaxDescription} characters.");
        }

        if (cleanRemarks is { Length: > MaxRemarks })
        {
            throw new DomainException("product_certificate.invalid_remarks", $"The remarks can have at most {MaxRemarks} characters.");
        }

        Code = cleanCode;
        NormalizedCode = OrgText.NormalizeCode(cleanCode);
        Name = cleanName;
        NormalizedName = ProcurementText.Normalize(cleanName);
        Description = cleanDescription;
        Remarks = cleanRemarks;
    }

    /// <summary>Says in the log what changed among the rows that belong to the certificate, and moves its version.</summary>
    public void RecordRelatedChange(string description, object? oldValues, object? newValues)
    {
        Revision++;
        Raise(ActivityNames.Update, description, oldValues, newValues);
    }
}

/// <summary>A main group or a sub group a certificate is for. Changes are logged as changes of the certificate.</summary>
[NotAudited]
public sealed class ProductCertificateGroup : CompanyEntity
{
    private ProductCertificateGroup()
    {
    }

    public long CertificateId { get; private set; }

    public long ProductGroupId { get; private set; }

    public static ProductCertificateGroup Create(ProductCertificate certificate, long productGroupId) =>
        new() { CertificateId = certificate.Id, CompanyId = certificate.CompanyId, ProductGroupId = productGroupId };
}

/// <summary>
/// Which certificates are offered for which product. A certificate that names no group is for every product; otherwise it is for a product listed under a main group it names (whatever its
/// sub group) or under a sub group it names. A product listed under no group is offered only the certificates that name none.
/// </summary>
public static class CertificateCoverage
{
    /// <param name="certificateGroupIds">The main groups and sub groups the certificate names.</param>
    /// <param name="mainGroupId">The main group the product is listed under, if any.</param>
    /// <param name="subGroupId">The sub group the product is listed under, if any.</param>
    public static bool Covers(IReadOnlyCollection<long> certificateGroupIds, long? mainGroupId, long? subGroupId)
    {
        ArgumentNullException.ThrowIfNull(certificateGroupIds);
        return certificateGroupIds.Count == 0
            || (mainGroupId is { } main && certificateGroupIds.Contains(main))
            || (subGroupId is { } sub && certificateGroupIds.Contains(sub));
    }
}
