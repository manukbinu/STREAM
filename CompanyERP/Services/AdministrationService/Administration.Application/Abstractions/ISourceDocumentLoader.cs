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
    /// <summary>Loads a customer's RFQ file, inside the limits of an RFQ (<see cref="SourceLimits.Rfq"/>).</summary>
    /// <param name="fileName">The name the file was uploaded under; some readers take what the RFQ is about from it.</param>
    /// <param name="contentType">What the bytes were found to be when they were uploaded (never what the browser said).</param>
    Task<Result<SourceDocument>> LoadAsync(string fileName, string contentType, byte[] content, CancellationToken cancellationToken) =>
        LoadAsync(fileName, contentType, content, SourceLimits.Rfq, cancellationToken);

    /// <summary>Loads a file inside the limits given: a list of vendors is far longer than an RFQ.</summary>
    Task<Result<SourceDocument>> LoadAsync(string fileName, string contentType, byte[] content, SourceLimits limits, CancellationToken cancellationToken);
}

/// <summary>
/// How much of a workbook may be read: its rows and columns on a sheet, all its cells, and how long reading may take. A file past the first three is refused as too large and one that takes
/// longer is stopped, so that a customer's file, which is somebody else's, cannot hold a request. Columns beyond <paramref name="MaxColumns"/> are not read.
/// </summary>
public sealed record SourceLimits(int MaxRows, int MaxColumns, long MaxCells, TimeSpan TimeLimit)
{
    /// <summary>A customer's RFQ: a few hundred lines at most.</summary>
    public static SourceLimits Rfq { get; } = new(5_000, 80, 400_000, TimeSpan.FromSeconds(30));

    /// <summary>A customer's list of what it approves (vendors, manufacturers, products): tens of thousands of rows of a few columns.</summary>
    public static SourceLimits MasterList { get; } = new(60_000, 20, 1_200_000, TimeSpan.FromSeconds(60));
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
