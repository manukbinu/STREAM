using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal sealed class ListSuppliersHandler(IAdministrationDb db, BranchReach reach) : IHandler<ListSuppliersQuery, PagedResult<SupplierSummary>>
{
    public async Task<Result<PagedResult<SupplierSummary>>> HandleAsync(ListSuppliersQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (await reach.VisibleAsync<Supplier>(status == StatusFilter.Deleted, cancellationToken)).AsNoTracking();
        rows = status switch
        {
            StatusFilter.Active => rows.Where(row => row.IsActive),
            StatusFilter.Inactive => rows.Where(row => !row.IsActive),
            StatusFilter.Deleted => rows.Where(row => row.IsDeleted),
            _ => rows,
        };

        if (OrgText.CleanCountryCode(query.CountryCode) is { } country)
        {
            rows = rows.Where(row => row.CountryCode == country);
        }

        if (query.SupplierCategoryId is { } category)
        {
            rows = rows.Where(row => row.SupplierCategoryId == category);
        }

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            var contacts = db.SupplierContacts.Where(contact => !contact.IsDeleted);
            var otherNames = db.ManufacturerAliases.Where(alias => !alias.IsDeleted);
            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape)
                || (row.TaxNumber != null && EF.Functions.Like(SqlText.Lower(row.TaxNumber), pattern, ListSupport.LikeEscape))
                || (row.TradeLicenceNumber != null && EF.Functions.Like(SqlText.Lower(row.TradeLicenceNumber), pattern, ListSupport.LikeEscape))
                || (row.Mobile != null && EF.Functions.Like(SqlText.Lower(row.Mobile), pattern, ListSupport.LikeEscape))
                || (row.Phone != null && EF.Functions.Like(SqlText.Lower(row.Phone), pattern, ListSupport.LikeEscape))
                || contacts.Any(contact => contact.SupplierId == row.Id && EF.Functions.Like(SqlText.Lower(contact.Name), pattern, ListSupport.LikeEscape))
                || otherNames.Any(alias => alias.ManufacturerId == row.Id && EF.Functions.Like(SqlText.Lower(alias.Alias), pattern, ListSupport.LikeEscape)));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var categoryNames = db.SupplierCategoriesIncludingDeleted();
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "name" => rows.OrderedBy(row => SqlText.Lower(row.Name), descending),
            "countrycode" => rows.OrderedBy(row => row.CountryCode ?? string.Empty, descending),
            "taxnumber" => rows.OrderedBy(row => row.TaxNumber ?? string.Empty, descending),
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            "suppliercategory" => rows.OrderedBy(row => categoryNames.Where(category => category.Id == row.SupplierCategoryId).Select(category => category.Name).FirstOrDefault() ?? string.Empty, descending),
            "createdat" => rows.OrderedByMoment(row => row.CreatedAt, row => row.NormalizedCode, descending),
            "deletedat" => rows.OrderedByMoment(row => row.DeletedAt, row => row.NormalizedCode, descending),
            _ => rows.OrderedBy(row => row.NormalizedCode, descending),
        };

        var page = await ListSupport.PageAsync(
            ordered.Select(row => new SupplierSummary(
                row.Id,
                row.Code,
                row.Name,
                row.CountryCode,
                row.Mobile,
                row.TaxNumber,
                row.PaymentScheduleId,
                null,
                row.BranchId,
                string.Empty,
                row.IsActive,
                row.IsDeleted,
                EF.Property<uint>(row, OperationsReads.VersionColumn),
                row.SupplierCategoryId)),
            query.Page,
            cancellationToken);

        var branches = await db.BranchNamesAsync(page.Items.Select(item => item.BranchId), cancellationToken);
        var schedules = await db.PaymentScheduleNamesAsync(page.Items.Select(item => item.PaymentScheduleId), cancellationToken);
        var categoryIds = page.Items.Select(item => item.SupplierCategoryId).OfType<long>().Distinct().ToList();
        var categories = categoryIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.SupplierCategoriesIncludingDeleted().AsNoTracking().Where(category => categoryIds.Contains(category.Id)).ToDictionaryAsync(category => category.Id, category => category.Name, cancellationToken);
        var items = page.Items
            .Select(item => item with
            {
                BranchName = branches.GetValueOrDefault(item.BranchId, string.Empty),
                PaymentSchedule = item.PaymentScheduleId is { } id ? schedules.GetValueOrDefault(id) : null,
                SupplierCategory = item.SupplierCategoryId is { } categoryId ? categories.GetValueOrDefault(categoryId) : null,
            })
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class GetSupplierHandler(IAdministrationDb db, BranchReach reach) : IHandler<GetSupplierQuery, SupplierDetail>
{
    public async Task<Result<SupplierDetail>> HandleAsync(GetSupplierQuery query, CancellationToken cancellationToken)
    {
        var supplier = await (await reach.VisibleAsync<Supplier>(query.IncludeDeleted, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (supplier is null)
        {
            return SupplierErrors.NotFound;
        }

        var version = await (await reach.VisibleAsync<Supplier>(query.IncludeDeleted, cancellationToken))
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => EF.Property<uint>(candidate, OperationsReads.VersionColumn))
            .FirstAsync(cancellationToken);
        return await SupplierReads.DetailAsync(db, supplier, version, cancellationToken);
    }
}

/// <summary>
/// The ID to propose for a new supplier. It looks at every ID the company has used, in every branch and deleted ones included, so that the
/// proposal does not collide with a supplier the person cannot see.
/// </summary>
internal sealed class GetNextSupplierCodeHandler(IAdministrationDb db) : IHandler<GetNextSupplierCodeQuery, NextSupplierCode>
{
    public async Task<Result<NextSupplierCode>> HandleAsync(GetNextSupplierCodeQuery query, CancellationToken cancellationToken)
    {
        var used = await db.AcrossBranches<Supplier>(includeDeleted: true).AsNoTracking()
            .OrderBy(supplier => supplier.CreatedAt).ThenBy(supplier => supplier.Id)
            .Select(supplier => supplier.Code)
            .ToListAsync(cancellationToken);
        return new NextSupplierCode(RecordCodes.NextOwn(used));
    }
}

/// <summary>The suppliers the person may see that have the same TRN or trade licence number as the one being typed.</summary>
internal sealed class FindSupplierDuplicatesHandler(BranchReach reach) : IHandler<FindSupplierDuplicatesQuery, IReadOnlyList<SupplierDuplicate>>
{
    private const int Most = 5;

    public async Task<Result<IReadOnlyList<SupplierDuplicate>>> HandleAsync(FindSupplierDuplicatesQuery query, CancellationToken cancellationToken)
    {
        var tax = OrgText.Clean(query.TaxNumber)?.ToLowerInvariant();
        var licence = OrgText.Clean(query.TradeLicenceNumber)?.ToLowerInvariant();
        if (tax is null && licence is null)
        {
            return Array.Empty<SupplierDuplicate>();
        }

        var except = query.ExceptId ?? 0;
        var found = await (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking()
            .Where(supplier => supplier.Id != except
                && ((tax != null && supplier.TaxNumber != null && SqlText.Lower(supplier.TaxNumber) == tax)
                    || (licence != null && supplier.TradeLicenceNumber != null && SqlText.Lower(supplier.TradeLicenceNumber) == licence)))
            .OrderBy(supplier => supplier.NormalizedCode)
            .Take(Most)
            .Select(supplier => new { supplier.Id, supplier.Code, supplier.Name, supplier.TaxNumber, supplier.TradeLicenceNumber })
            .ToListAsync(cancellationToken);

        return found
            .Select(supplier => new SupplierDuplicate(
                supplier.Id,
                supplier.Code,
                supplier.Name,
                tax is not null && string.Equals(supplier.TaxNumber, tax, StringComparison.OrdinalIgnoreCase),
                licence is not null && string.Equals(supplier.TradeLicenceNumber, licence, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }
}

internal static class SupplierReads
{
    public static async Task<SupplierDetail> DetailAsync(IAdministrationDb db, Supplier supplier, uint version, CancellationToken cancellationToken)
    {
        var id = supplier.Id;

        var accounts = await db.SupplierBankAccounts.AsNoTracking()
            .Where(account => account.SupplierId == id)
            .OrderBy(account => account.SortOrder).ThenBy(account => account.Id)
            .Select(account => new SupplierBankAccountDetail(
                account.Id,
                account.AccountName,
                account.AccountNumber,
                account.Iban,
                account.BankName,
                account.BankBranch,
                account.SwiftCode,
                account.CurrencyCode,
                account.CountryCode,
                account.EmirateCode,
                account.BankAddress,
                account.IsDefault))
            .ToListAsync(cancellationToken);

        var contacts = await db.SupplierContacts.AsNoTracking()
            .Where(contact => contact.SupplierId == id)
            .OrderBy(contact => contact.SortOrder).ThenBy(contact => contact.Id)
            .Select(contact => new SupplierContactDetail(contact.Id, contact.Name, contact.Number, contact.Designation, contact.Email))
            .ToListAsync(cancellationToken);

        var termIds = await db.SupplierTerms.AsNoTracking().Where(link => link.SupplierId == id).Select(link => link.TermsId).ToListAsync(cancellationToken);
        var terms = await db.AcrossBranches<TermsAndConditions>(includeDeleted: true).AsNoTracking()
            .Where(candidate => termIds.Contains(candidate.Id))
            .OrderBy(candidate => candidate.Title)
            .Select(candidate => new SupplierTermsDetail(candidate.Id, candidate.Title, candidate.Body))
            .ToListAsync(cancellationToken);

        var documents = await db.SupplierDocuments.AsNoTracking()
            .Where(document => document.SupplierId == id)
            .OrderBy(document => document.Id)
            .ToListAsync(cancellationToken);
        var typeIds = documents.Select(document => document.DocumentTypeId).Distinct().ToList();
        var types = await db.AcrossBranches<DocumentType>(includeDeleted: true).AsNoTracking()
            .Where(type => typeIds.Contains(type.Id))
            .ToDictionaryAsync(type => type.Id, type => type.Name, cancellationToken);

        var fileIds = documents.Select(document => document.FileId).Concat(supplier.PictureFileId is { } picture ? [picture] : []).Distinct().ToList();
        var files = await db.SupplierFiles.AsNoTracking()
            .Where(file => fileIds.Contains(file.Id))
            .ToDictionaryAsync(file => file.Id, file => new SupplierFileDetail(file.Id, file.FileName, file.ContentType, file.SizeBytes), cancellationToken);

        // What the supplier deals in, named whether or not it is still offered: a manufacturer or a product group that a supplier deals in is switched off rather than deleted.
        // The links and the names are read apart: "including deleted" applies to a whole query, so joining them would bring back the links that were taken away.
        // A manufacturer sells its own make directly and never lists itself among what it deals in.
        var manufacturerIds = await db.SupplierManufacturers.AsNoTracking()
            .Where(link => link.SupplierId == id && link.ManufacturerId != id)
            .OrderBy(link => link.Id)
            .Select(link => link.ManufacturerId)
            .ToListAsync(cancellationToken);
        var manufacturerLabels = await db.ManufacturerLabelsAsync(manufacturerIds.Select(manufacturerId => (long?)manufacturerId), cancellationToken);
        var manufacturers = manufacturerIds.Select(manufacturerId => new SupplierSupplyDetail(manufacturerId, manufacturerLabels.GetValueOrDefault(manufacturerId, string.Empty))).ToList();

        var groupIds = await db.SupplierProductGroups.AsNoTracking()
            .Where(link => link.SupplierId == id)
            .OrderBy(link => link.Id)
            .Select(link => link.ProductGroupId)
            .ToListAsync(cancellationToken);
        var groupLabels = await db.ProductGroupLabelsAsync(groupIds.Select(groupId => (long?)groupId), cancellationToken);
        var groups = groupIds.Select(groupId => new SupplierSupplyDetail(groupId, groupLabels.GetValueOrDefault(groupId, string.Empty))).ToList();

        // The items the supplier is named for: the items' own list, read from this side. An item that has been deleted is not shown (its row stays, and is back with the item).
        var itemLinks = await db.ItemSuppliers.AsNoTracking()
            .Where(link => link.SupplierId == id)
            .Select(link => new { link.Id, link.ItemId })
            .ToListAsync(cancellationToken);
        var linkedItems = itemLinks.Select(link => link.ItemId).ToList();
        var itemRows = await db.Items.AsNoTracking()
            .Where(item => linkedItems.Contains(item.Id))
            .OrderBy(item => item.NormalizedCode).ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.Code, item.Name, item.IsActive })
            .ToListAsync(cancellationToken);

        // What the supplier is approved for on each of them, which the item's window changes.
        var linkIds = itemLinks.Select(link => link.Id).ToList();
        var approvals = linkIds.Count == 0
            ? []
            : await db.ItemSupplierApprovals.AsNoTracking()
                .Where(approval => linkIds.Contains(approval.ItemSupplierId))
                .Select(approval => new { approval.ItemSupplierId, approval.ManufacturerId, approval.Remarks })
                .ToListAsync(cancellationToken);
        var approvalLabels = await db.ManufacturerLabelsAsync(approvals.Select(approval => approval.ManufacturerId), cancellationToken);
        var linkOf = itemLinks.ToDictionary(link => link.ItemId, link => link.Id);
        var items = itemRows
            .Select(item => new SupplierItemDetail(
                item.Id,
                item.Code,
                item.Name,
                item.IsActive,
                ItemReads.ApprovalsOf(approvals.Where(approval => approval.ItemSupplierId == linkOf[item.Id]).Select(approval => (approval.ManufacturerId, approval.Remarks)), approvalLabels)))
            .ToList();

        var branches = await db.BranchNamesAsync([supplier.BranchId], cancellationToken);
        var schedules = await db.PaymentScheduleNamesAsync([supplier.PaymentScheduleId], cancellationToken);

        // The category is named whether or not it is still offered, and says whether this supplier is a manufacturer: only then it has other names and items it makes.
        var category = supplier.SupplierCategoryId is { } categoryId
            ? await db.SupplierCategoriesIncludingDeleted().AsNoTracking()
                .Where(candidate => candidate.Id == categoryId)
                .Select(candidate => new { candidate.Code, candidate.Name, candidate.NormalizedCode })
                .FirstOrDefaultAsync(cancellationToken)
            : null;
        var isManufacturer = category?.NormalizedCode == SupplierCategory.ManufacturerCode;
        var aliases = isManufacturer ? (await db.ManufacturerAliasesAsync([id], cancellationToken)).GetValueOrDefault(id, []) : [];
        var madeItems = isManufacturer ? await MadeItemsAsync(db, id, cancellationToken) : [];

        return new SupplierDetail(
            supplier.Id,
            supplier.Code,
            supplier.Name,
            supplier.IsActive,
            supplier.InactiveReason,
            supplier.ActiveFrom,
            supplier.TaxNumber,
            supplier.TradeLicenceNumber,
            supplier.CountryCode,
            supplier.EmirateCode,
            supplier.PaymentScheduleId,
            supplier.PaymentScheduleId is { } schedule ? schedules.GetValueOrDefault(schedule) : null,
            supplier.Location,
            supplier.PoBox,
            supplier.Mobile,
            supplier.Phone,
            supplier.Email,
            supplier.Website,
            supplier.Fax,
            supplier.Address,
            supplier.PictureFileId is { } pictureId ? files.GetValueOrDefault(pictureId) : null,
            accounts,
            terms,
            contacts,
            [.. documents.Select(document => new SupplierDocumentDetail(
                document.Id,
                document.DocumentTypeId,
                types.GetValueOrDefault(document.DocumentTypeId, string.Empty),
                document.ExpiryDate,
                files[document.FileId],
                document.Remarks))],
            [.. manufacturers.Select(manufacturer => manufacturer.Id)],
            [.. groups.Select(group => group.Id)],
            manufacturers,
            groups,
            [.. items.Select(item => item.Id)],
            items,
            supplier.BranchId,
            branches.GetValueOrDefault(supplier.BranchId, string.Empty),
            supplier.IsDeleted,
            supplier.CreatedAt,
            supplier.ModifiedAt,
            version,
            supplier.SupplierCategoryId,
            category is null ? null : category.Code + " · " + category.Name,
            isManufacturer,
            aliases,
            madeItems);
    }

    /// <summary>
    /// The live items that list the supplier among their manufacturers, by item ID, each with the part number its line for the supplier gives. The links and the items are read apart: a link of a deleted
    /// item stays, and a deleted item is not shown.
    /// </summary>
    private static async Task<IReadOnlyList<SupplierMadeItemDetail>> MadeItemsAsync(IAdministrationDb db, long manufacturerId, CancellationToken cancellationToken)
    {
        var links = await db.ItemManufacturers.AsNoTracking()
            .Where(link => link.ManufacturerId == manufacturerId)
            .Select(link => new { link.ItemId, link.PartNumber })
            .ToListAsync(cancellationToken);
        if (links.Count == 0)
        {
            return [];
        }

        var itemIds = links.Select(link => link.ItemId).Distinct().ToList();
        var items = await db.Items.AsNoTracking()
            .Where(item => itemIds.Contains(item.Id))
            .OrderBy(item => item.NormalizedCode).ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.Code, item.Name, item.IsActive })
            .ToListAsync(cancellationToken);
        var partNumbers = links.GroupBy(link => link.ItemId).ToDictionary(group => group.Key, group => group.Select(link => link.PartNumber).FirstOrDefault());
        return [.. items.Select(item => new SupplierMadeItemDetail(item.Id, item.Code, item.Name, item.IsActive, partNumbers.GetValueOrDefault(item.Id)))];
    }
}

/// <summary>
/// The active suppliers the person may see whose ID or name contains what was typed, by ID and name and nothing else, at most 50: for naming the suppliers of an item (docs/adr/0072). Any
/// signed-in person may ask, so the name is told, and searched, only for somebody who works with items or suppliers; anybody else is answered IDs alone. Which suppliers there are is the same as
/// the supplier list shows. The suppliers a form already holds are named by <c>Ids</c>, whatever their status.
/// </summary>
internal sealed class ListSupplierIdOptionsHandler(BranchReach reach, ICallerSecurity caller) : IHandler<ListSupplierIdOptionsQuery, IReadOnlyList<SupplierIdOption>>
{
    public const int MaxTake = 50;

    public async Task<Result<IReadOnlyList<SupplierIdOption>>> HandleAsync(ListSupplierIdOptionsQuery query, CancellationToken cancellationToken)
    {
        var visible = (await reach.VisibleAsync<Supplier>(false, cancellationToken)).AsNoTracking();
        var take = Math.Clamp(query.Take ?? MaxTake, 1, MaxTake);
        var ids = (query.Ids ?? []).Distinct().Take(100).ToList();
        var term = ListSupport.SearchTerm(query.Search);
        var found = new List<SupplierIdOption>();
        var named = caller.Allows(PermissionCodes.Procurement.Basic.Items.Item.View)
            || caller.Allows(PermissionCodes.Procurement.Basic.Items.Item.Create)
            || caller.Allows(PermissionCodes.Procurement.Basic.Items.Item.Edit)
            || caller.Allows(PermissionCodes.Operations.Basic.Suppliers.Supplier.View);

        if (ids.Count > 0)
        {
            found.AddRange(await visible
                .Where(supplier => ids.Contains(supplier.Id))
                .OrderBy(supplier => supplier.NormalizedCode)
                .Select(supplier => new SupplierIdOption(supplier.Id, supplier.Code, named ? supplier.Name : null))
                .ToListAsync(cancellationToken));
        }

        if (term is not null || query.Ids is null)
        {
            var active = visible.Where(supplier => supplier.IsActive);
            if (term is not null)
            {
                var pattern = ListSupport.ContainsPattern(term);
                active = active.Where(supplier =>
                    EF.Functions.Like(SqlText.Lower(supplier.Code), pattern, ListSupport.LikeEscape)
                    || (named && EF.Functions.Like(SqlText.Lower(supplier.Name), pattern, ListSupport.LikeEscape)));
            }

            var matched = await active
                .OrderBy(supplier => supplier.NormalizedCode)
                .Take(take)
                .Select(supplier => new SupplierIdOption(supplier.Id, supplier.Code, named ? supplier.Name : null))
                .ToListAsync(cancellationToken);
            found.AddRange(matched.Where(option => found.TrueForAll(held => held.Id != option.Id)));
        }

        return found;
    }
}

internal sealed class ListSuppliersQueryValidator : AbstractValidator<ListSuppliersQuery>
{
    public ListSuppliersQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
