using CompanyERP.Administration.Domain.Media;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>A file of a record of Operations, ready to be sent.</summary>
public sealed record RecordFileContent(string FileName, string ContentType, Stream Content);

/// <summary>A file that passed the rules: what it is for, the name to offer it back under and what its bytes show it to be.</summary>
public sealed record AcceptedFile(string Purpose, string FileName, string ContentType);

public static class RecordFileLimits
{
    public const int MaxPictureBytes = 5 * 1024 * 1024;
    public const int MaxDocumentBytes = 10 * 1024 * 1024;
    public const int MaxPictureSide = 8192;
}

/// <summary>
/// The rules every file uploaded for a record of Operations passes, whichever kind of record it is for: what it is for, how large it may be
/// and what its bytes show it to be, never what the browser called it. Each kind of record answers with error codes of its own
/// (<c>customer_file.too_large</c>). A kind of record that keeps only certain documents (an RFQ keeps its customer's PDF and Excel sheets) says which.
/// </summary>
public sealed class RecordFileRules
{
    private readonly string prefix;
    private readonly bool picturesAllowed;
    private readonly bool archivesAllowed;
    private readonly IReadOnlySet<string>? documentTypes;

    private RecordFileRules(string prefix, string owners, bool picturesAllowed = true, IReadOnlySet<string>? documentTypes = null, bool archivesAllowed = false)
    {
        this.prefix = prefix;
        this.picturesAllowed = picturesAllowed;
        this.archivesAllowed = archivesAllowed;
        this.documentTypes = documentTypes;
        NotAllowed = Error.Forbidden("auth.permission_denied", $"You may not add files to {owners}.");
    }

    public static RecordFileRules Customers { get; } = new("customer_file", "customers");

    public static RecordFileRules Suppliers { get; } = new("supplier_file", "suppliers");

    /// <summary>What a customer sends an RFQ in: a PDF, or an Excel sheet in either format. There is no picture of an RFQ.</summary>
    public static RecordFileRules Rfqs { get; } = new(
        "rfq_file",
        "RFQs",
        picturesAllowed: false,
        documentTypes: new HashSet<string>(StringComparer.Ordinal)
        {
            "application/pdf",
            "application/vnd.ms-excel",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        });

    /// <summary>
    /// What a bid is answered with (docs/adr/0059): a PDF, a picture, a Word, Excel or PowerPoint file without macros, or a .zip of such files, judged by their bytes. No other record of Operations takes
    /// a .zip. They are not the customer's files, which are <see cref="Rfqs"/>.
    /// </summary>
    public static RecordFileRules RfqBidDocuments { get; } = new("rfq_bid_file", "the bid of an RFQ", picturesAllowed: false, archivesAllowed: true);

    /// <summary>
    /// What a supplier's quotation comes with (docs/adr/0067), whether by mail or put in by a person: a PDF, a picture, a Word, Excel or PowerPoint file without macros, or a .zip of such files, judged by
    /// their bytes like the documents of a bid.
    /// </summary>
    public static RecordFileRules SupplierQuotations { get; } = new("supplier_quotation_file", "supplier quotations", picturesAllowed: false, archivesAllowed: true);

    /// <summary>What comes with a proposal (docs/adr/0071): what the customer sends with an answer, and what a person puts in, such as the customer's order. Judged like the files of a quotation.</summary>
    public static RecordFileRules Proposals { get; } = new("proposal_file", "proposals", picturesAllowed: false, archivesAllowed: true);

    /// <summary>What a customer's list of product groups is sent in: an Excel sheet in either format. Nothing of it is kept; it is read, and what it says is saved.</summary>
    public static RecordFileRules ProductGroupLists { get; } = new(
        "product_group_import",
        "product groups",
        picturesAllowed: false,
        documentTypes: new HashSet<string>(StringComparer.Ordinal)
        {
            "application/vnd.ms-excel",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        });

    /// <summary>What a customer's approved vendor list is sent in: an Excel sheet in either format. Nothing of it is kept; it is read, and what it says is saved.</summary>
    public static RecordFileRules VendorLists { get; } = new(
        "supplier_import",
        "suppliers",
        picturesAllowed: false,
        documentTypes: new HashSet<string>(StringComparer.Ordinal)
        {
            "application/vnd.ms-excel",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        });

    public Error NotAllowed { get; }

    public Error NotFound => Error.NotFound($"{prefix}.not_found", "The file was not found.");

    public Error StorageUnavailable => Error.BusinessRule(
        $"{prefix}.storage_unavailable",
        "The file could not be saved on the server right now. Try again later, or ask an administrator to check where files are stored.");

    public Error Missing => Refused("missing", "Choose a file.");

    public Error Unreadable => Refused("unreadable", "The file did not arrive whole. Try again.");

    public Error TooLarge => Refused("too_large", "The file can be at most 10 MB.");

    /// <returns>What the file was found to be, or why it cannot be kept.</returns>
    public Result<AcceptedFile> Judge(string? purpose, string? fileName, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var wanted = purpose?.Trim().ToLowerInvariant();
        if (!picturesAllowed && string.IsNullOrEmpty(wanted))
        {
            // A kind of record that has no pictures needs no word to tell its files from them.
            wanted = RecordFilePurposes.Document;
        }

        if (wanted is not (RecordFilePurposes.Picture or RecordFilePurposes.Document) || (wanted == RecordFilePurposes.Picture && !picturesAllowed))
        {
            return Refused("unknown_purpose", picturesAllowed ? "Say whether the file is a picture or a document." : "Send the file as a document.");
        }

        var picture = wanted == RecordFilePurposes.Picture;
        if (content.Length == 0)
        {
            return Refused("empty", "The file is empty.");
        }

        if (content.Length > (picture ? RecordFileLimits.MaxPictureBytes : RecordFileLimits.MaxDocumentBytes))
        {
            return picture ? Refused("too_large", "The picture can be at most 5 MB.") : TooLarge;
        }

        var name = DocumentFileNames.Clean(fileName, picture ? "picture" : "document");
        var contentType = picture ? PictureTypeOf(content) : DocumentInspector.ContentTypeOf(content, name, archivesAllowed);
        if (!picture && contentType is not null && documentTypes is not null && !documentTypes.Contains(contentType))
        {
            contentType = null;
        }

        if (contentType is null)
        {
            return Refused(
                "unsupported_type",
                picture ? "Choose a PNG, JPG or WebP picture."
                : documentTypes is not null && documentTypes.Contains("application/pdf") ? "Attach a PDF or an Excel file (.pdf, .xls or .xlsx)."
                : documentTypes is not null ? "Attach an Excel file (.xls or .xlsx)."
                : archivesAllowed ? "Attach a PDF, an image, a Word, Excel or PowerPoint file without macros, or a .zip of such files."
                : "Attach a PDF, an image, or a Word, Excel or PowerPoint file without macros.");
        }

        return new AcceptedFile(wanted, name, contentType);
    }

    private static string? PictureTypeOf(byte[] content) =>
        ImageInspector.Inspect(content).Info is { } image && image.Width <= RecordFileLimits.MaxPictureSide && image.Height <= RecordFileLimits.MaxPictureSide
            ? image.ContentType
            : null;

    private Error Refused(string reason, string message) =>
        Error.Validation($"{prefix}.{reason}", message, new Dictionary<string, string[]> { ["file"] = [message] });
}
