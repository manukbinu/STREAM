using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// What the working company has chosen about its RFQs: the role whose members approve them (or nobody), the words of the email that goes to suppliers (null: the system's own, which are given beside),
/// the roles that are told when a supplier's quotation arrives, the role whose members approve cost sheets (or nobody), and what a proposal to a customer starts with. <c>{number}</c> in the subject is where the
/// RFQ's number goes; the message may also hold <c>{replyBy}</c>.
/// </summary>
/// <param name="QuotationRoles">The roles told when a supplier's quotation arrives, by name; empty: nobody is told.</param>
/// <param name="CostSheetApproverRoleId">The role that approves cost sheets (docs/adr/0070). Its members also need the right to view cost sheets, or they cannot open what they are asked about.</param>
/// <param name="Proposals">What a proposal to a customer starts with (docs/adr/0071).</param>
/// <param name="Version">0 while the company has never saved a choice.</param>
public sealed record RfqSettingsDetail(
    long? ApproverRoleId,
    string? ApproverRoleName,
    string? EnquirySubject,
    string? EnquiryBody,
    string DefaultEnquirySubject,
    string DefaultEnquiryBody,
    IReadOnlyList<ChosenRole> QuotationRoles,
    long? CostSheetApproverRoleId,
    string? CostSheetApproverRoleName,
    ProposalSettingsDetail Proposals,
    uint Version)
{
    /// <summary>What a company that has chosen nothing gets.</summary>
    public static RfqSettingsDetail Of(RfqSettings? row, uint version) =>
        new(
            row?.ApproverRoleId,
            row?.ApproverRoleName,
            row?.EnquirySubject,
            row?.EnquiryBody,
            EnquiryTexts.DefaultSubject,
            EnquiryTexts.DefaultBody,
            row?.QuotationRoles() ?? [],
            row?.CostSheetApproverRoleId,
            row?.CostSheetApproverRoleName,
            new ProposalSettingsDetail(row is null ? RfqSettings.DefaultProposalVatPercent : row.ProposalVatPercent, row?.ProposalSubject, row?.ProposalBody, ProposalTexts.DefaultSubject, ProposalTexts.DefaultBody),
            version);
}

/// <summary>What a proposal starts with. Each proposal can say something else; one that was made already keeps what it has.</summary>
/// <param name="VatPercent">The VAT on top of the prices; null for a proposal without a VAT line.</param>
/// <param name="Subject">The company's own subject for the mail, with <c>{number}</c> where the proposal's number goes; null to use the system's own, which is given beside.</param>
/// <param name="Body">The company's own message. It and the subject may also hold <c>{yourRfq}</c>, <c>{contact}</c> and <c>{company}</c>.</param>
public sealed record ProposalSettingsDetail(decimal? VatPercent, string? Subject, string? Body, string DefaultSubject, string DefaultBody);

public sealed record SaveRfqSettingsInput
{
    public long? ApproverRoleId { get; init; }

    /// <summary>The company's own subject for the enquiry email; it must hold <c>{number}</c>. Empty: the system's own.</summary>
    public string? EnquirySubject { get; init; }

    /// <summary>The company's own message for the enquiry email. Empty: the system's own.</summary>
    public string? EnquiryBody { get; init; }

    /// <summary>The roles to tell when a supplier's quotation arrives: the whole list. Left out: the ones chosen stay. Empty: nobody is told.</summary>
    public IReadOnlyList<long>? QuotationRoleIds { get; init; }

    /// <summary>The role that approves cost sheets. Left out: the one chosen stays. 0: nobody.</summary>
    public long? CostSheetApproverRoleId { get; init; }

    /// <summary>What a proposal starts with. Left out, all of it stays; sent, all of it is what it says.</summary>
    public ProposalSettingsInput? Proposals { get; init; }

    /// <summary>The version the choice was read at; 0 if the company had never saved one.</summary>
    public uint? Version { get; init; }
}

public sealed record ProposalSettingsInput
{
    /// <summary>The VAT on top of the prices. Empty: a proposal starts without a VAT line.</summary>
    public decimal? VatPercent { get; init; }

    /// <summary>The company's own subject; it must hold <c>{number}</c>. Empty: the system's own.</summary>
    public string? Subject { get; init; }

