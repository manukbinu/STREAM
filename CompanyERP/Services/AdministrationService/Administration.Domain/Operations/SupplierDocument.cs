using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>A document kept with a supplier: its type, the file, when it expires and a remark. Changes are logged as changes of the supplier.</summary>
[NotAudited]
public sealed class SupplierDocument : CompanyEntity
{
    public const int MaxRemarks = 500;

    private SupplierDocument()
    {
    }

    public long SupplierId { get; private set; }

    public long DocumentTypeId { get; private set; }

    public DateOnly? ExpiryDate { get; private set; }

    public long FileId { get; private set; }

    public string? Remarks { get; private set; }

    public static SupplierDocument Create(Supplier supplier, long documentTypeId, long fileId, DateOnly? expiryDate, string? remarks)
    {
        var document = new SupplierDocument { SupplierId = supplier.Id, CompanyId = supplier.CompanyId };
        document.Update(documentTypeId, fileId, expiryDate, remarks);
        return document;
    }

    public void Update(long documentTypeId, long fileId, DateOnly? expiryDate, string? remarks)
    {
        DocumentTypeId = documentTypeId;
        FileId = fileId;
        ExpiryDate = expiryDate;
        Remarks = OrgText.Clean(remarks);
    }

    public bool Says(long documentTypeId, long fileId, DateOnly? expiryDate, string? remarks) =>
        DocumentTypeId == documentTypeId && FileId == fileId && ExpiryDate == expiryDate && Remarks == OrgText.Clean(remarks);
}
