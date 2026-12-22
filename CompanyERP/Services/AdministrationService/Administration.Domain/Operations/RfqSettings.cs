using System.Text.Json;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>A role a company chose, by its id (which is Identity's) and the name it had then.</summary>
public sealed record ChosenRole(long Id, string Name);

/// <summary>
/// What a company has chosen about its RFQs: the role whose members approve them, the words of the email to suppliers, and the roles that are told when a supplier's quotation arrives. One row per company;
/// a company without one has chosen nobody, so no RFQ can be submitted and nobody is told. A role is kept by its id (which is Identity's) and the name it had, so that the settings page and the
/// notifications can say which role without asking. The platform does not audit it row by row: a change is written by the handler as one <c>ModifySettings</c> entry.
/// </summary>
[NotAudited]
public sealed class RfqSettings : CompanyEntity
{
    public const int MaxRoleName = 200;

    /// <summary>The most roles that can be told of a quotation.</summary>
    public const int MaxQuotationRoles = 50;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private RfqSettings()
    {
    }

    public long? ApproverRoleId { get; private set; }

    public string? ApproverRoleName { get; private set; }

    /// <summary>The company's own subject for an enquiry to a supplier, with <c>{number}</c> where the RFQ's number goes; null to use <see cref="EnquiryTexts.DefaultSubject"/>.</summary>
    public string? EnquirySubject { get; private set; }

    /// <summary>The company's own message for an enquiry, with <c>{number}</c> and <c>{replyBy}</c>; null to use <see cref="EnquiryTexts.DefaultBody"/>.</summary>
    public string? EnquiryBody { get; private set; }

    /// <summary>The roles whose members are told when a supplier's quotation arrives, as a JSON list of <c>{ id, name }</c>; empty for nobody.</summary>
    public string QuotationRolesJson { get; private set; } = "[]";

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

    private static string Cut(string name) => name.Length <= MaxRoleName ? name : name[..MaxRoleName];
}
