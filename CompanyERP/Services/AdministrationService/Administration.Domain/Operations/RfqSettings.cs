using System.Text.Json;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>A role a company chose, by its id (which is Identity's) and the name it had then.</summary>
public sealed record ChosenRole(long Id, string Name);

/// <summary>
/// What a company has chosen about its RFQs and what follows from them: the role whose members approve them, the words of the email to suppliers, the roles that are told when a supplier's quotation arrives, the
/// role whose members approve cost sheets, and what a proposal to a customer starts with. One row per company; a company without one has chosen nobody, so no RFQ and no cost sheet can be submitted and nobody
/// is told. A role is kept by its id (which is Identity's) and the name it had, so that the settings page and the notifications can say which role without asking. The platform does not audit it row by row: a change is written by the handler as one <c>ModifySettings</c> entry.
/// </summary>
[NotAudited]
public sealed class RfqSettings : CompanyEntity
{
    public const int MaxRoleName = 200;

    /// <summary>The VAT a proposal starts with where a company has chosen nothing: the rate of the United Arab Emirates.</summary>
    public const decimal DefaultProposalVatPercent = 5m;

    /// <summary>The most roles that can be told of a quotation.</summary>
    public const int MaxQuotationRoles = 50;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private RfqSettings()
    {
    }

    public long? ApproverRoleId { get; private set; }

    public string? ApproverRoleName { get; private set; }

    /// <summary>The role whose members approve cost sheets (docs/adr/0070); null for nobody.</summary>
    public long? CostSheetApproverRoleId { get; private set; }

    public string? CostSheetApproverRoleName { get; private set; }

    /// <summary>The company's own subject for an enquiry to a supplier, with <c>{number}</c> where the RFQ's number goes; null to use <see cref="EnquiryTexts.DefaultSubject"/>.</summary>
    public string? EnquirySubject { get; private set; }

    /// <summary>The company's own message for an enquiry, with <c>{number}</c> and <c>{replyBy}</c>; null to use <see cref="EnquiryTexts.DefaultBody"/>.</summary>
    public string? EnquiryBody { get; private set; }

    /// <summary>The roles whose members are told when a supplier's quotation arrives, as a JSON list of <c>{ id, name }</c>; empty for nobody.</summary>
    public string QuotationRolesJson { get; private set; } = "[]";

    /// <summary>The VAT percentage a proposal starts with (docs/adr/0071); null for a proposal without a VAT line. Each proposal can have another.</summary>
    public decimal? ProposalVatPercent { get; private set; } = DefaultProposalVatPercent;

    /// <summary>The company's own subject for the mail a proposal goes with, with <c>{number}</c> where its number goes; null to use <see cref="ProposalTexts.DefaultSubject"/>.</summary>
    public string? ProposalSubject { get; private set; }

    /// <summary>The company's own message for that mail; null to use <see cref="ProposalTexts.DefaultBody"/>.</summary>
    public string? ProposalBody { get; private set; }

    public static RfqSettings Create() => new();

    /// <summary>The roles that are told when a supplier's quotation arrives, by name.</summary>
    public IReadOnlyList<ChosenRole> QuotationRoles() => JsonSerializer.Deserialize<List<ChosenRole>>(QuotationRolesJson, Json) ?? [];

    /// <summary>Chooses the roles that are told when a supplier's quotation arrives: the whole list, each once; an empty one for nobody.</summary>
    public void ChooseQuotationRoles(IEnumerable<ChosenRole> roles) =>
        QuotationRolesJson = JsonSerializer.Serialize(
            roles
                .DistinctBy(role => role.Id)
                .Select(role => new ChosenRole(role.Id, Cut(OrgText.CleanRequired(role.Name))))
                .OrderBy(role => role.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(role => role.Id)
                .Take(MaxQuotationRoles)
                .ToList(),
            Json);

    /// <summary>Writes the company's own words for the enquiries, or (null) goes back to the ones the system has.</summary>
    public void ChooseEnquiryText(string? subject, string? body)
    {
        EnquirySubject = OrgText.Clean(subject);
        EnquiryBody = string.IsNullOrWhiteSpace(body) ? null : body.ReplaceLineEndings("\n").Trim();
    }

    /// <summary>Chooses the role that approves RFQs, or nobody (null).</summary>
    public void ChooseApprover(long? roleId, string? roleName)
    {
        ApproverRoleId = roleId;
        var name = OrgText.Clean(roleName);
        ApproverRoleName = roleId is null || name is null ? null : Cut(name);
    }

    /// <summary>Chooses the role that approves cost sheets, or nobody (null).</summary>
    public void ChooseCostSheetApprover(long? roleId, string? roleName)
    {
        CostSheetApproverRoleId = roleId;
        var name = OrgText.Clean(roleName);
        CostSheetApproverRoleName = roleId is null || name is null ? null : Cut(name);
    }

    /// <summary>Chooses the VAT percentage a proposal starts with, or (null) that it has no VAT line.</summary>
    /// <exception cref="SharedKernel.Results.DomainException">It is not a percentage. The validators judge it first.</exception>
    public void ChooseProposalVat(decimal? percent)
    {
        if (percent is < 0 or > Proposing.MaxVatPercent)
        {
            throw new SharedKernel.Results.DomainException("rfq_settings.invalid_vat", "The VAT is a percentage from 0 to 100.");
        }

        ProposalVatPercent = percent;
    }

    /// <summary>Writes the company's own words for the mail a proposal goes with, or (null) goes back to the ones the system has.</summary>
    public void ChooseProposalText(string? subject, string? body)
    {
        ProposalSubject = OrgText.Clean(subject);
        ProposalBody = string.IsNullOrWhiteSpace(body) ? null : body.ReplaceLineEndings("\n").Trim();
    }

    private static string Cut(string name) => name.Length <= MaxRoleName ? name : name[..MaxRoleName];
}