    /// <summary>The company's own message. Empty: the system's own.</summary>
    public string? Body { get; init; }
}

public sealed record GetRfqSettingsQuery : IQuery<RfqSettingsDetail>;

/// <summary>The roles that can be chosen, to approve RFQs and cost sheets and to be told of quotations: those that are switched on, with their names.</summary>
public sealed record ListApproverRolesQuery : IQuery<IReadOnlyList<RoleOption>>;

public sealed record SaveRfqSettingsCommand(SaveRfqSettingsInput Input) : ICommand<RfqSettingsDetail>;

internal sealed class GetRfqSettingsHandler(IAdministrationDb db) : IHandler<GetRfqSettingsQuery, RfqSettingsDetail>
{
    public async Task<Result<RfqSettingsDetail>> HandleAsync(GetRfqSettingsQuery query, CancellationToken cancellationToken)
    {
        var row = await db.RfqSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return RfqSettingsDetail.Of(null, 0);
        }

        var version = await db.RfqSettings.Where(candidate => candidate.Id == row.Id).Select(candidate => EF.Property<uint>(candidate, OperationsReads.VersionColumn)).FirstAsync(cancellationToken);
        return RfqSettingsDetail.Of(row, version);
    }
}

internal sealed class ListApproverRolesHandler(IRoleDirectory roles) : IHandler<ListApproverRolesQuery, IReadOnlyList<RoleOption>>
{
    public Task<Result<IReadOnlyList<RoleOption>>> HandleAsync(ListApproverRolesQuery query, CancellationToken cancellationToken) => roles.ListAsync(cancellationToken);
}

