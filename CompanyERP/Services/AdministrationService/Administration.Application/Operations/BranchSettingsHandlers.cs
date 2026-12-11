using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>Which Operations lists the working company keeps branch-wise.</summary>
/// <param name="Version">0 while the company has never saved a choice.</param>
public sealed record BranchSettings(bool Customers, bool Suppliers, bool PaymentSchedules, bool TermsAndConditions, bool DocumentTypes, uint Version);

public sealed record SaveBranchSettingsInput
{
    public bool Customers { get; init; }

    public bool Suppliers { get; init; }

    public bool PaymentSchedules { get; init; }

    public bool TermsAndConditions { get; init; }

    public bool DocumentTypes { get; init; }

    /// <summary>The version the choice was read at; 0 if the company had never saved one.</summary>
    public uint? Version { get; init; }
}

public sealed record GetBranchSettingsQuery : IQuery<BranchSettings>;

public sealed record SaveBranchSettingsCommand(SaveBranchSettingsInput Input) : ICommand<BranchSettings>;

internal sealed class GetBranchSettingsHandler(IAdministrationDb db) : IHandler<GetBranchSettingsQuery, BranchSettings>
{
    public async Task<Result<BranchSettings>> HandleAsync(GetBranchSettingsQuery query, CancellationToken cancellationToken)
    {
        var row = await db.OperationsSettings.FirstOrDefaultAsync(cancellationToken);
        return row is null
            ? new BranchSettings(false, false, false, false, false, 0)
            : new BranchSettings(row.CustomersBranchWise, row.SuppliersBranchWise, row.PaymentSchedulesBranchWise, row.TermsBranchWise, row.DocumentTypesBranchWise, db.VersionOf(row));
    }
}

/// <summary>Saves the choice, if it was based on the current one. A real change is one <c>ModifySettings</c> entry in the activity log.</summary>
internal sealed class SaveBranchSettingsHandler(IAdministrationDb db, IActivityRecorder activity, IOrgContext org)
    : IHandler<SaveBranchSettingsCommand, BranchSettings>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<BranchSettings>> HandleAsync(SaveBranchSettingsCommand command, CancellationToken cancellationToken)
    {
        var input = command.Input;
        var row = await db.OperationsSettings.FirstOrDefaultAsync(cancellationToken);
        var version = row is null ? 0 : db.VersionOf(row);
        if (input.Version != version)
        {
            return CommonErrors.StaleRecord;
        }

        var before = new Choice(row?.CustomersBranchWise ?? false, row?.SuppliersBranchWise ?? false, row?.PaymentSchedulesBranchWise ?? false, row?.TermsBranchWise ?? false, row?.DocumentTypesBranchWise ?? false);
        var after = new Choice(input.Customers, input.Suppliers, input.PaymentSchedules, input.TermsAndConditions, input.DocumentTypes);
        if (before == after)
        {
            return new BranchSettings(after.Customers, after.Suppliers, after.PaymentSchedules, after.TermsAndConditions, after.DocumentTypes, version);
        }

        if (row is null)
        {
            row = OperationsSettings.Create();
            db.OperationsSettings.Add(row);
        }
        else
        {
            db.ExpectVersion(row, version);
        }

        row.Choose(after.Customers, after.Suppliers, after.PaymentSchedules, after.TermsAndConditions, after.DocumentTypes);
        activity.Stage(new ActivityRecord(
            ActivityTypes.ModifySettings,
            "Changed which Operations lists are branch-wise",
            "Operations",
            "Settings",
            nameof(OperationsSettings),
            org.CompanyId!.Value.ToString(CultureInfo.InvariantCulture),
            JsonSerializer.SerializeToElement(before, Json),
            JsonSerializer.SerializeToElement(after, Json),
            Label: "Branch-wise settings"));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DbFailures.IsUniqueViolation(exception))
        {
            return CommonErrors.StaleRecord;
        }

        return new BranchSettings(after.Customers, after.Suppliers, after.PaymentSchedules, after.TermsAndConditions, after.DocumentTypes, db.VersionOf(row));
    }

    private sealed record Choice(bool Customers, bool Suppliers, bool PaymentSchedules, bool TermsAndConditions, bool DocumentTypes);
}

internal sealed class SaveBranchSettingsCommandValidator : AbstractValidator<SaveBranchSettingsCommand>
{
    public SaveBranchSettingsCommandValidator() =>
        RuleFor(command => command.Input.Version).NotNull().OverridePropertyName("version").WithMessage("Send the version of the settings you are changing.");
}
