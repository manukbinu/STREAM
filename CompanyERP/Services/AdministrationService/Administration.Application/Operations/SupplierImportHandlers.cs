using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Application.WorkingContexts;
using CompanyERP.Administration.Domain.Countries;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Administration.Domain.Procurement.Reading;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// A customer's approved vendor list, as it was sent: the file's bytes, the vendor numbers to leave out (typed as the person typed them), and whether to save what the list says
/// (<paramref name="Commit"/>) or only to say what saving it would do. Nothing of the file is kept.
/// </summary>
public sealed record ImportApprovedVendorListCommand(string? Purpose, string FileName, byte[] Content, string? LeaveOut, bool Commit) : IRequest<ApprovedVendorImportResult>;

/// <summary>How many of one kind of record a list adds, and how many of the ones it names the company has already.</summary>
public sealed record ImportCount(int Added, int Existing);

/// <summary>One remark about a row of the list: <c>Severity</c> is <c>info</c>, <c>check</c> or <c>warning</c>.</summary>
public sealed record ApprovedVendorImportRemark(int Row, string? Number, string Code, string Severity, string Message);

/// <summary>
/// What loading a list does, or did (<c>Committed</c>): how many rows it had, how many were left out (their vendor is on the list to leave out) or cannot be loaded, what is added of each
/// kind and what the company has already. <c>Remarks</c> are the first of <c>RemarksTotal</c>, the ones to look at first.
/// </summary>
public sealed record ApprovedVendorImportResult(
    bool Committed,
    int RowsRead,
    int RowsLeftOut,
    int RowsRefused,
    ImportCount Suppliers,
    ImportCount Manufacturers,
    ImportCount Items,
    ImportCount ItemSuppliers,
    ImportCount SupplierManufacturers,
    ImportCount Approvals,
    ImportCount ItemManufacturers,
    ImportCount SupplierGroups,
    IReadOnlyList<ApprovedVendorImportRemark> Remarks,
    int RemarksTotal);

/// <summary>The vendor numbers the company left out of the last import.</summary>
public sealed record VendorImportLeftOut(IReadOnlyList<string> Vendors);

public sealed record GetVendorImportLeftOutQuery : IQuery<VendorImportLeftOut>;

internal static class SupplierImportErrors
{
    public static readonly Error LayoutUnknown = SupplierErrors.OnField(
        "supplier_import.layout_unknown",
        "file",
        $"This is not an approved vendor list. Its first row must name the columns {ApprovedVendorListReader.HeaderHelp}.");

    public static readonly Error ChangedMeanwhile = Error.Conflict(
        "supplier_import.changed_meanwhile",
        "Suppliers, manufacturers or items were changed by someone else while the list was being loaded, so nothing was saved. Check the file again.");

    /// <summary>What the loader said about a file, in the words of this list (the loader's own speak of RFQs).</summary>
    public static Error Loader(Error error) => error.Code switch
    {
        "rfq_import.file_too_large" => SupplierErrors.OnField("supplier_import.file_too_large", "file", "The file is larger than a vendor list is expected to be (too many sheets, rows or cells)."),
        "rfq_import.file_too_slow" => SupplierErrors.OnField("supplier_import.file_too_slow", "file", "Reading the file took too long, so it was stopped. Try again."),
        "rfq_import.unsupported_file" => SupplierErrors.OnField("supplier_import.unsupported_file", "file", "The file is not an Excel file that can be read."),
        _ => SupplierErrors.OnField("supplier_import.unreadable_file", "file", "The file could not be read. It may be damaged or protected by a password. Open it, save a copy, and try again."),
    };

    /// <summary>The list names manufacturers the company lacks, and a manufacturer is a supplier of the Manufacturer category, which the company has not got.</summary>
    public static readonly Error NoManufacturerCategory = Error.Conflict(
        "supplier_import.no_manufacturer_category",
        "The list names manufacturers that the company does not have, and the company has no supplier category called Manufacturer to make them in. Add that category first (code MANUFACTURER).");

    public static Error MayNot(string what) => Error.Forbidden("auth.permission_denied", $"The list {what}. Take those rows out of the file, or ask someone who may.");
}

