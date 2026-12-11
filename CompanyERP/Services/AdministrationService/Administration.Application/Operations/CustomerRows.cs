using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What changed among a customer's rows, in words for the log.</summary>
internal sealed record RelatedChange(List<string> Parts, Dictionary<string, object?> Before, Dictionary<string, object?> After)
{
    public void Add(string part, object? before, object? after)
    {
        Parts.Add(part);
        Before[part] = before;
        After[part] = after;
    }
}

/// <summary>
/// What a customer's form refers to and what belongs to it. A choice that is new on the customer must be one the person is offered; one the
/// customer already has may stay, even if it has since been switched off or belongs to a branch the person cannot see.
/// </summary>
internal sealed class CustomerRows(IAdministrationDb db, BranchReach reach, ICurrentUser currentUser)
{
    /// <summary>Why the form cannot be saved, or null.</summary>
    public async Task<Error?> RefusalAsync(CustomerInput input, Customer? current, CancellationToken cancellationToken)
    {
        if (OrgText.CleanCountryCode(input.CountryCode) == Customer.UnitedArabEmirates
            && OrgText.Clean(input.EmirateCode)?.ToUpperInvariant() is { } emirate
            && !await db.Emirates.AnyAsync(candidate => candidate.Code == emirate, cancellationToken))
        {
            return CustomerErrors.OnField("customer.emirate_unknown", "emirateCode", "Choose one of the emirates.");
        }

        if (input.PaymentScheduleId is { } schedule && schedule != current?.PaymentScheduleId)
        {
            var offered = await reach.VisibleAsync<PaymentSchedule>(false, cancellationToken);
            if (!await offered.AnyAsync(candidate => candidate.Id == schedule && candidate.IsActive, cancellationToken))
            {
                return CustomerErrors.OnField("customer.payment_schedule_unavailable", "paymentScheduleId", "This payment schedule cannot be chosen.");
            }
        }

        var currentId = current?.Id ?? 0;
        var heldTerms = await db.CustomerTerms.Where(link => link.CustomerId == currentId).Select(link => link.TermsId).ToListAsync(cancellationToken);
        var newTerms = (input.TermIds ?? []).Distinct().Where(id => !heldTerms.Contains(id)).ToList();
        if (newTerms.Count > 0)
        {
            var offered = await reach.VisibleAsync<TermsAndConditions>(false, cancellationToken);
            var found = await offered.CountAsync(
                terms => newTerms.Contains(terms.Id) && terms.IsActive && (terms.AppliesTo == TermsAudiences.Customer || terms.AppliesTo == TermsAudiences.Both),
                cancellationToken);
            if (found != newTerms.Count)
            {
                return CustomerErrors.OnField("customer.terms_unavailable", "termIds", "Some of these terms cannot be chosen for a customer.");
            }
        }

        return await DocumentRefusalAsync(input, current, cancellationToken);
    }

