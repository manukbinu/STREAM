using CompanyERP.Administration.Domain.Operations;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Procurement;

/// <summary>
/// How a manufacturer is named wherever a name alone would not tell two apart (docs/adr/0063). A manufacturer is a supplier of the company's Manufacturer category
/// (<see cref="SupplierCategory.ManufacturerCode"/>), so it has an ID, the supplier ID; every other supplier is shown by its ID alone.
/// </summary>
public static class ManufacturerLabel
{
    /// <summary>"29010420 · COMEM S.p.A.", or just the name when there is no ID: the one form a manufacturer is named in wherever the name alone would not tell two apart.</summary>
    public static string Of(string? code, string name) => string.IsNullOrEmpty(code) ? name : $"{code} · {name}";
}

/// <summary>
/// Another name for a manufacturer: the other names a document calls it by ("COMEM S.p.A.", "Expo Technologies United Kingdom"), rows of their own that name it, so that a customer's RFQ finds the
/// manufacturer however it writes it. <see cref="ManufacturerId"/> is the id of the manufacturer's supplier. Changes are logged as changes of the supplier.
/// </summary>
[NotAudited]
public sealed class ManufacturerAlias : CompanyEntity
{
    private ManufacturerAlias()
    {
    }

    /// <summary>The supplier (of the Manufacturer category) this is another name of.</summary>
    public long ManufacturerId { get; private set; }

    public string Alias { get; private set; } = string.Empty;

    public string NormalizedAlias { get; private set; } = string.Empty;

    public static ManufacturerAlias Create(Supplier manufacturer, string alias) => new()
    {
        ManufacturerId = manufacturer.Id,
        CompanyId = manufacturer.CompanyId,
        Alias = ProcurementText.TidyRequired(alias),
        NormalizedAlias = ProcurementText.Normalize(alias),
    };
}
