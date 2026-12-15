using System.Buffers.Binary;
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

    /// <summary>What an archive is served as.</summary>
    public const string ArchiveContentType = "application/zip";

    /// <summary>The most files an accepted archive can hold (folders are not counted).</summary>
    public const int MaxArchiveFiles = 200;

    /// <summary>The most an accepted archive can hold once unpacked, counted as it is read: what an archive says about its own size is not believed.</summary>
    public const long MaxArchiveBytes = 100L * 1024 * 1024;

    /// <summary>The most one file of an archive can be once unpacked.</summary>
    public const long MaxArchiveFileBytes = 50L * 1024 * 1024;

    /// <summary>The most entries, files and folders together, an accepted archive can list.</summary>
    public const int MaxArchiveEntries = 2 * MaxArchiveFiles;

    /// <summary>
    /// The most entries an archive may say it has before its list is read into memory at all (an Office file is an archive too, and is not held to <see cref="MaxArchiveEntries"/>). Each entry costs memory to
    /// read, and what an archive lists is told by the record at its end, which is read first.
    /// </summary>
    public const int MaxListedEntries = 10_000;

    /// <summary>The most one of the files macOS adds to an archive it makes can be: they carry a few attributes, never a document.</summary>
    public const int MaxMacMetadataBytes = 1024 * 1024;

    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] CompoundSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly byte[] AppleDoubleSignature = [0x00, 0x05, 0x16, 0x07];
    private static readonly byte[] DsStoreSignature = [0x00, 0x00, 0x00, 0x01, (byte)'B', (byte)'u', (byte)'d', (byte)'1'];

    /// <param name="allowArchives">
    /// Whether a .zip is a kind that is accepted, when every file in it is itself one of the kinds accepted here (no folder tricks, no encrypted file, no archive within it, within
    /// <see cref="MaxArchiveFiles"/> and <see cref="MaxArchiveBytes"/>). Off unless a kind of record asks for it.
    /// </param>
    /// <returns>What to serve the file as, or null when it is not a kind that is accepted.</returns>
    public static string? ContentTypeOf(byte[] content, string fileName, bool allowArchives = false)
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
            if (allowArchives && ListedEntries(content) is not <= MaxListedEntries)
            {
                return null;
            }

            return OfficeType(content) ?? (allowArchives ? ArchiveType(content) : null);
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

    /// <summary>The extension a kind of file is named by (<c>.pdf</c>), or nothing for a kind that has none here.</summary>
    public static string ExtensionOf(string contentType) => contentType switch
    {
        "application/pdf" => ".pdf",
        "image/png" => ".png",
        "image/jpeg" => ".jpg",
        "image/webp" => ".webp",
        WordType => ".docx",
        ExcelType => ".xlsx",
        PowerPointType => ".pptx",
        "application/msword" => ".doc",
        "application/vnd.ms-excel" => ".xls",
        "application/vnd.ms-powerpoint" => ".ppt",
        ArchiveContentType => ".zip",
        _ => string.Empty,
    };

    /// <summary>Whether an extension is one a kind of file may carry: what is a PDF by its bytes is not called <c>.hta</c>.</summary>
    public static bool Suits(string contentType, string extension) =>
        string.Equals(extension, ExtensionOf(contentType), StringComparison.OrdinalIgnoreCase)
        || (contentType == "image/jpeg" && string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase));

    private static bool IsPdf(byte[] content) =>
        content.AsSpan().StartsWith("%PDF-"u8)
        && content.AsSpan(Math.Max(0, content.Length - PdfTail)).IndexOf("%%EOF"u8) >= 0;

    /// <summary>
    /// A .zip that is not an Office file is accepted when it holds at least one file and every file in it is a kind accepted by <see cref="ContentTypeOf"/> (an archive within an archive is not).
    /// Every name is judged, a folder's too, and a folder holds nothing: an entry named like one that carries bytes is a file in disguise (a tool that keeps a trailing backslash as part of a name unpacks
    /// <c>x.exe\</c> as a file). What macOS adds to an archive it makes (<c>__MACOSX/._name</c>, <c>.DS_Store</c>) is let through only when it is small and is what it says it is. Nothing is unpacked to disk.
    /// </summary>
    private static string? ArchiveType(byte[] content)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
            if (archive.Entries.Count > MaxArchiveEntries)
            {
                return null;
            }

            // An Office package has this part. Had it been acceptable, it would not have got here: it is one that was refused (a macro), and is not an archive of its own.
            if (archive.Entries.Any(entry => string.Equals(entry.FullName, "[Content_Types].xml", StringComparison.Ordinal)))
            {
                return null;
            }

            var files = 0;
            var accepted = 0;
            var budget = MaxArchiveBytes;
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName;
                if (!IsPlainPath(name))
                {
                    return null;
                }

                if (name.EndsWith('/') || name.EndsWith('\\'))
                {
                    if (entry.Length != 0)
                    {
                        return null;
                    }

                    continue;
                }

                files++;
                if (files > MaxArchiveFiles || entry.IsEncrypted)
                {
                    return null;
                }

                var metadata = IsMacMetadataName(name);
                var bytes = ReadBounded(entry, Math.Min(metadata ? MaxMacMetadataBytes : MaxArchiveFileBytes, budget));
                if (bytes is null)
                {
                    return null;
                }

                budget -= bytes.Length;
                if (metadata)
                {
                    if (!IsGenuineMacMetadata(name, bytes))
                    {
                        return null;
                    }

                    continue;
                }

                if (ContentTypeOf(bytes, entry.Name) is null)
                {
                    return null;
                }

                accepted++;
            }

            return accepted > 0 ? ArchiveContentType : null;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// How many entries an archive says it has, read from the record at its end without opening it: the last one in the final 64 kB, the one <see cref="ZipArchive"/> goes by. Null when there is none,
    /// and <see cref="ushort.MaxValue"/> when the archive says it has more than a record can count.
    /// </summary>
    private static int? ListedEntries(byte[] content)
    {
        const int EndRecord = 22;
        var lowest = Math.Max(0, content.Length - EndRecord - ushort.MaxValue);
        for (var at = content.Length - EndRecord; at >= lowest; at--)
        {
            if (content[at] == 0x50 && content[at + 1] == 0x4B && content[at + 2] == 0x05 && content[at + 3] == 0x06)
            {
                return BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan(at + 10, 2));
            }
        }

        return null;
    }

    /// <summary>A file in an archive is named by a plain relative path: no drive, no root, no way out of the folder it would be unpacked into.</summary>
    private static bool IsPlainPath(string name) =>
        name.Length > 0
        && name[0] is not ('/' or '\\')
        && !name.Contains(':', StringComparison.Ordinal)
        && !name.Any(char.IsControl)
        && !name.Split('/', '\\').Contains("..", StringComparer.Ordinal);

    /// <summary>
    /// The bytes of an archived file as they really unpack, or null when they are not the size the archive says or come to more than <paramref name="limit"/>. The size an archive says only sizes the buffer:
    /// a file that unpacks to more, or to less, is refused, so that nothing is ever held that was not counted.
    /// </summary>
    private static byte[]? ReadBounded(ZipArchiveEntry entry, long limit)
    {
        var declared = entry.Length;
        if (declared < 0 || declared > limit)
        {
            return null;
        }

        var bytes = new byte[declared];
        using var stream = entry.Open();
        var filled = 0;
        while (filled < bytes.Length)
        {
            var read = stream.Read(bytes, filled, bytes.Length - filled);
            if (read == 0)
            {
                return null;
            }

            filled += read;
        }

        return stream.ReadByte() == -1 ? bytes : null;
    }

    /// <summary>The two files macOS puts in an archive of its own accord: the resource fork of a file (<c>__MACOSX/._name</c>) and the folder's <c>.DS_Store</c>.</summary>
    private static bool IsMacMetadataName(string fullName) =>
        (fullName.Replace('\\', '/').StartsWith("__MACOSX/", StringComparison.Ordinal) && FileOf(fullName).StartsWith("._", StringComparison.Ordinal))
        || FileOf(fullName) == ".DS_Store";

    /// <summary>Whether what is under one of those names is really that: an AppleDouble file whose parts lie within it, or a <c>.DS_Store</c> with its header.</summary>
    private static bool IsGenuineMacMetadata(string fullName, byte[] content) =>
        FileOf(fullName) == ".DS_Store" ? content.AsSpan().StartsWith(DsStoreSignature) : IsAppleDouble(content);

    private static string FileOf(string fullName)
    {
        var name = fullName.Replace('\\', '/');
        return name[(name.LastIndexOf('/') + 1)..];
    }

    /// <summary>
    /// An AppleDouble file is a header (its magic, a version, a filler and the number of its parts) and one descriptor for each part: what it is, where it starts and how long it is, all within the file. What
    /// does not have that shape is not one, whatever it starts with.
    /// </summary>
    private static bool IsAppleDouble(byte[] content)
    {
        const int Header = 26;
        const int Descriptor = 12;
        const int MostParts = 32;
        if (content.Length < Header || !content.AsSpan().StartsWith(AppleDoubleSignature))
        {
            return false;
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(content.AsSpan(4, 4)) is not (0x00010000 or 0x00020000))
        {
            return false;
        }

        var parts = BinaryPrimitives.ReadUInt16BigEndian(content.AsSpan(24, 2));
        if (parts > MostParts || Header + (Descriptor * parts) > content.Length)
        {
            return false;
        }

        for (var part = 0; part < parts; part++)
        {
            var at = Header + (Descriptor * part);
            var start = BinaryPrimitives.ReadUInt32BigEndian(content.AsSpan(at + 4, 4));
            var length = BinaryPrimitives.ReadUInt32BigEndian(content.AsSpan(at + 8, 4));
            if ((long)start + length > content.Length)
            {
                return false;
            }
        }

        return true;
    }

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

    /// <summary>
    /// The name, with the extension its kind of file goes by when the one it has does not suit it: a file whose bytes are a PDF is offered back as <c>.pdf</c>, whatever it was uploaded as. A kind with no
    /// extension here keeps its name.
    /// </summary>
    public static string WithExtensionOf(string name, string contentType, string fallback)
    {
        var wanted = DocumentInspector.ExtensionOf(contentType);
        var extension = Path.GetExtension(name);
        if (wanted.Length == 0 || DocumentInspector.Suits(contentType, extension))
        {
            return name;
        }

        return Clean(string.Concat(name.AsSpan(0, name.Length - extension.Length), wanted), $"{fallback}{wanted}");
    }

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