    private async Task<Error?> DocumentRefusalAsync(CustomerInput input, Customer? current, CancellationToken cancellationToken)
    {
        var currentId = current?.Id ?? 0;
        var held = await db.CustomerDocuments.AsNoTracking().Where(document => document.CustomerId == currentId).ToListAsync(cancellationToken);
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
                return CustomerErrors.OnField("customer.document_type_unavailable", "documents", "One of the document types cannot be chosen.");
            }
        }

        var fileIds = wanted.Select(document => document.FileId!.Value).ToList();
        if (fileIds.Count != fileIds.Distinct().Count())
        {
            return CustomerErrors.OnField("customer.file_unavailable", "documents", "Each document needs a file of its own.");
        }

        if (!await MayUseAsync(fileIds, CustomerFilePurposes.Document, current, cancellationToken))
        {
            return CustomerErrors.OnField("customer.file_unavailable", "documents", "One of the files is no longer there. Attach it again.");
        }

        if (input.PictureFileId is { } picture && !await MayUseAsync([picture], CustomerFilePurposes.Picture, current, cancellationToken))
        {
            return CustomerErrors.OnField("customer.file_unavailable", "pictureFileId", "The picture is no longer there. Choose it again.");
        }

        return null;
    }

    /// <summary>A file may be named if it is already this customer's, or was uploaded by this person and is nobody's yet.</summary>
    private async Task<bool> MayUseAsync(List<long> fileIds, string purpose, Customer? current, CancellationToken cancellationToken)
    {
        if (fileIds.Count == 0)
        {
            return true;
        }

        var currentId = current?.Id;
        var user = currentUser.UserId;
        var usable = await db.CustomerFiles.CountAsync(
            file => fileIds.Contains(file.Id) && file.Purpose == purpose
                && ((currentId != null && file.CustomerId == currentId) || (file.CustomerId == null && file.CreatedBy == user)),
            cancellationToken);
        return usable == fileIds.Count;
    }

    /// <summary>Makes the customer's rows what the form says. Does not save.</summary>
    public async Task<RelatedChange> ApplyAsync(Customer customer, CustomerInput input, CancellationToken cancellationToken)
    {
        var change = new RelatedChange([], [], []);
        await ApplyContactsAsync(customer, input.Contacts ?? [], change, cancellationToken);
        await ApplyTermsAsync(customer, [.. (input.TermIds ?? []).Distinct()], change, cancellationToken);
        await ApplyDocumentsAsync(customer, input.Documents ?? [], change, cancellationToken);
        await ApplyPictureAsync(customer, input.PictureFileId, change, cancellationToken);
        return change;
    }

    private async Task ApplyContactsAsync(Customer customer, IReadOnlyList<CustomerContactInput> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = customer.Id;
        var held = await db.CustomerContacts.Where(contact => contact.CustomerId == id).OrderBy(contact => contact.SortOrder).ToListAsync(cancellationToken);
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
                contact = CustomerContact.Create(customer, profile, position);
                db.CustomerContacts.Add(contact);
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
            db.CustomerContacts.Remove(removed);
            changed = true;
        }

        if (changed)
        {
            change.Add("contacts", before, after);
        }

        static string Describe(CustomerContact contact) =>
            string.Join(", ", new[] { contact.Name, contact.Designation, contact.Number, contact.Email }.Where(part => !string.IsNullOrEmpty(part)));
    }

    private async Task ApplyTermsAsync(Customer customer, List<long> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = customer.Id;
        var held = await db.CustomerTerms.Where(link => link.CustomerId == id).ToListAsync(cancellationToken);
        var removed = held.Where(link => !wanted.Contains(link.TermsId)).ToList();
        var added = wanted.Where(termsId => held.All(link => link.TermsId != termsId)).ToList();
        if (removed.Count == 0 && added.Count == 0)
        {
            return;
        }

        db.CustomerTerms.RemoveRange(removed);
        foreach (var termsId in added)
        {
            db.CustomerTerms.Add(CustomerTerm.Create(customer, termsId));
        }

        var named = held.Select(link => link.TermsId).Concat(wanted).Distinct().ToList();
        var titles = await db.AcrossBranches<TermsAndConditions>(includeDeleted: true).AsNoTracking()
            .Where(terms => named.Contains(terms.Id))
            .ToDictionaryAsync(terms => terms.Id, terms => terms.Title, cancellationToken);
        change.Add("terms", held.Select(link => titles.GetValueOrDefault(link.TermsId)).ToList(), wanted.Select(termsId => titles.GetValueOrDefault(termsId)).ToList());
    }

    private async Task ApplyDocumentsAsync(Customer customer, IReadOnlyList<CustomerDocumentInput> wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        var id = customer.Id;
        var held = await db.CustomerDocuments.Where(document => document.CustomerId == id).ToListAsync(cancellationToken);
        if (held.Count == 0 && wanted.Count == 0)
        {
            return;
        }

        var fileIds = held.Select(document => document.FileId).Concat(wanted.Select(document => document.FileId!.Value)).Distinct().ToList();
        var files = await db.CustomerFiles.Where(file => fileIds.Contains(file.Id)).ToDictionaryAsync(file => file.Id, cancellationToken);
        var before = held.Select(document => files[document.FileId].FileName).ToList();
        var kept = new HashSet<long>();
        var changed = false;

        foreach (var row in wanted)
        {
            var document = held.FirstOrDefault(candidate => candidate.Id == row.Id && !kept.Contains(candidate.Id));
            var file = files[row.FileId!.Value];
            file.AttachTo(customer);

            if (document is null)
            {
                db.CustomerDocuments.Add(CustomerDocument.Create(customer, row.DocumentTypeId!.Value, file.Id, row.ExpiryDate, row.Remarks));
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
            db.CustomerDocuments.Remove(removed);
            changed = true;
        }

        if (changed)
        {
            change.Add("documents", before, wanted.Select(document => files[document.FileId!.Value].FileName).ToList());
        }
    }

    private async Task ApplyPictureAsync(Customer customer, long? wanted, RelatedChange change, CancellationToken cancellationToken)
    {
        if (wanted == customer.PictureFileId)
        {
            return;
        }

        var ids = new[] { customer.PictureFileId, wanted }.OfType<long>().ToList();
        var files = await db.CustomerFiles.Where(file => ids.Contains(file.Id)).ToDictionaryAsync(file => file.Id, cancellationToken);
        var before = customer.PictureFileId is { } old ? files.GetValueOrDefault(old)?.FileName : null;

        if (wanted is { } picture)
        {
            files[picture].AttachTo(customer);
        }

        customer.SetPicture(wanted);
        change.Add("picture", before, wanted is { } now ? files[now].FileName : null);
    }
}
