using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Administration.Domain.Procurement.Reading;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Procurement;

/// <summary>
/// A customer's list of product groups, as it was sent: the file's bytes, and whether to save what it says (<paramref name="Commit"/>) or only to say what saving it would do.
/// Nothing of the file is kept.
/// </summary>
public sealed record ImportProductGroupsCommand(string? Purpose, string FileName, byte[] Content, bool Commit) : IRequest<ProductGroupImportResult>;

/// <summary>One remark about a row of the list: <c>Severity</c> is <c>info</c>, <c>check</c> or <c>warning</c>.</summary>
public sealed record ProductGroupImportRemarkDetail(int Row, string? Number, string Code, string Severity, string Message);

/// <summary>
/// What loading a list does, or did (<c>Committed</c>): how many rows it had (and of each kind), how many groups were or will be added and changed, how many were already as the list
/// says, how many rows cannot be loaded, and how many groups the company has that the list does not name (they are left alone). <c>Remarks</c> are the first of <c>RemarksTotal</c>,
/// the ones to look at first.
/// </summary>
public sealed record ProductGroupImportResult(
    bool Committed,
    int RowsRead,
    int Main,
    int Sub,
    int Product,
    int Added,
    int Changed,
    int Unchanged,
    int Refused,
    int NotInFile,
    IReadOnlyList<ProductGroupImportRemarkDetail> Remarks,
    int RemarksTotal);

internal static class ProductGroupImportErrors
{
    public static readonly Error LayoutUnknown = ProcurementErrors.OnField(
        "product_group_import.layout_unknown",
        "file",
        $"This is not a list of product groups. Its first row must name the columns {ProductGroupListReader.HeaderHelp}.");

    public static readonly Error ChangedMeanwhile = Error.Conflict(
        "product_group_import.changed_meanwhile",
        "The product groups were changed by someone else while the list was being loaded, so nothing was saved. Check the file again.");

    /// <summary>What the loader said about a file, in the words of this list (the loader's own speak of RFQs).</summary>
    public static Error Loader(Error error) => error.Code switch
    {
        "rfq_import.file_too_large" => ProcurementErrors.OnField("product_group_import.file_too_large", "file", "The file is larger than a list of product groups is expected to be (too many sheets or rows)."),
        "rfq_import.file_too_slow" => ProcurementErrors.OnField("product_group_import.file_too_slow", "file", "Reading the file took too long, so it was stopped. Try again."),
        "rfq_import.unsupported_file" => ProcurementErrors.OnField("product_group_import.unsupported_file", "file", "The file is not an Excel file that can be read."),
        _ => ProcurementErrors.OnField("product_group_import.unreadable_file", "file", "The file could not be read. It may be damaged or protected by a password. Open it, save a copy, and try again."),
    };

    public static Error MayNotChange(int changes) =>
        Error.Forbidden(
            "auth.permission_denied",
            changes == 1
                ? "The list changes a product group that the company has already, and you may not change product groups. Take that row out of the file, or ask someone who may."
                : $"The list changes {changes:N0} product groups that the company has already, and you may not change product groups. Take those rows out of the file, or ask someone who may.");
}

/// <summary>
/// Loads a customer's list of product groups: reads the file, decides row by row what is to be done (<see cref="ProductGroupImporter"/>), and, when asked to, does it, all or nothing, as
/// the person who sent it. A group is found by its number; groups are added and changed, never deleted, and whether a group is active is never touched. Adding takes the right to add
/// (the endpoint's); changing a group the company has already takes the right to change them, whichever of the two the person asks (so that checking says what loading would).
/// </summary>
internal sealed class ImportProductGroupsHandler(IAdministrationDb db, ISourceDocumentLoader loader, ICallerSecurity caller) : IHandler<ImportProductGroupsCommand, ProductGroupImportResult>
{
    /// <summary>How many remarks are sent: a list that says something about every row is not read to the end, and the ones to look at come first.</summary>
    public const int MaxRemarks = 200;

    public async Task<Result<ProductGroupImportResult>> HandleAsync(ImportProductGroupsCommand command, CancellationToken cancellationToken)
    {
        var accepted = RecordFileRules.ProductGroupLists.Judge(command.Purpose, command.FileName, command.Content);
        if (accepted.IsFailure)
        {
            return accepted.Error;
        }

        var loaded = await loader.LoadAsync(accepted.Value.FileName, accepted.Value.ContentType, command.Content, cancellationToken);
        if (loaded.IsFailure)
        {
            return ProductGroupImportErrors.Loader(loaded.Error);
        }

        if (ProductGroupListReader.Read(loaded.Value) is not { } reading)
        {
            return ProductGroupImportErrors.LayoutUnknown;
        }

        var existing = await ExistingAsync(cancellationToken);
        var plan = ProductGroupImporter.Plan(reading, existing);
        if (plan.ChangesExistingGroups && !caller.Allows(PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Edit))
        {
            return ProductGroupImportErrors.MayNotChange(plan.Changed);
        }

        if (!command.Commit)
        {
            return ResultOf(plan, committed: false);
        }

        return await ApplyAsync(plan, existing, cancellationToken);
    }

