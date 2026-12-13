using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// What a company has chosen about its RFQs: the role whose members approve them. One row per company; a company without one has chosen nobody, so no RFQ can be submitted. It is kept by
/// the id of the role (which is Identity's) and the name it had, so that the settings page and the notifications can say which role without asking. The platform does not audit it row by
/// row: a change is written by the handler as one <c>ModifySettings</c> entry.
/// </summary>
[NotAudited]
public sealed class RfqSettings : CompanyEntity
{
    public const int MaxRoleName = 200;

    private RfqSettings()
    {
    }

    public long? ApproverRoleId { get; private set; }

    public string? ApproverRoleName { get; private set; }

    /// <summary>The company's own subject for an enquiry to a supplier, with <c>{number}</c> where the RFQ's number goes; null to use <see cref="EnquiryTexts.DefaultSubject"/>.</summary>
    public string? EnquirySubject { get; private set; }

    /// <summary>The company's own message for an enquiry, with <c>{number}</c> and <c>{replyBy}</c>; null to use <see cref="EnquiryTexts.DefaultBody"/>.</summary>
    public string? EnquiryBody { get; private set; }

    public static RfqSettings Create() => new();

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
        ApproverRoleName = roleId is null ? null : name is { Length: > MaxRoleName } ? name[..MaxRoleName] : name;
    }
}
