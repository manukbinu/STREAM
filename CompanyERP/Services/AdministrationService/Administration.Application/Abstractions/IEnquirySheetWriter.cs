namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>One item the supplier is asked about, as the sheet shows it. It holds nothing about the customer.</summary>
public sealed record EnquirySheetLine(
    int Number,
    string? ItemCode,
    string Description,
    string? Specification,
    string? Manufacturer,
    string? PartNumber,
    decimal Quantity,
    string? Unit,
    DateOnly? NeededBy);

/// <summary>
/// What a supplier receives as the sheet of an enquiry: the company's letterhead, our RFQ number, the supplier's ID, the day to reply by, the items, and empty columns for the answer. Nothing in
/// it says who the customer is: not their name, not their RFQ number, not who sent it, not where it goes (docs/adr/0049).
/// </summary>
public sealed record EnquirySheet(
    string CompanyName,
    IReadOnlyList<string> CompanyLines,
    string RfqNumber,
    DateOnly Date,
    string SupplierCode,
    DateOnly? ReplyBy,
    string? Currency,
    string? Incoterm,
    IReadOnlyList<EnquirySheetLine> Lines);

/// <summary>Makes the sheet of an enquiry as a file a supplier can open and fill in: an Excel workbook and a PDF, from the same content.</summary>
public interface IEnquirySheetWriter
{
    byte[] Xlsx(EnquirySheet sheet);

    byte[] Pdf(EnquirySheet sheet);
}