    private static ProductGroupImportResult ResultOf(ProductGroupImportPlan plan, bool committed) =>
        new(
            committed,
            plan.RowsRead,
            plan.Main,
            plan.Sub,
            plan.Product,
            plan.Added,
            plan.Changed,
            plan.Unchanged,
            plan.Refused,
            plan.NotInFile,
            [.. plan.Remarks.Take(MaxRemarks).Select(remark => new ProductGroupImportRemarkDetail(remark.Row, remark.Number, remark.Code, SeverityWord(remark.Severity), remark.Message))],
            plan.Remarks.Count);

    private static string SeverityWord(ReadSeverity severity) => severity switch
    {
        ReadSeverity.Warning => "warning",
        ReadSeverity.Check => "check",
        _ => "info",
    };

    /// <summary>The company's groups that are not deleted, each with the number of the group it sits under.</summary>
    private async Task<IReadOnlyList<ExistingProductGroup>> ExistingAsync(CancellationToken cancellationToken)
    {
        var rows = await db.ProductGroups.AsNoTracking()
            .Select(group => new { group.Id, group.Level, group.Number, group.NormalizedNumber, group.Description, group.ParentId, group.IsActive })
            .ToListAsync(cancellationToken);
        var numbers = rows.ToDictionary(row => row.Id, row => row.NormalizedNumber);
        return [.. rows.Select(row => new ExistingProductGroup(
            row.Id,
            row.Level,
            row.Number,
            row.NormalizedNumber,
            row.Description,
            row.ParentId is { } parent ? numbers.GetValueOrDefault(parent) : null,
            row.IsActive))];
    }

    /// <summary>
    /// Saves the plan in one transaction, a kind at a time (main groups, sub groups, then product groups), so every group is there before what sits under it. If somebody changed one of the
    /// groups meanwhile, or made one with the same number, nothing is saved and the person is told to check the file again.
    /// </summary>
    private async Task<Result<ProductGroupImportResult>> ApplyAsync(ProductGroupImportPlan plan, IReadOnlyList<ExistingProductGroup> existing, CancellationToken cancellationToken)
    {
        var parents = existing.ToDictionary(group => group.NormalizedNumber, group => new ProductGroupParent(group.Id, group.Level), StringComparer.Ordinal);
        var changing = plan.Groups.Where(group => group.Action == ProductGroupAction.Change).Select(group => group.ExistingId!.Value).ToList();
        var held = changing.Count == 0
            ? new Dictionary<long, ProductGroup>()
            : await db.ProductGroups.Where(group => changing.Contains(group.Id)).ToDictionaryAsync(group => group.Id, cancellationToken);
        if (held.Count != changing.Count)
        {
            return ProductGroupImportErrors.ChangedMeanwhile;
        }

        await using var transaction = await db.BeginTransactionAsync(cancellationToken);
        try
        {
            foreach (var level in new[] { ProductGroupLevel.Main, ProductGroupLevel.Sub, ProductGroupLevel.Product })
            {
                var made = new List<(string Key, ProductGroup Group)>();
                foreach (var planned in plan.Groups.Where(group => group.Row.Level == level && group.Action != ProductGroupAction.Unchanged))
                {
                    ProductGroupParent? parent = planned.ParentNormalizedNumber is { } parentKey ? parents[parentKey] : null;
                    if (planned.Action == ProductGroupAction.Add)
                    {
                        var added = ProductGroup.Create(level, planned.Row.Number, planned.Row.Description, parent);
                        db.ProductGroups.Add(added);
                        made.Add((planned.NormalizedNumber, added));
                        continue;
                    }

                    var group = held[planned.ExistingId!.Value];
                    if (planned.DescriptionChanges)
                    {
                        group.Update(group.Number, planned.Row.Description);
                    }

                    if (planned.Moves)
                    {
                        group.MoveUnder(parent);
                    }
                }

                await db.SaveChangesAsync(cancellationToken);
                foreach (var (key, group) in made)
                {
                    parents[key] = new ProductGroupParent(group.Id, level);
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when ((exception is DbUpdateException update && DbFailures.IsUniqueViolation(update)) || exception is ConcurrencyConflictException)
        {
            db.ChangeTracker.Clear();
            return ProductGroupImportErrors.ChangedMeanwhile;
        }

        return ResultOf(plan, committed: true);
    }
}
