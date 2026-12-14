using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Procurement;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// What a supplier's form refers to and what belongs to it. A choice that is new on the supplier must be one the person is offered; one the
/// supplier already has may stay, even if it has since been switched off or belongs to a branch the person cannot see.
/// </summary>
internal sealed class SupplierRows(IAdministrationDb db, BranchReach reach, ICurrentUser currentUser, ICallerSecurity caller)
{
    /// <summary>The name of the bank accounts among the parts of a change.</summary>
    public const string BankAccountsPart = "bank accounts";

    /// <summary>Why the form cannot be saved, or null.</summary>
    public async Task<Error?> RefusalAsync(SupplierInput input, Supplier? current, CancellationToken cancellationToken)
    {
        if (!await IsKnownEmirateAsync(Emirate.CodeFor(OrgText.CleanCountryCode(input.CountryCode), input.EmirateCode), cancellationToken))
        {
            return SupplierErrors.OnField("supplier.emirate_unknown", "emirateCode", "Choose one of the emirates.");
        }

        if (await BankRefusalAsync(input.BankAccounts ?? [], cancellationToken) is { } bank)
        {
            return bank;
        }

        if (input.PaymentScheduleId is { } schedule && schedule != current?.PaymentScheduleId)
        {
            var offered = await reach.VisibleAsync<PaymentSchedule>(false, cancellationToken);
            if (!await offered.AnyAsync(candidate => candidate.Id == schedule && candidate.IsActive, cancellationToken))
            {
                return SupplierErrors.OnField("supplier.payment_schedule_unavailable", "paymentScheduleId", "This payment schedule cannot be chosen.");
            }
        }

        var currentId = current?.Id ?? 0;
        var heldTerms = await db.SupplierTerms.Where(link => link.SupplierId == currentId).Select(link => link.TermsId).ToListAsync(cancellationToken);
        var newTerms = (input.TermIds ?? []).Distinct().Where(id => !heldTerms.Contains(id)).ToList();
        if (newTerms.Count > 0)
        {
            var offered = await reach.VisibleAsync<TermsAndConditions>(false, cancellationToken);
            var found = await offered.CountAsync(
                terms => newTerms.Contains(terms.Id) && terms.IsActive && (terms.AppliesTo == TermsAudiences.Supplier || terms.AppliesTo == TermsAudiences.Both),
                cancellationToken);
            if (found != newTerms.Count)
            {
                return SupplierErrors.OnField("supplier.terms_unavailable", "termIds", "Some of these terms cannot be chosen for a supplier.");
            }
        }

        // What the supplier deals in is Procurement's: a choice that is new must exist and be offered (active); one it already has may stay.
        if (input.ManufacturerIds is { } manufacturers)
        {
            var held = await db.SupplierManufacturers.Where(link => link.SupplierId == currentId).Select(link => link.ManufacturerId).ToListAsync(cancellationToken);
            var added = manufacturers.Distinct().Where(id => !held.Contains(id)).ToList();
            if (added.Count > 0 && await db.Manufacturers.CountAsync(candidate => added.Contains(candidate.Id) && candidate.IsActive, cancellationToken) != added.Count)
            {
                return SupplierErrors.OnField("supplier.manufacturer_unavailable", "manufacturerIds", "Some of these manufacturers cannot be chosen.");
            }
        }

        // The groups a supplier deals in are main groups and sub groups: the third level is the list of the items themselves.
        if (input.ProductGroupIds is { } groups)
        {
            var held = await db.SupplierProductGroups.Where(link => link.SupplierId == currentId).Select(link => link.ProductGroupId).ToListAsync(cancellationToken);
            var added = groups.Distinct().Where(id => !held.Contains(id)).ToList();
            if (added.Count > 0
                && await db.ProductGroups.CountAsync(candidate => added.Contains(candidate.Id) && candidate.IsActive && candidate.Level != ProductGroupLevel.Product, cancellationToken) != added.Count)
            {
                return SupplierErrors.OnField("supplier.product_group_unavailable", "productGroupIds", "Some of these groups cannot be chosen. Choose main groups or sub groups.");
            }
        }

        if (input.ItemIds is { } items && await ItemRefusalAsync(items, currentId, cancellationToken) is { } itemRefusal)
        {
            return itemRefusal;
        }

        return await DocumentRefusalAsync(input, current, cancellationToken);
    }

