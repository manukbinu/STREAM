using System.IO.Compression;
using System.Text;
using CompanyERP.Administration.Domain.Media;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>
/// What kind of document a file is, judged by its bytes and never by what the browser called it: an image, a PDF, or a Word, Excel or
/// PowerPoint file. The old Office formats share one shape, so for those alone the extension says which it is. A new-format Office file that
/// carries macros is refused.
/// </summary>
public static class DocumentInspector
{
    private const int PdfTail = 1024;
    private const string WordType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private const string ExcelType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string PowerPointType = "application/vnd.openxmlformats-officedocument.presentationml.presentation";

    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] CompoundSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <returns>What to serve the file as, or null when it is not a kind that is accepted.</returns>
    public static string? ContentTypeOf(byte[] content, string fileName)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (ImageInspector.Inspect(content).Info is { } image)
        {
            return image.ContentType;
        }

        if (IsPdf(content))
        {
            return "application/pdf";
        }

        if (content.AsSpan().StartsWith(ZipSignature))
        {
            return OfficeType(content);
        }

        if (content.AsSpan().StartsWith(CompoundSignature))
        {
            return Path.GetExtension(fileName).ToLowerInvariant() switch
            {
                ".doc" => "application/msword",
                ".xls" => "application/vnd.ms-excel",
                ".ppt" => "application/vnd.ms-powerpoint",
                _ => null,
            };
        }

        return null;
    }

    private static bool IsPdf(byte[] content) =>
        content.AsSpan().StartsWith("%PDF-"u8)
        && content.AsSpan(Math.Max(0, content.Length - PdfTail)).IndexOf("%%EOF"u8) >= 0;

    private static string? OfficeType(byte[] content)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
            var names = archive.Entries.Select(entry => entry.FullName).ToHashSet(StringComparer.Ordinal);

            if (!names.Contains("[Content_Types].xml") || names.Any(name => name.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            return names.Contains("word/document.xml") ? WordType
                : names.Contains("xl/workbook.xml") ? ExcelType
                : names.Contains("ppt/presentation.xml") ? PowerPointType
                : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}

/// <summary>Makes the name a browser gave a file safe to keep and to offer back: no folders, no hidden characters, no more than the column takes.</summary>
public static class DocumentFileNames
{
    /// <summary>The longest name that is kept: what the column takes.</summary>
    public const int MaxLength = 150;

    private const int MaxExtension = 20;

    public static string Clean(string? name, string fallback)
    {
        var last = (name ?? string.Empty).Replace('\\', '/').Split('/')[^1];
        var kept = new StringBuilder(last.Length);

        foreach (var character in last)
        {
            // Control characters, and the invisible ones that reverse the reading order and can disguise an extension, are dropped.
            if (char.IsControl(character) || char.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.Format)
            {
                continue;
            }

            kept.Append("<>:\"|?*".Contains(character, StringComparison.Ordinal) ? '_' : character);
        }

        var clean = kept.ToString().Trim().Trim('.').Trim();
        if (clean.Length == 0)
        {
            return fallback;
        }

        if (clean.Length <= MaxLength)
        {
            return clean;
        }

        var extension = Path.GetExtension(clean);
        extension = extension.Length > MaxExtension ? string.Empty : extension;
        var length = MaxLength - extension.Length;
        length = char.IsHighSurrogate(clean[length - 1]) ? length - 1 : length;
        return clean[..length] + extension;
    }
}
