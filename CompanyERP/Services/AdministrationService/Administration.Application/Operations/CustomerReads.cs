using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal sealed class ListCustomersHandler(IAdministrationDb db, BranchReach reach) : IHandler<ListCustomersQuery, PagedResult<CustomerSummary>>
{
    public async Task<Result<PagedResult<CustomerSummary>>> HandleAsync(ListCustomersQuery query, CancellationToken cancellationToken)
    {
        var status = StatusFilters.Of(query.Status);
        var rows = (await reach.VisibleAsync<Customer>(status == StatusFilter.Deleted, cancellationToken)).AsNoTracking();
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

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            var contacts = db.CustomerContacts.Where(contact => !contact.IsDeleted);
            rows = rows.Where(row =>
                EF.Functions.Like(SqlText.Lower(row.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(row.Name), pattern, ListSupport.LikeEscape)
                || (row.TaxNumber != null && EF.Functions.Like(SqlText.Lower(row.TaxNumber), pattern, ListSupport.LikeEscape))
                || (row.Phone != null && EF.Functions.Like(SqlText.Lower(row.Phone), pattern, ListSupport.LikeEscape))
                || (row.Mobile != null && EF.Functions.Like(SqlText.Lower(row.Mobile), pattern, ListSupport.LikeEscape))
                || contacts.Any(contact => contact.CustomerId == row.Id && EF.Functions.Like(SqlText.Lower(contact.Name), pattern, ListSupport.LikeEscape)));
        }

        var descending = query.Page.SortDirection == SortDirection.Desc;
        var ordered = ListSupport.SortKey(query.Page.SortBy) switch
        {
            "name" => rows.OrderedBy(row => SqlText.Lower(row.Name), descending),
            "countrycode" => rows.OrderedBy(row => row.CountryCode ?? string.Empty, descending),
            "taxnumber" => rows.OrderedBy(row => row.TaxNumber ?? string.Empty, descending),
            "isactive" => rows.OrderedBy(row => row.IsActive, descending),
            _ => rows.OrderedBy(row => row.NormalizedCode, descending),
        };

        var page = await ListSupport.PageAsync(
            ordered.Select(row => new CustomerSummary(
                row.Id,
                row.Code,
                row.Name,
                row.CountryCode,
                row.Phone,
                row.Mobile,
                row.TaxNumber,
                row.PaymentScheduleId,
                null,
                row.BranchId,
                string.Empty,
                row.IsActive,
                row.IsDeleted,
                EF.Property<uint>(row, OperationsReads.VersionColumn))),
            query.Page,
            cancellationToken);

        var branches = await db.BranchNamesAsync(page.Items.Select(item => item.BranchId), cancellationToken);
        var schedules = await CustomerReads.ScheduleNamesAsync(db, page.Items.Select(item => item.PaymentScheduleId), cancellationToken);
        var items = page.Items
            .Select(item => item with
            {
                BranchName = branches.GetValueOrDefault(item.BranchId, string.Empty),
                PaymentSchedule = item.PaymentScheduleId is { } id ? schedules.GetValueOrDefault(id) : null,
            })
            .ToList();
        return PagedResult.Create(items, query.Page, page.TotalCount);
    }
}