    /// <summary>
    /// The items a supplier is named for are the items' own list of suppliers, written from the supplier's side, so changing them changes those items: it takes the right to change
    /// items, and an item that is new on the list must exist and be offered (switched on). One the supplier is already named for may stay, even if it has since been switched off.
    /// A list that is the one the supplier has asks for nothing, so a person who may not change items can still save the supplier.
    /// </summary>
    private async Task<Error?> ItemRefusalAsync(IReadOnlyList<long> items, long supplierId, CancellationToken cancellationToken)
    {
        var wanted = items.Distinct().ToList();
        var held = await HeldItemIdsAsync(supplierId, cancellationToken);
        var added = wanted.Where(itemId => !held.Contains(itemId)).ToList();
        var removed = held.Where(itemId => !wanted.Contains(itemId)).ToList();
        if (added.Count == 0 && removed.Count == 0)
        {
            return null;
        }

        if (!caller.Allows(PermissionCodes.Procurement.Basic.Items.Item.Edit))
        {
            return Error.Forbidden("auth.permission_denied", "You may not change which items a supplier is named for: it changes the items. Ask someone who may change items.");
        }

        return added.Count > 0 && await db.Items.CountAsync(candidate => added.Contains(candidate.Id) && candidate.IsActive, cancellationToken) != added.Count
            ? SupplierErrors.OnField("supplier.item_unavailable", "itemIds", "Some of these items cannot be chosen.")
            : null;
    }

    /// <summary>The items the supplier is named for that exist: the rows of an item that has been deleted stay while it is, so that bringing it back brings its suppliers back, and are not the supplier's to show or take away.</summary>
    private async Task<List<long>> HeldItemIdsAsync(long supplierId, CancellationToken cancellationToken)
    {
        var liveItems = db.Items;
        return await db.ItemSuppliers
            .Where(link => link.SupplierId == supplierId && liveItems.Any(item => item.Id == link.ItemId))
            .Select(link => link.ItemId)
            .ToListAsync(cancellationToken);
    }

    private async Task<bool> IsKnownEmirateAsync(string? code, CancellationToken cancellationToken) =>
        code is null || await db.Emirates.AnyAsync(candidate => candidate.Code == code, cancellationToken);

    private async Task<Error?> BankRefusalAsync(IReadOnlyList<SupplierBankAccountInput> accounts, CancellationToken cancellationToken)
    {
        if (SupplierBankAccount.DefaultAmong([.. accounts.Select(account => account.IsDefault)]) is null)
        {
            return SupplierErrors.OnField("supplier.bank_one_default", "bankAccounts", "Only one bank account can be the default.");
        }

        foreach (var account in accounts.Select(account => account.ToDetails(account.IsDefault)))
        {
            if (account.Iban is { } iban && !IbanFormat.IsValid(iban))
            {
                return SupplierErrors.OnField("supplier.iban_invalid", "bankAccounts", $"The IBAN of the account '{account.AccountName}' is not right. Check it against the bank's own letter.");
            }

            if (account.SwiftCode is { } swift && !SwiftFormat.IsValid(swift))
            {
                return SupplierErrors.OnField("supplier.swift_invalid", "bankAccounts", $"The SWIFT code of the account '{account.AccountName}' is not right: it is 8 or 11 letters and digits.");
            }

            if (!await IsKnownEmirateAsync(account.EmirateCode, cancellationToken))
            {
                return SupplierErrors.OnField("supplier.emirate_unknown", "bankAccounts", $"Choose one of the emirates for the account '{account.AccountName}'.");
            }
        }

        return null;
    }