/// <summary>The vendor numbers an import was told to leave out, typed as a person types a list: commas, spaces or new lines between them.</summary>
internal static class VendorLeftOutText
{
    /// <summary>The most vendors a company may ask to have left out: they are kept for the next import, in a column of a few thousand characters.</summary>
    public const int MaxNumbers = 300;

    /// <summary>The vendor numbers in the text, each once, in key form (the form the importer compares them in).</summary>
    public static IReadOnlyList<string> Parse(string? text)
    {
        var numbers = new List<string>();
        foreach (var part in (text ?? string.Empty).Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var key = VendorListNumbers.Key(part);
            if (key.Length > 0 && key.Length <= 30 && !numbers.Contains(key))
            {
                numbers.Add(key);
            }
        }

        return numbers;
    }
}

internal sealed class GetVendorImportLeftOutHandler(IAdministrationDb db) : IHandler<GetVendorImportLeftOutQuery, VendorImportLeftOut>
{
    public async Task<Result<VendorImportLeftOut>> HandleAsync(GetVendorImportLeftOutQuery query, CancellationToken cancellationToken)
    {
        var text = await db.OperationsSettings.AsNoTracking().Select(settings => settings.VendorsLeftOut).FirstOrDefaultAsync(cancellationToken);
        return new VendorImportLeftOut(VendorLeftOutText.Parse(text));
    }
}

