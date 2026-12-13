using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>
/// Turns a customer's file (a PDF with text in it, an Excel workbook of either format) into the neutral form the readers work from. The libraries that open the formats live behind
/// this, in Infrastructure; the rules that read a layout do not know them. A file that is too large for what a person would send, that cannot be opened (damaged, protected by a
/// password), or that takes too long, is a failed result with a code a person can be told, never an exception.
/// </summary>
public interface ISourceDocumentLoader
{
    /// <param name="fileName">The name the file was uploaded under; some readers take what the RFQ is about from it.</param>
    /// <param name="contentType">What the bytes were found to be when they were uploaded (never what the browser said).</param>
    Task<Result<SourceDocument>> LoadAsync(string fileName, string contentType, byte[] content, CancellationToken cancellationToken);
}

/// <summary>What a loader answers when it cannot do what it was asked.</summary>
public static class SourceDocumentErrors
{
    public static Error Unreadable(string fileName) =>
        Error.Validation("rfq_import.unreadable_file", $"The file '{fileName}' could not be read. It may be damaged or protected by a password. Open it, save a copy, and try again, or enter the RFQ by hand.");

    public static Error TooLarge(string fileName) =>
        Error.Validation("rfq_import.file_too_large", $"The file '{fileName}' is larger than a request for quotation is expected to be (too many pages, sheets or rows). Enter the RFQ by hand, or send only the pages that list the items.");

    public static Error TakesTooLong(string fileName) =>
        Error.Validation("rfq_import.file_too_slow", $"Reading the file '{fileName}' took too long, so it was stopped. Try again, or enter the RFQ by hand.");

    public static Error NotSupported(string fileName) =>
        Error.Validation("rfq_import.unsupported_file", $"The file '{fileName}' is not a PDF or an Excel file that can be read.");
}
