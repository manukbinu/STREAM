using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// What a supplier's form refers to and what belongs to it. A choice that is new on the supplier must be one the person is offered; one the
/// supplier already has may stay, even if it has since been switched off or belongs to a branch the person cannot see.
/// </summary>
internal sealed class SupplierRows(IAdministrationDb db, BranchReach reach, ICurrentUser currentUser)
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

        if (input.ItemCategoryIds is { } categories)
        {
            var held = await db.SupplierItemCategories.Where(link => link.SupplierId == currentId).Select(link => link.ItemCategoryId).ToListAsync(cancellationToken);
            var added = categories.Distinct().Where(id => !held.Contains(id)).ToList();
            if (added.Count > 0 && await db.ItemCategories.CountAsync(candidate => added.Contains(candidate.Id) && candidate.IsActive, cancellationToken) != added.Count)
            {
                return SupplierErrors.OnField("supplier.item_category_unavailable", "itemCategoryIds", "Some of these item categories cannot be chosen.");
            }
        }

        return await DocumentRefusalAsync(input, current, cancellationToken);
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

        if (input.ItemCategoryIds is { } categories)
        {
            await ApplyItemCategoriesAsync(supplier, [.. categories.Distinct()], change, cancellationToken);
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

    private async Task ApplyItemCategoriesAsync(Supplier supplier, List<long> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = supplier.Id;
        var held = await db.SupplierItemCategories.Where(link => link.SupplierId == id).ToListAsync(cancellationToken);
        var removed = held.Where(link => !wanted.Contains(link.ItemCategoryId)).ToList();
        var added = wanted.Where(categoryId => held.All(link => link.ItemCategoryId != categoryId)).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return;
        }

        db.SupplierItemCategories.RemoveRange(removed);
        foreach (var categoryId in added)
        {
            db.SupplierItemCategories.Add(SupplierItemCategory.Create(supplier, categoryId));
        }

        var named = held.Select(link => link.ItemCategoryId).Concat(wanted).Distinct().ToList();
        var names = await db.ItemCategoriesIncludingDeleted().AsNoTracking()
            .Where(category => named.Contains(category.Id))
            .ToDictionaryAsync(category => category.Id, category => category.Name, cancellationToken);
        change.Add(
            "item categories",
            held.Select(link => names.GetValueOrDefault(link.ItemCategoryId)).ToList(),
            held.Where(link => !removed.Contains(link)).Select(link => link.ItemCategoryId).Concat(added).Select(categoryId => names.GetValueOrDefault(categoryId)).ToList());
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
