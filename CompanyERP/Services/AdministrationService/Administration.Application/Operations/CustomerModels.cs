using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>A customer as a row of the list.</summary>
public sealed record CustomerSummary(
    long Id,
    string Code,
    string Name,
    string? CountryCode,
    string? Phone,
    string? Mobile,
    string? TaxNumber,
    long? PaymentScheduleId,
    string? PaymentSchedule,
    long BranchId,
    string BranchName,
    bool IsActive,
    bool IsDeleted,
    uint Version);

public sealed record CustomerContactDetail(long Id, string Name, string? Number, string? Designation, string? Email);

public sealed record CustomerTermsDetail(long Id, string Title, string Body);

public sealed record CustomerFileDetail(long Id, string FileName, string ContentType, long Size);

public sealed record CustomerDocumentDetail(long Id, long DocumentTypeId, string DocumentType, DateOnly? ExpiryDate, CustomerFileDetail File, string? Remarks);

/// <summary>A customer with everything that belongs to it.</summary>
public sealed record CustomerDetail(
    long Id,
    string Code,
    string Name,
    bool IsActive,
    string? InactiveReason,
    string? TaxNumber,
    string? CountryCode,
    string? EmirateCode,
    long? PaymentScheduleId,
    string? PaymentSchedule,
    IReadOnlyList<CustomerTermsDetail> Terms,
    string? AccountNumber,
    string? Phone,
    string? Mobile,
    string? Fax,
    string? Email,
    string? Website,
    string? PoBox,
    string? Address,
    CustomerFileDetail? Picture,
    IReadOnlyList<CustomerContactDetail> Contacts,
    IReadOnlyList<CustomerDocumentDetail> Documents,
    long BranchId,
    string BranchName,
    bool IsDeleted,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt,
    uint Version);

/// <summary>A row of the contacts table. An id is the row it changes; without one it is a new row.</summary>
public sealed record CustomerContactInput
{
    public long? Id { get; init; }

    public string? Name { get; init; }

    public string? Number { get; init; }

    public string? Designation { get; init; }

    public string? Email { get; init; }
}

/// <summary>A row of the documents table. The file is one uploaded to <c>customer-files</c>, or the one the row already has.</summary>
public sealed record CustomerDocumentInput
{
    public long? Id { get; init; }

    public long? DocumentTypeId { get; init; }

    public DateOnly? ExpiryDate { get; init; }

    public long? FileId { get; init; }

    public string? Remarks { get; init; }
}

/// <summary>What the form of a customer sends. The contacts, terms and documents are the whole lists: a row that is left out is removed.</summary>
public record CustomerInput
{
    public string? Code { get; init; }

    public string? Name { get; init; }

    public bool IsActive { get; init; } = true;

    public string? InactiveReason { get; init; }

    public string? TaxNumber { get; init; }

    public string? CountryCode { get; init; }

    public string? EmirateCode { get; init; }

    public long? PaymentScheduleId { get; init; }

    public IReadOnlyList<long>? TermIds { get; init; }

    public string? AccountNumber { get; init; }

    public string? Phone { get; init; }

    public string? Mobile { get; init; }

    public string? Fax { get; init; }

    public string? Email { get; init; }

    public string? Website { get; init; }

    public string? PoBox { get; init; }

    public string? Address { get; init; }

    public long? PictureFileId { get; init; }

    public IReadOnlyList<CustomerContactInput>? Contacts { get; init; }

    public IReadOnlyList<CustomerDocumentInput>? Documents { get; init; }
}

public sealed record UpdateCustomerInput : CustomerInput
{
    public uint? Version { get; init; }
}

public sealed record DeactivateCustomerInput
{
    public string? Reason { get; init; }
}

public sealed record ListCustomersQuery(PageRequest Page, string? Status, string? CountryCode) : IQuery<PagedResult<CustomerSummary>>;

public sealed record GetCustomerQuery(long Id, bool IncludeDeleted = false) : IQuery<CustomerDetail>;

public sealed record CreateCustomerCommand : CustomerInput, ICommand<CustomerDetail>
{
    public CreateCustomerCommand(CustomerInput input)
        : base(input)
    {
    }
}

public sealed record UpdateCustomerCommand : CustomerInput, ICommand<CustomerDetail>
{
    public UpdateCustomerCommand(long id, uint? version, CustomerInput input)
        : base(input)
    {
        Id = id;
        Version = version;
    }

    public long Id { get; }

    public uint? Version { get; }
}

public sealed record ActivateCustomerCommand(long Id) : IRequest<CustomerDetail>;

public sealed record DeactivateCustomerCommand(long Id, string? Reason) : IRequest<CustomerDetail>;

public sealed record DeleteCustomerCommand(long Id) : IRequest<Unit>;

public sealed record RestoreCustomerCommand(long Id) : IRequest<CustomerDetail>;

internal static class CustomerErrors
{
    public static readonly Error NotFound = Error.NotFound("customer.not_found", "The customer was not found.");

    public static Error CodeTaken() => CommonErrors.ConflictOnField("customer.code_taken", "code", "Another customer already has this ID.");

    public static Error OnField(string code, string field, string message) =>
        Error.Validation(code, message, new Dictionary<string, string[]> { [field] = [message] });

    public static CustomerProfile ToProfile(this CustomerInput input) => new(
        input.Code ?? string.Empty,
        input.Name ?? string.Empty,
        input.TaxNumber,
        input.CountryCode,
        input.EmirateCode,
        input.PaymentScheduleId,
        input.AccountNumber,
        input.Phone,
        input.Mobile,
        input.Fax,
        input.Email,
        input.Website,
        input.PoBox,
        input.Address);
}
