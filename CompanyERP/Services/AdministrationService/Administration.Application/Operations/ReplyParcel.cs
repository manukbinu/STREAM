using System.Security.Cryptography;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>A file of a mail that has been judged and put into the private files folder, and is not a row yet.</summary>
internal sealed record KeptFile(string FileName, string ContentType, long SizeBytes, string Checksum, string StorageName, AnsweredSheet? Sheet);

/// <summary>What is kept of everything that came with a mail, and what is pointed out about the rest.</summary>
internal sealed record KeptFiles(IReadOnlyList<KeptFile> Files, IReadOnlyList<QuotationNote> Notes)
{
    public static readonly KeptFiles None = new([], []);
}

/// <summary>
/// What hangs on one mail (docs/adr/0066). A file is fetched when it is needed: an Excel file before it is known where the mail belongs, because it may be our own sheet; the others only once the mail is
/// kept. Each is judged by its bytes, like every document of a quotation. What is not kept is named, so that a person can look for it in the mailbox.
/// </summary>
internal sealed class ReplyParcel(MailboxMessage message, IMailboxGateway mailbox, SheetPrices prices, IPrivateFileStore store, bool last)
{
    /// <summary>The most files of one mail that are kept.</summary>
    public const int MostFiles = 20;

    private const string Larger = "larger than 10 MB";

    /// <summary>A file that was fetched: its bytes and what they are, or in a word why it is not kept.</summary>
    private sealed record Opened(byte[] Content, AcceptedFile? Accepted, AnsweredSheet? Sheet, string? WhyNot);

    private readonly Dictionary<string, Opened> opened = new(StringComparer.Ordinal);
    private readonly List<string> stored = [];

    /// <summary>Our own sheets among the Excel files.</summary>
    public async Task<Result<IReadOnlyList<AnsweredSheet>>> SheetsAsync(CancellationToken cancellationToken)
    {
        var sheets = new List<AnsweredSheet>();
        foreach (var file in message.Attachments.Where(ReplyFiles.IsWorkbook).Take(MostFiles))
        {
            var read = await OpenAsync(file, cancellationToken);
            if (read.IsFailure)
            {
                return read.Error;
            }

            opened[file.Id] = read.Value;
            if (read.Value.Sheet is { } sheet)
            {
                sheets.Add(sheet);
            }
        }

        return Result.Success<IReadOnlyList<AnsweredSheet>>(sheets);
    }

    /// <summary>Puts the files that are taken into the private files folder. If the mail is not kept after all, <see cref="DiscardAsync"/> takes them away again.</summary>
    public async Task<Result<KeptFiles>> KeepAsync(CancellationToken cancellationToken)
    {
        var files = new List<KeptFile>();
        var left = new List<string>();
        var pictures = new List<string>();

        // The documents first: if there are more files than are kept, it is not a logo that stays.
        foreach (var file in message.Attachments.OrderBy(ReplyFiles.IsPicture))
        {
            if (file.Kind != MailboxAttachmentKinds.File)
            {
                left.Add($"'{file.Name}' ({(file.Kind == MailboxAttachmentKinds.Mail ? "another mail" : "a link to a file that is kept elsewhere")})");
                continue;
            }

            if (file.IsInline && ReplyFiles.IsPicture(file))
            {
                pictures.Add($"'{file.Name}'");
                continue;
            }

            if (files.Count == MostFiles)
            {
                left.Add($"'{file.Name}' (at most {MostFiles} files are kept)");
                continue;
            }

            if (!opened.Remove(file.Id, out var known))
            {
                var read = await OpenAsync(file, cancellationToken);
                if (read.IsFailure)
                {
                    return read.Error;
                }

                known = read.Value;
            }

            if (known.Accepted is not { } accepted)
            {
                left.Add($"'{file.Name}' ({known.WhyNot})");
                continue;
            }

            var saved = await store.SaveAsync(known.Content, cancellationToken);
            if (saved.IsFailure)
            {
                throw new IOException("A file of a mail could not be kept.");
            }

            stored.Add(saved.Value);
            files.Add(new KeptFile(accepted.FileName, accepted.ContentType, known.Content.Length, Convert.ToHexStringLower(SHA256.HashData(known.Content)), saved.Value, known.Sheet));
        }

        var notes = new List<QuotationNote>();
        if (left.Count > 0)
        {
            notes.Add(new QuotationNote(QuotationNoteCodes.FileNotKept, $"Not kept here, and still in the mailbox: {EnquiryAnswerReader.Listed(left)}."));
        }

        if (pictures.Count > 0)
        {
            notes.Add(new QuotationNote(QuotationNoteCodes.PicturesInText, $"Pictures within the text are not kept: {EnquiryAnswerReader.Listed(pictures)}."));
        }

        return new KeptFiles(files, notes);
    }

    /// <summary>Takes the files away again that were kept: the mail was not.</summary>
    public async Task DiscardAsync()
    {
        foreach (var name in stored)
        {
            await store.DeleteAsync(name, CancellationToken.None);
        }

        stored.Clear();
    }

    /// <summary>Fetches a file and judges it. It fails only when the mailbox does not give it now and may another time; on the last try it is then a file that could not be read.</summary>
    private async Task<Result<Opened>> OpenAsync(MailboxAttachment file, CancellationToken cancellationToken)
    {
        var read = await mailbox.ReadAttachmentAsync(message.Id, file.Id, cancellationToken);
        if (read.IsFailure)
        {
            return read.Error.Code != MailErrorCodes.MessageGone && !last ? read.Error : new Opened([], null, null, file.Size > RecordFileLimits.MaxDocumentBytes ? Larger : "it could not be read");
        }

        var rules = RecordFileRules.SupplierQuotations;
        var content = read.Value;
        var judged = rules.Judge(RecordFilePurposes.Document, file.Name, content);
        if (judged.IsFailure)
        {
            return new Opened([], null, null, judged.Error.Code == rules.TooLarge.Code ? Larger : content.Length == 0 ? "it is empty" : "not a kind of file that is kept");
        }

        return new Opened(content, judged.Value, await prices.ReadAsync(judged.Value.FileName, judged.Value.ContentType, content, cancellationToken), null);
    }
}