    private async Task<Error?> DocumentRefusalAsync(SupplierInput input, Supplier? current, CancellationToken cancellationToken)
    {
        var currentId = current?.Id ?? 0;
        var held = await db.SupplierDocuments.AsNoTracking().Where(document => document.SupplierId == currentId).ToListAsync(cancellationToken);
        var wanted = input.Documents ?? [];

        var newTypes = wanted
            .Where(document => held.All(row => row.Id != document.Id || row.DocumentTypeId != document.DocumentTypeId))
            .Select(document => document.DocumentTypeId!.Value)
            .Distinct()
            .ToList();
        if (newTypes.Count > 0)
        {
            var offered = await reach.VisibleAsync<DocumentType>(false, cancellationToken);
            if (await offered.CountAsync(type => newTypes.Contains(type.Id) && type.IsActive, cancellationToken) != newTypes.Count)
            {
                return SupplierErrors.OnField("supplier.document_type_unavailable", "documents", "One of the document types cannot be chosen.");
            }
        }

        var fileIds = wanted.Select(document => document.FileId!.Value).ToList();
        if (fileIds.Count != fileIds.Distinct().Count())
        {
            return SupplierErrors.OnField("supplier.file_unavailable", "documents", "Each document needs a file of its own.");
        }

        if (!await MayUseAsync(fileIds, RecordFilePurposes.Document, current, cancellationToken))
        {
            return SupplierErrors.OnField("supplier.file_unavailable", "documents", "One of the files is no longer there. Attach it again.");
        }

        if (input.PictureFileId is { } picture && !await MayUseAsync([picture], RecordFilePurposes.Picture, current, cancellationToken))
        {
            return SupplierErrors.OnField("supplier.file_unavailable", "pictureFileId", "The picture is no longer there. Choose it again.");
        }

        return null;
    }

    /// <summary>A file may be named if it is already this supplier's, or was uploaded by this person and is nobody's yet.</summary>
    private async Task<bool> MayUseAsync(List<long> fileIds, string purpose, Supplier? current, CancellationToken cancellationToken)
    {
        if (fileIds.Count == 0)
        {
            return true;
        }

        var currentId = current?.Id;
        var user = currentUser.UserId;
        var usable = await db.SupplierFiles.CountAsync(
            file => fileIds.Contains(file.Id) && file.Purpose == purpose
                && ((currentId != null && file.SupplierId == currentId) || (file.SupplierId == null && file.CreatedBy == user)),
            cancellationToken);
        return usable == fileIds.Count;
    }

    /// <summary>Makes the supplier's rows what the form says. Does not save.</summary>
    public async Task<RelatedChange> ApplyAsync(Supplier supplier, SupplierInput input, CancellationToken cancellationToken)
    {
        var change = new RelatedChange([], [], []);
        await ApplyBankAccountsAsync(supplier, input.BankAccounts ?? [], change, cancellationToken);
        await ApplyContactsAsync(supplier, input.Contacts ?? [], change, cancellationToken);
        await ApplyTermsAsync(supplier, [.. (input.TermIds ?? []).Distinct()], change, cancellationToken);

        // What the supplier deals in is only touched when the form says it (see SupplierInput.ManufacturerIds).
        if (input.ManufacturerIds is { } manufacturers)
        {
            await ApplyManufacturersAsync(supplier, [.. manufacturers.Distinct()], change, cancellationToken);
        }

        if (input.ProductGroupIds is { } groups)
        {
            await ApplyProductGroupsAsync(supplier, [.. groups.Distinct()], change, cancellationToken);
        }

        if (input.ItemIds is { } items)
        {
            await ApplyItemsAsync(supplier, [.. items.Distinct()], change, cancellationToken);
        }

        await ApplyDocumentsAsync(supplier, input.Documents ?? [], change, cancellationToken);
        await ApplyPictureAsync(supplier, input.PictureFileId, change, cancellationToken);
        return change;
    }

