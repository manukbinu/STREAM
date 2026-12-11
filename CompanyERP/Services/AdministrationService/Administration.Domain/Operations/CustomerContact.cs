using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>What a person types about a point of contact.</summary>
public sealed record ContactProfile(string Name, string? Number = null, string? Designation = null, string? Email = null);

/// <summary>A person to talk to at a customer. Changes are logged as changes of the customer.</summary>
[NotAudited]
public sealed class CustomerContact : CompanyEntity
{
    public const int MaxName = 200;
    public const int MaxNumber = 40;
    public const int MaxDesignation = 100;
    public const int MaxEmail = 254;

    private CustomerContact()
    {
    }

    public long CustomerId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Number { get; private set; }

    public string? Designation { get; private set; }

    public string? Email { get; private set; }

    public int SortOrder { get; private set; }

    public static CustomerContact Create(Customer customer, ContactProfile profile, int sortOrder)
    {
        var contact = new CustomerContact { CustomerId = customer.Id, CompanyId = customer.CompanyId };
        contact.Update(profile, sortOrder);
        return contact;
    }

    public void Update(ContactProfile profile, int sortOrder)
    {
        Name = OrgText.CleanRequired(profile.Name);
        Number = OrgText.Clean(profile.Number);
        Designation = OrgText.Clean(profile.Designation);
        Email = OrgText.Clean(profile.Email);
        SortOrder = sortOrder;
    }

    /// <summary>Whether saving this would change nothing but the order.</summary>
    public bool Says(ContactProfile profile) =>
        Name == OrgText.CleanRequired(profile.Name) && Number == OrgText.Clean(profile.Number)
        && Designation == OrgText.Clean(profile.Designation) && Email == OrgText.Clean(profile.Email);
}
