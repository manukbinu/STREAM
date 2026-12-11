using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>A kind of document that is kept with a record, such as a trade licence.</summary>
[ActivityScope("Operations", "Basic")]
public sealed class DocumentType : OperationsListEntry
{
    public const int MaxName = 100;

    private DocumentType()
    {
    }

    public string Name { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedName { get; private set; } = string.Empty;

    public override string AuditLabel => Name;

    protected override string Noun => "Document type";

    /// <exception cref="DomainException">The name is not acceptable. The validators judge it first.</exception>
    public static DocumentType Create(string name, bool isActive = true)
    {
        var type = new DocumentType { IsActive = isActive };
        type.Update(name);
        return type;
    }

    /// <exception cref="DomainException">The name is not acceptable.</exception>
    public void Update(string name)
    {
        var cleanName = OrgText.CleanRequired(name);
        if (cleanName.Length is 0 or > MaxName)
        {
            throw new DomainException("document_type.invalid_name", $"A document type needs a name of at most {MaxName} characters.");
        }

        Name = cleanName;
        NormalizedName = OrgText.NormalizeCode(cleanName);
    }
}