    /// <summary>The log gets every account as it was and as it is, in full: it is where a changed account number is traced.</summary>
    private async Task ApplyBankAccountsAsync(Supplier supplier, IReadOnlyList<SupplierBankAccountInput> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = supplier.Id;
        var held = await db.SupplierBankAccounts.Where(account => account.SupplierId == id).OrderBy(account => account.SortOrder).ToListAsync(cancellationToken);
        var before = held.Select(account => account.Details()).ToList();
        var chosen = SupplierBankAccount.DefaultAmong([.. wanted.Select(account => account.IsDefault)]) ?? 0;
        var kept = new HashSet<long>();
        var after = new List<BankAccountDetails>();
        var changed = false;

        for (var position = 0; position < wanted.Count; position++)
        {
            var row = wanted[position];
            var details = row.ToDetails(position == chosen);
            var account = held.FirstOrDefault(candidate => candidate.Id == row.Id && !kept.Contains(candidate.Id));

            if (account is null)
            {
                db.SupplierBankAccounts.Add(SupplierBankAccount.Create(supplier, details, position));
                changed = true;
            }
            else
            {
                kept.Add(account.Id);
                if (account.Details() != details || account.SortOrder != position)
                {
                    account.Update(details, position);
                    changed = true;
                }
            }

            after.Add(details);
        }

        foreach (var removed in held.Where(account => !kept.Contains(account.Id)))
        {
            db.SupplierBankAccounts.Remove(removed);
            changed = true;
        }

        if (changed)
        {
            change.Add(BankAccountsPart, before, after);
        }
    }

    private async Task ApplyContactsAsync(Supplier supplier, IReadOnlyList<SupplierContactInput> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = supplier.Id;
        var held = await db.SupplierContacts.Where(contact => contact.SupplierId == id).OrderBy(contact => contact.SortOrder).ToListAsync(cancellationToken);
        var before = held.Select(Describe).ToList();
        var kept = new HashSet<long>();
        var after = new List<string>();
        var changed = false;

        for (var position = 0; position < wanted.Count; position++)
        {
            var row = wanted[position];
            var profile = new ContactProfile(row.Name ?? string.Empty, row.Number, row.Designation, row.Email);
            var contact = held.FirstOrDefault(candidate => candidate.Id == row.Id && !kept.Contains(candidate.Id));

            if (contact is null)
            {
                contact = SupplierContact.Create(supplier, profile, position);
                db.SupplierContacts.Add(contact);
                changed = true;
            }
            else
            {
                kept.Add(contact.Id);
                if (!contact.Says(profile) || contact.SortOrder != position)
                {
                    contact.Update(profile, position);
                    changed = true;
                }
            }

            after.Add(Describe(contact));
        }

        foreach (var removed in held.Where(contact => !kept.Contains(contact.Id)))
        {
            db.SupplierContacts.Remove(removed);
            changed = true;
        }

        if (changed)
        {
            change.Add("contacts", before, after);
        }

        static string Describe(SupplierContact contact) =>
            string.Join(", ", new[] { contact.Name, contact.Designation, contact.Number, contact.Email }.Where(part => !string.IsNullOrEmpty(part)));
    }

    private async Task ApplyTermsAsync(Supplier supplier, List<long> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = supplier.Id;
        var held = await db.SupplierTerms.Where(link => link.SupplierId == id).ToListAsync(cancellationToken);
        var removed = held.Where(link => !wanted.Contains(link.TermsId)).ToList();
        var added = wanted.Where(termsId => held.All(link => link.TermsId != termsId)).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return;
        }

        db.SupplierTerms.RemoveRange(removed);
        foreach (var termsId in added)
        {
            db.SupplierTerms.Add(SupplierTerm.Create(supplier, termsId));
        }