/// <summary>Saves the choice, if it was based on the current one. A real change is one <c>ModifySettings</c> entry in the activity log.</summary>
internal sealed class SaveRfqSettingsHandler(IAdministrationDb db, IRoleDirectory roles, IActivityRecorder activity, IOrgContext org)
    : IHandler<SaveRfqSettingsCommand, RfqSettingsDetail>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<RfqSettingsDetail>> HandleAsync(SaveRfqSettingsCommand command, CancellationToken cancellationToken)
    {
        var input = command.Input;
        var row = await db.RfqSettings.FirstOrDefaultAsync(cancellationToken);
        var version = row is null ? 0 : db.VersionOf(row);
        if (input.Version != version)
        {
            return CommonErrors.StaleRecord;
        }

        // A role chosen must be one Identity has and has switched on: the name kept beside it is the one it has now.
        IReadOnlyList<RoleOption> offered = [];
        if (input.ApproverRoleId is not null || input.QuotationRoleIds is { Count: > 0 } || input.CostSheetApproverRoleId is > 0)
        {
            var listed = await roles.ListAsync(cancellationToken);
            if (listed.IsFailure)
            {
                return listed.Error;
            }

            offered = listed.Value;
        }

        string? name = null;
        if (input.ApproverRoleId is { } roleId)
        {
            var role = offered.FirstOrDefault(candidate => candidate.Id == roleId);
            if (role is null)
            {
                return RfqErrorsOf.OnField("rfq_settings.role_unavailable", "approverRoleId", "This role cannot be chosen. Choose one of the roles that are switched on.");
            }

            name = role.Name;
        }

        // The one that is chosen already may stay, whatever has become of it: whoever saves another setting on this page has not chosen it again.
        var costing = (Id: row?.CostSheetApproverRoleId, Name: row?.CostSheetApproverRoleName);
        if (input.CostSheetApproverRoleId is { } costingRoleId)
        {
            var role = offered.FirstOrDefault(candidate => candidate.Id == costingRoleId);
            if (costingRoleId != 0 && role is null && costingRoleId != costing.Id)
            {
                return RfqErrorsOf.OnField("rfq_settings.role_unavailable", "costSheetApproverRoleId", "This role cannot be chosen. Choose one of the roles that are switched on.");
            }

            costing = costingRoleId == 0 ? (null, null) : role is null ? costing : (role.Id, role.Name);
        }

        var chosen = row?.QuotationRoles() ?? [];
        var told = Told(input.QuotationRoleIds, chosen, offered);
        if (told.IsFailure)
        {
            return told.Error;
        }

        var offering = new Offering(row is null ? RfqSettings.DefaultProposalVatPercent : row.ProposalVatPercent, row?.ProposalSubject, row?.ProposalBody);
        var before = new Choice(row?.ApproverRoleId, row?.ApproverRoleName, row?.EnquirySubject, row?.EnquiryBody, row?.CostSheetApproverRoleId, row?.CostSheetApproverRoleName, offering);
        var after = new Choice(
            input.ApproverRoleId,
            name,
            OrgText.Clean(input.EnquirySubject),
            Lines(input.EnquiryBody),
            costing.Id,
            costing.Name,
            input.Proposals is { } proposals ? new Offering(proposals.VatPercent, OrgText.Clean(proposals.Subject), Lines(proposals.Body)) : offering);
        var toldChanged = !told.Value.OrderBy(role => role.Id).SequenceEqual(chosen.OrderBy(role => role.Id));
        if (before == after && !toldChanged)
        {
            return RfqSettingsDetail.Of(row, (uint)version);
        }

        if (row is null)
        {
            row = RfqSettings.Create();
            db.RfqSettings.Add(row);
        }
        else
        {
            db.ExpectVersion(row, version);
        }

        row.ChooseApprover(after.RoleId, after.RoleName);
        row.ChooseEnquiryText(after.Subject, after.Body);
        row.ChooseQuotationRoles(told.Value);
        row.ChooseCostSheetApprover(after.CostingRoleId, after.CostingRoleName);
        row.ChooseProposalVat(after.Proposals.VatPercent);
        row.ChooseProposalText(after.Proposals.Subject, after.Proposals.Body);

        var changes = new List<string>();
        if (before.RoleId != after.RoleId || before.RoleName != after.RoleName)
        {
            changes.Add(after.RoleId is null ? "Chose that no role approves RFQs" : $"Chose the role that approves RFQs: {after.RoleName}");
        }

        if (before.Subject != after.Subject || before.Body != after.Body)
        {
            changes.Add(after.Subject is null && after.Body is null ? "Went back to the standard text of the email to suppliers" : "Changed the text of the email to suppliers");
        }

        var toldNames = row.QuotationRoles().Select(role => role.Name).ToList();
        if (toldChanged)
        {
            changes.Add(toldNames.Count == 0 ? "Chose that no role is told when a supplier quotation arrives" : $"Chose the roles that are told when a supplier quotation arrives: {string.Join(", ", toldNames)}");
        }

        if (before.CostingRoleId != after.CostingRoleId || before.CostingRoleName != after.CostingRoleName)
        {
            changes.Add(after.CostingRoleId is null ? "Chose that no role approves cost sheets" : $"Chose the role that approves cost sheets: {after.CostingRoleName}");
        }

        if (before.Proposals.VatPercent != after.Proposals.VatPercent)
        {
            changes.Add(after.Proposals.VatPercent is { } vat ? $"Chose the VAT a proposal starts with: {vat.ToString("0.###", CultureInfo.InvariantCulture)}%" : "Chose that a proposal starts without VAT");
        }

        if (before.Proposals.Subject != after.Proposals.Subject || before.Proposals.Body != after.Proposals.Body)
        {
            changes.Add(after.Proposals.Subject is null && after.Proposals.Body is null ? "Went back to the standard text of the mail to customers" : "Changed the text of the mail to customers");
        }

        activity.Stage(new ActivityRecord(
            ActivityTypes.ModifySettings,
            string.Join(". ", changes),
            "Operations",
            "Settings",
            nameof(RfqSettings),
            org.CompanyId!.Value.ToString(CultureInfo.InvariantCulture),
            Logged(before, [.. chosen.Select(role => role.Name)]),
            Logged(after, toldNames),
            Label: "RFQ settings"));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return CommonErrors.StaleRecord;
        }

        return RfqSettingsDetail.Of(row, db.VersionOf(row));
    }

    /// <summary>
    /// The roles to tell, with the names they have now. Nothing sent leaves the ones chosen. One that is newly chosen must be switched on; one that was chosen before and has been switched off since may
    /// stay: nobody holds it then, and it works again when it is switched on.
    /// </summary>
    private static Result<IReadOnlyList<ChosenRole>> Told(IReadOnlyList<long>? wanted, IReadOnlyList<ChosenRole> chosen, IReadOnlyList<RoleOption> offered)
    {
        if (wanted is null)
        {
            return Result.Success(chosen);
        }

        var told = new List<ChosenRole>();
        foreach (var id in wanted.Distinct())
        {
            if (offered.FirstOrDefault(role => role.Id == id) is { } role)
            {
                told.Add(new ChosenRole(role.Id, role.Name));
            }
            else if (chosen.FirstOrDefault(role => role.Id == id) is { } kept)
            {
                told.Add(kept);
            }
            else
            {
                return RfqErrorsOf.OnField("rfq_settings.role_unavailable", "quotationRoleIds", "One of these roles cannot be chosen. Choose from the roles that are switched on.");
            }
        }

        return Result.Success<IReadOnlyList<ChosenRole>>(told);
    }

    private static string? Lines(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.ReplaceLineEndings("\n").Trim();

    private static JsonElement Logged(Choice choice, IReadOnlyList<string> quotationRoles) => JsonSerializer.SerializeToElement(
        new
        {
            approverRole = choice.RoleName,
            enquirySubject = choice.Subject,
            enquiryBody = choice.Body,
            quotationRoles,
            costSheetApproverRole = choice.CostingRoleName,
            proposalVatPercent = choice.Proposals.VatPercent,
            proposalSubject = choice.Proposals.Subject,
            proposalBody = choice.Proposals.Body,
        },
        Json);

    private sealed record Choice(long? RoleId, string? RoleName, string? Subject, string? Body, long? CostingRoleId, string? CostingRoleName, Offering Proposals);

    private sealed record Offering(decimal? VatPercent, string? Subject, string? Body);
}

