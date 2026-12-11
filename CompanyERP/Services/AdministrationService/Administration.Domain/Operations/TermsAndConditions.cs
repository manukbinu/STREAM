using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Who a set of terms is written for.</summary>
public static class TermsAudiences
{
    public const string Customer = "customer";
    public const string Supplier = "supplier";
    public const string Both = "both";

    public static readonly IReadOnlyList<string> All = [Customer, Supplier, Both];
}

/// <summary>A set of terms and conditions, written for customers, for suppliers or for both.</summary>
[ActivityScope("Operations", "Basic")]
public sealed class TermsAndConditions : OperationsListEntry
{
    public const int MaxTitle = 200;
    public const int MaxBody = 10_000;
    public const int MaxAppliesTo = 8;

    private TermsAndConditions()
    {
    }

    public string Title { get; private set; } = string.Empty;

    [OperationalData]
    public string NormalizedTitle { get; private set; } = string.Empty;

    /// <summary>The wording itself, line breaks kept.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <summary>One of <see cref="TermsAudiences"/>.</summary>
    public string AppliesTo { get; private set; } = TermsAudiences.Both;

    public override string AuditLabel => Title;

    protected override string Noun => "Terms and conditions";

    /// <exception cref="DomainException">A part is not acceptable. The validators judge them first.</exception>
    public static TermsAndConditions Create(string title, string body, string appliesTo, bool isActive = true)
    {
        var terms = new TermsAndConditions { IsActive = isActive };
        terms.Update(title, body, appliesTo);
        return terms;
    }

    /// <exception cref="DomainException">A part is not acceptable.</exception>
    public void Update(string title, string body, string appliesTo)
    {
        var cleanTitle = OrgText.CleanRequired(title);
        var cleanBody = OrgText.CleanRequired(body);
        var audience = OrgText.CleanRequired(appliesTo).ToLowerInvariant();

        if (cleanTitle.Length is 0 or > MaxTitle)
        {
            throw new DomainException("terms.invalid_title", $"Terms need a title of at most {MaxTitle} characters.");
        }

        if (cleanBody.Length is 0 or > MaxBody)
        {
            throw new DomainException("terms.invalid_body", $"Terms need a wording of at most {MaxBody} characters.");
        }

        if (!TermsAudiences.All.Contains(audience))
        {
            throw new DomainException("terms.invalid_applies_to", "Terms apply to the customer, the supplier or both.");
        }

        Title = cleanTitle;
        NormalizedTitle = OrgText.NormalizeCode(cleanTitle);
        Body = cleanBody;
        AppliesTo = audience;
    }
}