/// <summary>
/// Loads a customer's approved vendor list: reads the file, decides row by row what is to be done (<see cref="ApprovedVendorListImporter"/>), and, when asked to, does it, all or nothing, as the
/// person who sent it. Suppliers, manufacturers and items are found by their numbers: the ones the company lacks are added, and what the list says about the ones it has is never allowed to change
/// them. A manufacturer is a supplier of the Manufacturer category (docs/adr/0063): the manufacturers the list adds are made as suppliers of that category, in the same save as the new vendors, and a
/// number that is both a vendor and a manufacturer is one of them. A supplier is linked to the items it is named for and to the manufacturers it deals in, and what it is approved for on each item
/// is kept. Adding takes the rights to add (the supplier's, which is the endpoint's and covers the manufacturers; the item's for items); naming suppliers on items that exist, and adding to suppliers
/// that exist, take the right to change them, whichever of the two the person asks (so that checking says what loading would).
/// </summary>
internal sealed class ImportApprovedVendorListHandler(
    IAdministrationDb db,
    ISourceDocumentLoader loader,
    ICallerSecurity caller,
    BranchReach reach,
    IActivityRecorder activity,
    IOrgContext org,
    TimeProvider time) : IHandler<ImportApprovedVendorListCommand, ApprovedVendorImportResult>
{
    /// <summary>How many remarks are sent: a list that says something about every row is not read to the end, and the ones to look at come first.</summary>
    public const int MaxRemarks = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What the company holds, as the importer needs it, and what the saving needs besides (the ids of what exists, and the names the log is written in).</summary>
    private sealed record Snapshot(
        VendorListContext Context,
        long? ManufacturerCategoryId,
        Dictionary<string, long> Items,
        Dictionary<string, long> Suppliers,
        Dictionary<long, string> SupplierCodes,
        Dictionary<long, string> ItemCodes,
        Dictionary<(long Item, long Supplier), long> LinkIds,
        Dictionary<long, List<(long? Manufacturer, long Item, long Supplier)>> ApprovalsOfLink,
        Dictionary<long, List<string>> ApprovedManufacturersOfItem);

    public async Task<Result<ApprovedVendorImportResult>> HandleAsync(ImportApprovedVendorListCommand command, CancellationToken cancellationToken)
    {
        if (reach.SelectedBranch is null)
        {
            return OperationsErrors.BranchRequired;
        }

        var accepted = RecordFileRules.VendorLists.Judge(command.Purpose, command.FileName, command.Content);
        if (accepted.IsFailure)
        {
            return accepted.Error;
        }

        var loaded = await loader.LoadAsync(accepted.Value.FileName, accepted.Value.ContentType, command.Content, SourceLimits.MasterList, cancellationToken);
        if (loaded.IsFailure)
        {
            return SupplierImportErrors.Loader(loaded.Error);
        }

        if (ApprovedVendorListReader.Read(loaded.Value) is not { } reading)
        {
            return SupplierImportErrors.LayoutUnknown;
        }

        var leftOut = VendorLeftOutText.Parse(command.LeaveOut);
        if (leftOut.Count > VendorLeftOutText.MaxNumbers)
        {
            return SupplierErrors.OnField("supplier_import.too_many_left_out", "leaveOut", $"Leave out at most {VendorLeftOutText.MaxNumbers} vendors.");
        }

        var snapshot = await SnapshotAsync([.. leftOut], cancellationToken);
        var plan = ApprovedVendorListImporter.Plan(reading, snapshot.Context);
        if (plan.NewManufacturers.Count > 0 && snapshot.ManufacturerCategoryId is null)
        {
            return SupplierImportErrors.NoManufacturerCategory;
        }

        if (RightsRefusal(plan) is { } refusal)
        {
            return refusal;
        }

        if (!command.Commit)
        {
            return ResultOf(plan, committed: false);
        }

        return await ApplyAsync(plan, snapshot, leftOut, cancellationToken);
    }

    private static ApprovedVendorImportResult ResultOf(ApprovedVendorImportPlan plan, bool committed) =>
        new(
            committed,
            plan.RowsRead,
            plan.RowsLeftOut,
            plan.RowsRefused,
            new ImportCount(plan.NewSuppliers.Count, plan.SuppliersExisting),
            new ImportCount(plan.NewManufacturers.Count, plan.ManufacturersExisting),
            new ImportCount(plan.NewItems.Count, plan.ItemsExisting),
            new ImportCount(plan.NewItemSuppliers.Count, plan.ItemSuppliersExisting),
            new ImportCount(plan.NewSupplierManufacturers.Count, plan.SupplierManufacturersExisting),
            new ImportCount(plan.NewApprovals.Count, plan.ApprovalsExisting),
            new ImportCount(plan.NewItemManufacturers.Count, plan.ItemManufacturersExisting),
            new ImportCount(plan.NewSupplierGroups.Count, plan.SupplierGroupsExisting),
            [.. plan.Remarks.Take(MaxRemarks).Select(remark => new ApprovedVendorImportRemark(remark.Row, remark.Number, remark.Code, SeverityWord(remark.Severity), remark.Message))],
            plan.Remarks.Count);

    private static string SeverityWord(ReadSeverity severity) => severity switch
    {
        ReadSeverity.Warning => "warning",
        ReadSeverity.Check => "check",
        _ => "info",
    };

    /// <summary>Why this person may not load what the list would do, in words: adding takes the right to add, and changing what exists takes the right to change it.</summary>
    private Error? RightsRefusal(ApprovedVendorImportPlan plan)
    {
        if (plan.NewItems.Count > 0 && !caller.Allows(PermissionCodes.Procurement.Basic.Items.Item.Create))
        {
            return SupplierImportErrors.MayNot($"adds {plan.NewItems.Count:N0} items, and you may not add items");
        }

        var namesSuppliersOnExistingItems = plan.NewItemSuppliers.Any(link => link.Item.ExistingId is not null)
            || plan.NewApprovals.Any(approval => approval.Item.ExistingId is not null)
            || plan.NewItemManufacturers.Any(link => link.Item.ExistingId is not null);
        if (namesSuppliersOnExistingItems && !caller.Allows(PermissionCodes.Procurement.Basic.Items.Item.Edit))
        {
            return SupplierImportErrors.MayNot("adds suppliers or manufacturers to items that the company has already, and you may not change items");
        }

        var addsToExistingSuppliers = plan.NewItemSuppliers.Any(link => link.Supplier.ExistingId is not null)
            || plan.NewSupplierManufacturers.Any(link => link.Supplier.ExistingId is not null)
            || plan.NewSupplierGroups.Any(link => link.Supplier.ExistingId is not null);
        return addsToExistingSuppliers && !caller.Allows(PermissionCodes.Operations.Basic.Suppliers.Supplier.Edit)
            ? SupplierImportErrors.MayNot("adds to suppliers that the company has already, and you may not change suppliers")
            : null;
    }

    /// <summary>Everything the plan needs to know about what the company holds, read once and not tracked.</summary>
    private async Task<Snapshot> SnapshotAsync(IReadOnlyList<string> leftOut, CancellationToken cancellationToken)
    {
        var items = await db.Items.AsNoTracking().Select(item => new { item.Id, item.Code, item.NormalizedCode, item.ProductGroupCode, item.IsActive }).ToListAsync(cancellationToken);
        // A list's number is the item's product group ID; an item without one (made by the company) is told by its own ID, as before.
        string ListKey(string normalizedCode, string? productGroupCode) => VendorListNumbers.Key(productGroupCode is null ? normalizedCode : OrgText.NormalizeCode(productGroupCode));
        var reachable = (await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking().Select(supplier => supplier.Id).ToListAsync(cancellationToken)).ToHashSet();
        // The manufacturers are among the suppliers: the ones of the Manufacturer category, whichever branch keeps them. They are found by the words a file uses for them as well as by their numbers.
        var manufacturerCategory = await Manufacturers.CategoryIdAsync(db, cancellationToken);
        var suppliers = await db.AcrossBranches<Supplier>().AsNoTracking()
            .Select(supplier => new { supplier.Id, supplier.Code, supplier.NormalizedCode, supplier.NormalizedName, supplier.IsActive, supplier.SupplierCategoryId })
            .ToListAsync(cancellationToken);
        var aliases = (await db.ManufacturerAliases.AsNoTracking().Select(alias => new { alias.ManufacturerId, alias.NormalizedAlias }).ToListAsync(cancellationToken))
            .GroupBy(alias => alias.ManufacturerId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(alias => alias.NormalizedAlias)]);
        var groups = await db.ProductGroups.AsNoTracking()
            .Where(group => group.Level != ProductGroupLevel.Product)
            .Select(group => new { group.Id, group.NormalizedNumber, group.Level, group.ParentId })
            .ToListAsync(cancellationToken);
        var countries = await db.Countries.AsNoTracking().Select(country => new CountryName(country.Code, country.Name)).ToListAsync(cancellationToken);

        // Only what links live records counts: the rows of an item or a supplier that was deleted stay, and are nobody's to count.
        var liveItems = items.Select(item => item.Id).ToHashSet();
        var liveSuppliers = suppliers.Select(supplier => supplier.Id).ToHashSet();
        var links = (await db.ItemSuppliers.AsNoTracking().Select(link => new { link.Id, link.ItemId, link.SupplierId }).ToListAsync(cancellationToken))
            .Where(link => liveItems.Contains(link.ItemId) && liveSuppliers.Contains(link.SupplierId))
            .ToList();
        var linkOf = links.ToDictionary(link => link.Id);
        var supplierMakers = (await db.SupplierManufacturers.AsNoTracking().Select(link => new { link.SupplierId, link.ManufacturerId }).ToListAsync(cancellationToken))
            .Where(link => liveSuppliers.Contains(link.SupplierId))
            .Select(link => (link.SupplierId, link.ManufacturerId))
            .ToHashSet();
        var approvals = (await db.ItemSupplierApprovals.AsNoTracking().Select(approval => new { approval.ItemSupplierId, approval.ManufacturerId }).ToListAsync(cancellationToken))
            .Where(approval => linkOf.ContainsKey(approval.ItemSupplierId))
            .ToList();
        var itemMakers = (await db.ItemManufacturers.AsNoTracking().Select(link => new { link.ItemId, link.ManufacturerId }).ToListAsync(cancellationToken))
            .Where(link => liveItems.Contains(link.ItemId))
            .Select(link => (link.ItemId, link.ManufacturerId))
            .ToHashSet();
        var supplierGroups = (await db.SupplierProductGroups.AsNoTracking().Select(link => new { link.SupplierId, link.ProductGroupId }).ToListAsync(cancellationToken))
            .Where(link => liveSuppliers.Contains(link.SupplierId))
            .Select(link => (link.SupplierId, link.ProductGroupId))
            .ToHashSet();

        var approvalsOfLink = approvals
            .GroupBy(approval => approval.ItemSupplierId)
            .ToDictionary(group => group.Key, group => group.Select(approval => (approval.ManufacturerId, linkOf[group.Key].ItemId, linkOf[group.Key].SupplierId)).ToList());

        var context = new VendorListContext(
            [.. items.Select(item => new ExistingVendorItem(item.Id, ListKey(item.NormalizedCode, item.ProductGroupCode), item.IsActive))],
            [.. suppliers.Select(supplier =>
            {
                var isManufacturer = manufacturerCategory is { } category && supplier.SupplierCategoryId == category;
                return new ExistingVendorSupplier(
                    supplier.Id,
                    VendorListNumbers.Key(supplier.NormalizedCode),
                    supplier.NormalizedName,
                    supplier.IsActive,
                    reachable.Contains(supplier.Id),
                    isManufacturer,
                    isManufacturer ? aliases.GetValueOrDefault(supplier.Id, []) : null);
            })],
            [.. groups.Select(group => new ExistingVendorGroup(group.Id, VendorListNumbers.Key(group.NormalizedNumber), group.Level, group.ParentId))],
            countries,
            new ExistingVendorLinks(
                links.Select(link => (link.ItemId, link.SupplierId)).ToHashSet(),
                supplierMakers,
                approvals.Select(approval => (linkOf[approval.ItemSupplierId].ItemId, linkOf[approval.ItemSupplierId].SupplierId, approval.ManufacturerId)).ToHashSet(),
                itemMakers,
                supplierGroups),
            leftOut.ToHashSet(StringComparer.Ordinal));

        // The log names a manufacturer by its supplier ID, as it names a supplier.
        var supplierCodes = suppliers.ToDictionary(supplier => supplier.Id, supplier => supplier.Code);

        return new Snapshot(
            context,
            manufacturerCategory,
            items.GroupBy(item => ListKey(item.NormalizedCode, item.ProductGroupCode), StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First().Id, StringComparer.Ordinal),
            suppliers.GroupBy(supplier => VendorListNumbers.Key(supplier.NormalizedCode), StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First().Id, StringComparer.Ordinal),
            supplierCodes,
            items.ToDictionary(item => item.Id, item => item.Code),
            links.ToDictionary(link => (link.ItemId, link.SupplierId), link => link.Id),
            approvalsOfLink,
            itemMakers.GroupBy(link => link.ItemId).ToDictionary(group => group.Key, group => group.Select(link => supplierCodes.GetValueOrDefault(link.ManufacturerId, "?")).ToList()));
    }

    /// <summary>
    /// Saves the plan in one transaction, in three saves: the new items and suppliers (the manufacturers are suppliers of the Manufacturer category); then the links between them; then what each supplier is approved for, with what the log says
    /// about the items and suppliers that gained something. Between saves the tracker is emptied, so that saving tens of thousands of rows does not get slower with every row. If somebody changed
    /// one of the records meanwhile, or made one with the same number, nothing is saved and the person is told to check the file again.
    /// </summary>
    private async Task<Result<ApprovedVendorImportResult>> ApplyAsync(ApprovedVendorImportPlan plan, Snapshot held, IReadOnlyList<string> leftOut, CancellationToken cancellationToken)
    {
        var itemIds = new Dictionary<string, long>(held.Items, StringComparer.Ordinal);
        var supplierIds = new Dictionary<string, long>(held.Suppliers, StringComparer.Ordinal);
        var today = await WorkingContextSupport.TodayAsync(db, org.CompanyId ?? throw new OrgContextNotSetException("A list is loaded in a company."), time, cancellationToken);

        await using var transaction = await db.BeginTransactionAsync(cancellationToken);
        try
        {
            // 1. What is new. The suppliers, the manufacturers among them, are made while the branch is selected, and before anything asks to change a supplier of another branch.
            // The list's number is the item's product group ID. The item ID is the company's own: the next of its pattern, for the person to change.
            var usedCodes = plan.NewItems.Count == 0
                ? []
                : await db.ItemsIncludingDeleted().AsNoTracking().Select(item => item.Code).ToListAsync(cancellationToken);
            var newItems = new List<(string Key, Item Item)>();
            foreach (var planned in plan.NewItems)
            {
                var code = RecordCodes.NextOwn(usedCodes) ?? "ITM-00001";
                usedCodes.Add(code);
                newItems.Add((planned.Key, Item.Create(new ItemProfile(code, planned.Name, null, planned.GroupId, ProductGroupCode: planned.Key), isActive: true)));
            }

            // One supplier for each number the list adds: a manufacturer is a supplier of the Manufacturer category, with the country the file names, and a number the file gives as a vendor and as a
            // manufacturer is one of them (the plan says so, so that one code is never made twice).
            var newSuppliers = plan.NewRecords
                .Select(planned => (planned.Key, Supplier: Supplier.Create(
                    new SupplierProfile(planned.Key, planned.Name, today, CountryCode: planned.CountryCode, SupplierCategoryId: planned.IsManufacturer ? held.ManufacturerCategoryId : null),
                    isActive: true)))
                .ToList();
            await db.Items.AddRangeAsync(newItems.Select(made => made.Item), cancellationToken);
            await db.Suppliers.AddRangeAsync(newSuppliers.Select(made => made.Supplier), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            foreach (var (key, item) in newItems)
            {
                itemIds[key] = item.Id;
            }

            foreach (var (key, supplier) in newSuppliers)
            {
                supplierIds[key] = supplier.Id;
            }

            db.ChangeTracker.Clear();

            long ItemOf(VendorRef reference) => reference.ExistingId ?? itemIds[reference.Key];
            long SupplierOf(VendorRef reference) => reference.ExistingId ?? supplierIds[reference.Key];
            long MakerOf(VendorRef reference) => reference.ExistingId ?? supplierIds[reference.Key];

            // 2. The links. A supplier the company has already, in a list shared by the branches, may belong to another branch.
            if (plan.NewItemSuppliers.Any(link => link.Supplier.ExistingId is not null)
                || plan.NewSupplierManufacturers.Any(link => link.Supplier.ExistingId is not null)
                || plan.NewSupplierGroups.Any(link => link.Supplier.ExistingId is not null))
            {
                await reach.PrepareWriteAsync<Supplier>(cancellationToken);
            }

            await db.SupplierManufacturers.AddRangeAsync(plan.NewSupplierManufacturers.Select(link => SupplierManufacturer.Link(SupplierOf(link.Supplier), MakerOf(link.Manufacturer))), cancellationToken);
            await db.ItemManufacturers.AddRangeAsync(plan.NewItemManufacturers.Select(link => ItemManufacturer.Link(ItemOf(link.Item), MakerOf(link.Manufacturer))), cancellationToken);
            await db.SupplierProductGroups.AddRangeAsync(plan.NewSupplierGroups.Select(link => SupplierProductGroup.Link(SupplierOf(link.Supplier), link.GroupId)), cancellationToken);
            var newLinks = plan.NewItemSuppliers.Select(link => ItemSupplier.Link(ItemOf(link.Item), SupplierOf(link.Supplier))).ToList();
            await db.ItemSuppliers.AddRangeAsync(newLinks, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            var linkIds = new Dictionary<(long Item, long Supplier), long>(held.LinkIds);
            foreach (var link in newLinks)
            {
                linkIds[(link.ItemId, link.SupplierId)] = link.Id;
            }

            db.ChangeTracker.Clear();

            // 3. What each supplier is approved for, and what the log says about the items and suppliers that gained something. Loaded last, so that nothing else can have changed them meanwhile.
            await db.ItemSupplierApprovals.AddRangeAsync(
                plan.NewApprovals.Select(approval => ItemSupplierApproval.Create(linkIds[(ItemOf(approval.Item), SupplierOf(approval.Supplier))], approval.Manufacturer is { } maker ? MakerOf(maker) : null, approval.Remarks)),
                cancellationToken);
            await RecordItemsAsync(plan, held, itemIds, cancellationToken);
            await RecordSuppliersAsync(plan, held, cancellationToken);
            await RememberLeftOutAsync(leftOut, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when ((exception is DbUpdateException update && DbFailures.IsUniqueViolation(update)) || exception is ConcurrencyConflictException)
        {
            db.ChangeTracker.Clear();
            return SupplierImportErrors.ChangedMeanwhile;
        }

        return ResultOf(plan, committed: true);
    }

    /// <summary>
    /// Says in the log of each item that gained suppliers, approvals or manufacturers which ones, by the suppliers' IDs only and the manufacturers' IDs (an item's log never names a supplier
    /// by its name).
    /// </summary>
    private async Task RecordItemsAsync(ApprovedVendorImportPlan plan, Snapshot held, Dictionary<string, long> itemIds, CancellationToken cancellationToken)
    {
        long ItemOf(VendorRef reference) => reference.ExistingId ?? itemIds[reference.Key];
        string SupplierCode(VendorRef reference) => reference.ExistingId is { } id ? held.SupplierCodes.GetValueOrDefault(id, reference.Key) : reference.Key;
        string MakerCode(VendorRef? reference) => reference is not { } maker ? "local" : maker.ExistingId is { } id ? held.SupplierCodes.GetValueOrDefault(id, maker.Key) : maker.Key;

        var addedSuppliers = plan.NewItemSuppliers.GroupBy(link => ItemOf(link.Item)).ToDictionary(group => group.Key, group => group.Select(link => SupplierCode(link.Supplier)).ToList());
        var addedApprovals = plan.NewApprovals.GroupBy(approval => ItemOf(approval.Item)).ToDictionary(group => group.Key, group => group.Select(approval => $"{SupplierCode(approval.Supplier)}: {MakerCode(approval.Manufacturer)}").ToList());
        var addedMakers = plan.NewItemManufacturers.GroupBy(link => ItemOf(link.Item)).ToDictionary(group => group.Key, group => group.Select(link => MakerCode(link.Manufacturer)).ToList());
        var touched = addedSuppliers.Keys.Concat(addedApprovals.Keys).Concat(addedMakers.Keys).Distinct().ToList();
        if (touched.Count == 0)
        {
            return;
        }

        var madeNow = plan.NewItems.Select(planned => itemIds[planned.Key]).ToHashSet();
        var heldSuppliersOfItem = held.LinkIds.GroupBy(link => link.Key.Item).ToDictionary(group => group.Key, group => group.Select(link => held.SupplierCodes.GetValueOrDefault(link.Key.Supplier, "?")).ToList());
        var heldApprovalsOfItem = held.ApprovalsOfLink.Values.SelectMany(rows => rows).GroupBy(row => row.Item)
            .ToDictionary(group => group.Key, group => group.Select(row => $"{held.SupplierCodes.GetValueOrDefault(row.Supplier, "?")}: {(row.Manufacturer is { } maker ? held.SupplierCodes.GetValueOrDefault(maker, "?") : "local")}").ToList());

        foreach (var chunk in touched.Chunk(500))
        {
            var ids = chunk.ToList();
            foreach (var item in await db.Items.Where(candidate => ids.Contains(candidate.Id)).ToListAsync(cancellationToken))
            {
                var fresh = madeNow.Contains(item.Id);
                var before = new Dictionary<string, object?>();
                var after = new Dictionary<string, object?>();
                var parts = new List<string>();
                if (addedSuppliers.ContainsKey(item.Id) || addedApprovals.ContainsKey(item.Id))
                {
                    var suppliersBefore = heldSuppliersOfItem.GetValueOrDefault(item.Id, []).Order(StringComparer.Ordinal).ToList();
                    var approvalsBefore = heldApprovalsOfItem.GetValueOrDefault(item.Id, []).Order(StringComparer.Ordinal).ToList();
                    before["suppliers"] = suppliersBefore;
                    before["supplier approvals"] = approvalsBefore;
                    after["suppliers"] = suppliersBefore.Concat(addedSuppliers.GetValueOrDefault(item.Id, [])).Order(StringComparer.Ordinal).ToList();
                    after["supplier approvals"] = approvalsBefore.Concat(addedApprovals.GetValueOrDefault(item.Id, [])).Order(StringComparer.Ordinal).ToList();
                    parts.Add("suppliers");
                }

                if (addedMakers.TryGetValue(item.Id, out var makersAdded))
                {
                    var makersBefore = held.ApprovedManufacturersOfItem.GetValueOrDefault(item.Id, []).Order(StringComparer.Ordinal).ToList();
                    before["manufacturers"] = makersBefore;
                    after["manufacturers"] = makersBefore.Concat(makersAdded).Order(StringComparer.Ordinal).ToList();
                    parts.Add("manufacturers");
                }

                item.RecordRelatedChange($"{(fresh ? "Added" : "Updated")} the {string.Join(" and ", parts)} of Item '{item.Name}'", fresh ? null : before, after);
            }
        }
    }

    /// <summary>
    /// A supplier the company had already that gained items, manufacturers or groups says so in its own log and moves its version, so that a window of it that was open before the list was loaded
    /// is out of date, and its save does not take away what the list added.
    /// </summary>
    private async Task RecordSuppliersAsync(ApprovedVendorImportPlan plan, Snapshot held, CancellationToken cancellationToken)
    {
        string ItemCode(VendorRef reference) => reference.ExistingId is { } id ? held.ItemCodes.GetValueOrDefault(id, reference.Key) : reference.Key;
        string MakerCode(VendorRef reference) => reference.ExistingId is { } id ? held.SupplierCodes.GetValueOrDefault(id, reference.Key) : reference.Key;

        var items = plan.NewItemSuppliers.Where(link => link.Supplier.ExistingId is not null).GroupBy(link => link.Supplier.ExistingId!.Value).ToDictionary(group => group.Key, group => group.Select(link => ItemCode(link.Item)).ToList());
        var makers = plan.NewSupplierManufacturers.Where(link => link.Supplier.ExistingId is not null).GroupBy(link => link.Supplier.ExistingId!.Value).ToDictionary(group => group.Key, group => group.Select(link => MakerCode(link.Manufacturer)).ToList());
        var groups = plan.NewSupplierGroups.Where(link => link.Supplier.ExistingId is not null).GroupBy(link => link.Supplier.ExistingId!.Value).ToDictionary(group => group.Key, group => group.Select(link => link.GroupKey).ToList());
        var touched = items.Keys.Concat(makers.Keys).Concat(groups.Keys).Distinct().ToList();
        if (touched.Count == 0)
        {
            return;
        }

        foreach (var chunk in touched.Chunk(500))
        {
            var ids = chunk.ToList();
            foreach (var supplier in await db.AcrossBranches<Supplier>().Where(candidate => ids.Contains(candidate.Id)).ToListAsync(cancellationToken))
            {
                // What the supplier gained, and only that: its items, its manufacturers, the groups it deals in (by their numbers).
                var gained = new Dictionary<string, object?>();
                var parts = new List<string>();
                if (items.TryGetValue(supplier.Id, out var itemsAdded))
                {
                    gained["items"] = itemsAdded.Order(StringComparer.Ordinal).ToList();
                    parts.Add("items");
                }

                if (makers.TryGetValue(supplier.Id, out var makersAdded))
                {
                    gained["manufacturers"] = makersAdded.Order(StringComparer.Ordinal).ToList();
                    parts.Add("manufacturers");
                }

                if (groups.TryGetValue(supplier.Id, out var groupsAdded))
                {
                    gained["groups"] = groupsAdded.Order(StringComparer.Ordinal).ToList();
                    parts.Add("groups");
                }

                var said = parts.Count == 1 ? parts[0] : string.Join(", ", parts[..^1]) + " and " + parts[^1];
                supplier.RecordRelatedChange($"Added the {said} of Supplier '{supplier.Name}' from a vendor list", null, gained);
            }
        }
    }

    /// <summary>Keeps the vendor numbers this import left out for the next one, and says so in the log when they are not the ones kept before.</summary>
    private async Task RememberLeftOutAsync(IReadOnlyList<string> leftOut, CancellationToken cancellationToken)
    {
        var row = await db.OperationsSettings.FirstOrDefaultAsync(cancellationToken);
        var before = VendorLeftOutText.Parse(row?.VendorsLeftOut).Order(StringComparer.Ordinal).ToList();
        var after = leftOut.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (before.SequenceEqual(after, StringComparer.Ordinal))
        {
            return;
        }

        if (row is null)
        {
            row = OperationsSettings.Create();
            db.OperationsSettings.Add(row);
        }

        row.LeaveVendorsOut(after);
        activity.Stage(new ActivityRecord(
            ActivityTypes.ModifySettings,
            "Changed the vendors that a vendor list import leaves out",
            "Operations",
            "Settings",
            nameof(OperationsSettings),
            org.CompanyId!.Value.ToString(CultureInfo.InvariantCulture),
            JsonSerializer.SerializeToElement(new { vendorsLeftOut = before }, Json),
            JsonSerializer.SerializeToElement(new { vendorsLeftOut = after }, Json),
            Label: "Vendor list import"));
    }
}