        var named = held.Select(link => link.TermsId).Concat(wanted).Distinct().ToList();
        var titles = await db.AcrossBranches<TermsAndConditions>(includeDeleted: true).AsNoTracking()
            .Where(terms => named.Contains(terms.Id))
            .ToDictionaryAsync(terms => terms.Id, terms => terms.Title, cancellationToken);
        change.Add("terms", held.Select(link => titles.GetValueOrDefault(link.TermsId)).ToList(), wanted.Select(termsId => titles.GetValueOrDefault(termsId)).ToList());
    }

    private async Task ApplyManufacturersAsync(Supplier supplier, List<long> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = supplier.Id;
        var held = await db.SupplierManufacturers.Where(link => link.SupplierId == id).ToListAsync(cancellationToken);
        var removed = held.Where(link => !wanted.Contains(link.ManufacturerId)).ToList();
        var added = wanted.Where(manufacturerId => held.All(link => link.ManufacturerId != manufacturerId)).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return;
        }

        db.SupplierManufacturers.RemoveRange(removed);
        foreach (var manufacturerId in added)
        {
            db.SupplierManufacturers.Add(SupplierManufacturer.Create(supplier, manufacturerId));
        }

        var named = held.Select(link => link.ManufacturerId).Concat(wanted).Distinct().ToList();
        var names = await db.ManufacturersIncludingDeleted().AsNoTracking()
            .Where(manufacturer => named.Contains(manufacturer.Id))
            .ToDictionaryAsync(manufacturer => manufacturer.Id, manufacturer => manufacturer.Name, cancellationToken);
        change.Add(
            "manufacturers",
            held.Select(link => names.GetValueOrDefault(link.ManufacturerId)).ToList(),
            held.Where(link => !removed.Contains(link)).Select(link => link.ManufacturerId).Concat(added).Select(manufacturerId => names.GetValueOrDefault(manufacturerId)).ToList());
    }

    private async Task ApplyProductGroupsAsync(Supplier supplier, List<long> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = supplier.Id;
        var held = await db.SupplierProductGroups.Where(link => link.SupplierId == id).ToListAsync(cancellationToken);
        var removed = held.Where(link => !wanted.Contains(link.ProductGroupId)).ToList();
        var added = wanted.Where(groupId => held.All(link => link.ProductGroupId != groupId)).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return;
        }

        db.SupplierProductGroups.RemoveRange(removed);
        foreach (var groupId in added)
        {
            db.SupplierProductGroups.Add(SupplierProductGroup.Create(supplier, groupId));
        }

        var named = held.Select(link => (long?)link.ProductGroupId).Concat(wanted.Select(groupId => (long?)groupId)).Distinct().ToList();
        var names = await db.ProductGroupLabelsAsync(named, cancellationToken);
        change.Add(
            "product groups",
            held.Select(link => names.GetValueOrDefault(link.ProductGroupId)).ToList(),
            held.Where(link => !removed.Contains(link)).Select(link => link.ProductGroupId).Concat(added).Select(groupId => names.GetValueOrDefault(groupId)).ToList());
    }

    /// <summary>
    /// Makes the items the supplier is named for what the form says. The rows are the items' own (the list of suppliers on an item's window), so each item whose list changes says so
    /// in its own log, by supplier IDs, and moves its version: an open window of that item is then out of date and its save is refused, instead of undoing this. The supplier's own
    /// log says it once, with the items as they were and as they are.
    /// </summary>
    private async Task ApplyItemsAsync(Supplier supplier, List<long> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = supplier.Id;
        var liveItems = db.Items;
        var held = await db.ItemSuppliers.Where(link => link.SupplierId == id && liveItems.Any(item => item.Id == link.ItemId)).ToListAsync(cancellationToken);
        var heldIds = held.Select(link => link.ItemId).ToList();
        var removed = held.Where(link => !wanted.Contains(link.ItemId)).ToList();
        var added = wanted.Where(itemId => !heldIds.Contains(itemId)).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return;
        }

        // The items whose own list changes, and the suppliers each had (the supplier's own ID as it was saved, which a rename in this same save has not yet changed).
        var touched = removed.Select(link => link.ItemId).Concat(added).Distinct().ToList();
        var items = await db.Items.Where(item => touched.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var links = await db.ItemSuppliers.AsNoTracking()
            .Where(link => touched.Contains(link.ItemId))
            .Select(link => new { link.ItemId, link.SupplierId })
            .ToListAsync(cancellationToken);
        var supplierIds = links.Select(link => link.SupplierId).Append(id).Distinct().ToList();
        var codes = await db.AcrossBranches<Supplier>(includeDeleted: true).AsNoTracking()
            .Where(candidate => supplierIds.Contains(candidate.Id))
            .ToDictionaryAsync(candidate => candidate.Id, candidate => candidate.Code, cancellationToken);
        var wasCode = codes.GetValueOrDefault(id, supplier.Code);

        db.ItemSuppliers.RemoveRange(removed);
        foreach (var itemId in added.Where(items.ContainsKey))
        {
            db.ItemSuppliers.Add(ItemSupplier.Create(items[itemId], id));
        }

        foreach (var (itemId, item) in items)
        {
            var others = links.Where(link => link.ItemId == itemId && link.SupplierId != id).Select(link => codes.GetValueOrDefault(link.SupplierId, "?")).ToList();
            var before = (heldIds.Contains(itemId) ? others.Append(wasCode) : others).Order(StringComparer.Ordinal).ToList();
            var after = (wanted.Contains(itemId) ? others.Append(supplier.Code) : others).Order(StringComparer.Ordinal).ToList();
            item.RecordRelatedChange(
                $"Updated the suppliers of Item '{item.Name}'",
                new Dictionary<string, object?> { ["suppliers"] = before },
                new Dictionary<string, object?> { ["suppliers"] = after });
        }

        var named = heldIds.Concat(wanted).Distinct().ToList();
        var itemCodes = await db.Items.AsNoTracking()
            .Where(item => named.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.Code, cancellationToken);
        change.Add(
            "items",
            heldIds.Select(itemId => itemCodes.GetValueOrDefault(itemId, "?")).Order(StringComparer.Ordinal).ToList(),
            wanted.Select(itemId => itemCodes.GetValueOrDefault(itemId, "?")).Order(StringComparer.Ordinal).ToList());
    }

    private async Task ApplyDocumentsAsync(Supplier supplier, IReadOnlyList<SupplierDocumentInput> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = supplier.Id;
        var held = await db.SupplierDocuments.Where(document => document.SupplierId == id).ToListAsync(cancellationToken);
        if (held.Count == 0 && wanted.Count == 0)
        {
            return;
        }

        var fileIds = held.Select(document => document.FileId).Concat(wanted.Select(document => document.FileId!.Value)).Distinct().ToList();
        var files = await db.SupplierFiles.Where(file => fileIds.Contains(file.Id)).ToDictionaryAsync(file => file.Id, cancellationToken);
        var before = held.Select(document => files[document.FileId].FileName).ToList();
        var kept = new HashSet<long>();
        var changed = false;

        foreach (var row in wanted)
        {
            var document = held.FirstOrDefault(candidate => candidate.Id == row.Id && !kept.Contains(candidate.Id));
            var file = files[row.FileId!.Value];
            file.AttachTo(supplier);

            if (document is null)
            {
                db.SupplierDocuments.Add(SupplierDocument.Create(supplier, row.DocumentTypeId!.Value, file.Id, row.ExpiryDate, row.Remarks));
                changed = true;
                continue;
            }

            kept.Add(document.Id);
            if (!document.Says(row.DocumentTypeId!.Value, file.Id, row.ExpiryDate, row.Remarks))
            {
                document.Update(row.DocumentTypeId.Value, file.Id, row.ExpiryDate, row.Remarks);
                changed = true;
            }
        }

        foreach (var removed in held.Where(document => !kept.Contains(document.Id)))
        {
            db.SupplierDocuments.Remove(removed);
            changed = true;
        }

        if (changed)
        {
            change.Add("documents", before, wanted.Select(document => files[document.FileId!.Value].FileName).ToList());
        }
    }

    private async Task ApplyPictureAsync(Supplier supplier, long? wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        if (wanted == supplier.PictureFileId)
        {
            return;
        }

        var ids = new[] { supplier.PictureFileId, wanted }.OfType<long>().ToList();
        var files = await db.SupplierFiles.Where(file => ids.Contains(file.Id)).ToDictionaryAsync(file => file.Id, cancellationToken);
        var before = supplier.PictureFileId is { } old ? files.GetValueOrDefault(old)?.FileName : null;

        if (wanted is { } picture)
        {
            files[picture].AttachTo(supplier);
        }

        supplier.SetPicture(wanted);
        change.Add("picture", before, wanted is { } now ? files[now].FileName : null);
    }
}