internal sealed class SaveRfqSettingsCommandValidator : AbstractValidator<SaveRfqSettingsCommand>
{
    public SaveRfqSettingsCommandValidator()
    {
        RuleFor(command => command.Input.Version).NotNull().OverridePropertyName("version").WithMessage("Send the version of the settings you are changing.");
        RuleFor(command => command.Input.EnquirySubject).Cascade(CascadeMode.Stop)
            .MaximumLength(Rfq.MaxEnquirySubject)
            .Must(subject => subject is null || subject.IndexOfAny(['\r', '\n']) < 0).WithMessage("The subject is one line.")
            .Must(subject => string.IsNullOrWhiteSpace(subject) || EnquiryTexts.SubjectHoldsTheNumber(subject)).WithMessage($"The subject must contain {EnquiryTexts.NumberPlaceholder}, where the RFQ number goes.")
            .OverridePropertyName("enquirySubject");
        RuleFor(command => command.Input.EnquiryBody).MaximumLength(Rfq.MaxEnquiryBody).OverridePropertyName("enquiryBody");
        RuleFor(command => command.Input.CostSheetApproverRoleId)
            .Must(id => id is null or >= 0).WithMessage("Choose one of the roles, or nobody.")
            .OverridePropertyName("costSheetApproverRoleId");
        RuleFor(command => command.Input.QuotationRoleIds)
            .Must(ids => ids is null || ids.Distinct().Count() <= RfqSettings.MaxQuotationRoles).WithMessage($"Choose at most {RfqSettings.MaxQuotationRoles} roles.")
            .OverridePropertyName("quotationRoleIds");

        When(command => command.Input.Proposals is not null, () =>
        {
            RuleFor(command => command.Input.Proposals!.VatPercent).Cascade(CascadeMode.Stop).IsVat().OverridePropertyName("proposals.vatPercent");
            RuleFor(command => command.Input.Proposals!.Subject).Cascade(CascadeMode.Stop)
                .AtMost(ProposalRevision.MaxSubject, "The subject").OneLine("The subject")
                .Must(subject => string.IsNullOrWhiteSpace(subject) || ProposalTexts.SubjectHoldsTheNumber(subject)).WithMessage($"The subject must contain {ProposalTexts.NumberPlaceholder}, where the proposal number goes.")
                .OverridePropertyName("proposals.subject");
            RuleFor(command => command.Input.Proposals!.Body).AtMost(ProposalRevision.MaxBody, "The message").OverridePropertyName("proposals.body");
        });
    }
}