internal sealed class GetCustomerHandler(IAdministrationDb db, BranchReach reach) : IHandler<GetCustomerQuery, CustomerDetail>
{
    public async Task<Result<CustomerDetail>> HandleAsync(GetCustomerQuery query, CancellationToken cancellationToken)
    {
        var customer = await (await reach.VisibleAsync<Customer>(query.IncludeDeleted, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == query.Id, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        var version = await (await reach.VisibleAsync<Customer>(query.IncludeDeleted, cancellationToken))
            .Where(candidate => candidate.Id == query.Id)
            .Select(candidate => EF.Property<uint>(candidate, OperationsReads.VersionColumn))
            .FirstAsync(cancellationToken);
        return await CustomerReads.DetailAsync(db, customer, version, cancellationToken);
    }
}

internal static class CustomerReads
{
    /// <summary>The names of these payment schedules, whichever branch added them: a customer shows the one it has.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> ScheduleNamesAsync(IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        return await db.AcrossBranches<PaymentSchedule>(includeDeleted: true).AsNoTracking()
            .Where(schedule => wanted.Contains(schedule.Id))
            .ToDictionaryAsync(schedule => schedule.Id, schedule => schedule.Name, cancellationToken);
    }

    public static async Task<CustomerDetail> DetailAsync(IAdministrationDb db, Customer customer, uint version, CancellationToken cancellationToken)
    {
        var id = customer.Id;

        var contacts = await db.CustomerContacts.AsNoTracking()
            .Where(contact => contact.CustomerId == id)
            .OrderBy(contact => contact.SortOrder).ThenBy(contact => contact.Id)
            .Select(contact => new CustomerContactDetail(contact.Id, contact.Name, contact.Number, contact.Designation, contact.Email))
            .ToListAsync(cancellationToken);

        var termIds = await db.CustomerTerms.AsNoTracking().Where(link => link.CustomerId == id).Select(link => link.TermsId).ToListAsync(cancellationToken);
        var terms = await db.AcrossBranches<TermsAndConditions>(includeDeleted: true).AsNoTracking()
            .Where(candidate => termIds.Contains(candidate.Id))
            .OrderBy(candidate => candidate.Title)
            .Select(candidate => new CustomerTermsDetail(candidate.Id, candidate.Title))
            .ToListAsync(cancellationToken);

        var documents = await db.CustomerDocuments.AsNoTracking()
            .Where(document => document.CustomerId == id)
            .OrderBy(document => document.Id)
            .ToListAsync(cancellationToken);
        var typeIds = documents.Select(document => document.DocumentTypeId).Distinct().ToList();
        var types = await db.AcrossBranches<DocumentType>(includeDeleted: true).AsNoTracking()
            .Where(type => typeIds.Contains(type.Id))
            .ToDictionaryAsync(type => type.Id, type => type.Name, cancellationToken);

        var fileIds = documents.Select(document => document.FileId).Concat(customer.PictureFileId is { } picture ? [picture] : []).Distinct().ToList();
        var files = await db.CustomerFiles.AsNoTracking()
            .Where(file => fileIds.Contains(file.Id))
            .ToDictionaryAsync(file => file.Id, file => new CustomerFileDetail(file.Id, file.FileName, file.ContentType, file.SizeBytes), cancellationToken);

        var branches = await db.BranchNamesAsync([customer.BranchId], cancellationToken);
        var schedules = await ScheduleNamesAsync(db, [customer.PaymentScheduleId], cancellationToken);

        return new CustomerDetail(
            customer.Id,
            customer.Code,
            customer.Name,
            customer.IsActive,
            customer.InactiveReason,
            customer.TaxNumber,
            customer.CountryCode,
            customer.EmirateCode,
            customer.PaymentScheduleId,
            customer.PaymentScheduleId is { } schedule ? schedules.GetValueOrDefault(schedule) : null,
            terms,
            customer.AccountNumber,
            customer.Phone,
            customer.Mobile,
            customer.Fax,
            customer.Email,
            customer.Website,
            customer.PoBox,
            customer.Address,
            customer.PictureFileId is { } pictureId ? files.GetValueOrDefault(pictureId) : null,
            contacts,
            [.. documents.Select(document => new CustomerDocumentDetail(
                document.Id,
                document.DocumentTypeId,
                types.GetValueOrDefault(document.DocumentTypeId, string.Empty),
                document.ExpiryDate,
                files[document.FileId],
                document.Remarks))],
            customer.BranchId,
            branches.GetValueOrDefault(customer.BranchId, string.Empty),
            customer.IsDeleted,
            customer.CreatedAt,
            customer.ModifiedAt,
            version);
    }
}

internal sealed class ListCustomersQueryValidator : AbstractValidator<ListCustomersQuery>
{
    public ListCustomersQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
