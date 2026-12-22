namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>A certificate the supplier is asked to give with an item: its code, name and description. The company's remarks about it are never here (docs/adr/0065).</summary>
public sealed record EnquirySheetCertificate(string Code, string Name, string? Description);

/// <summary>One item the supplier is asked about, as the sheet shows it. It holds nothing about the customer.</summary>
/// <param name="Changed">On the sheet of a revision: what is asked differently from the version before, in words. Null for an item that is asked as before.</param>
public sealed record EnquirySheetLine(
    int Number,
    string? ItemCode,
    string Description,
    string? Specification,
    string? Manufacturer,
    string? PartNumber,
    decimal Quantity,
    string? Unit,
    DateOnly? NeededBy,
    IReadOnlyList<EnquirySheetCertificate>? Certificates = null,
    string? Changed = null);

/// <summary>
/// What a supplier receives as the sheet of an enquiry: the company's letterhead, our RFQ number, the supplier's own ID and name, the day to reply by, the items, and empty columns for the answer. Nothing in
/// it says who the customer is: not their name, not their RFQ number, not who sent it, not where it goes (docs/adr/0049).
/// </summary>
/// <param name="Revision">0 for the enquiry itself, else the number of the revision (docs/adr/0067): the sheet then says so, and marks what has changed.</param>
/// <param name="Changes">On the sheet of a revision: what is asked differently beside the items, and which items are no longer asked for.</param>
public sealed record EnquirySheet(
    string CompanyName,
    IReadOnlyList<string> CompanyLines,
    string RfqNumber,
    DateOnly Date,
    string SupplierCode,
    string SupplierName,
    DateOnly? ReplyBy,
    string? Currency,
    string? Incoterm,
    IReadOnlyList<EnquirySheetLine> Lines,
    int Revision = 0,
    IReadOnlyList<string>? Changes = null);

/// <summary>Makes the sheet of an enquiry as a file a supplier can open and fill in: an Excel workbook and a PDF, from the same content.</summary>
public interface IEnquirySheetWriter
{
    byte[] Xlsx(EnquirySheet sheet);

    byte[] Pdf(EnquirySheet sheet);
}
