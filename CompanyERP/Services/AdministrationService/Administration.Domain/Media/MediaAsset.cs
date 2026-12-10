using System.Diagnostics.CodeAnalysis;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Media;

/// <summary>What an uploaded image is for, how large its file and its pixels may be.</summary>
/// <param name="Code">The word the client sends.</param>
/// <param name="Name">What it is called in a sentence ("login logo").</param>
/// <param name="MaxBytes">The most the file may weigh.</param>
/// <param name="MaxSide">The most pixels either side may have. A small header can announce a picture that takes gigabytes to show (a "decompression bomb"), so the size is judged from the header, before anything shows it.</param>
public sealed record MediaPurpose(string Code, string Name, long MaxBytes, int MaxSide);

/// <summary>The uses an uploaded image can have. A code that is not here is refused.</summary>
public static class MediaPurposes
{
    public const string LoginLogo = "login-logo";

    public const string LoginBackground = "login-background";

    /// <summary>5 MiB and 2048 pixels a side: the logo above the sign-in form, which the page shows only a few lines tall.</summary>
    public static MediaPurpose Logo { get; } = new(LoginLogo, "login logo", 5 * 1024 * 1024, 2048);

    /// <summary>5 MiB and 4096 pixels a side: the picture behind the sign-in form.</summary>
    public static MediaPurpose Background { get; } = new(LoginBackground, "login background", 5 * 1024 * 1024, 4096);

    public static IReadOnlyList<MediaPurpose> All { get; } = [Logo, Background];

    public static bool TryGet(string? code, [NotNullWhen(true)] out MediaPurpose? purpose)
    {
        purpose = All.FirstOrDefault(candidate => string.Equals(candidate.Code, code, StringComparison.Ordinal));
        return purpose is not null;
    }
}

/// <summary>The name an uploaded file is shown under.</summary>
public static class MediaFileNames
{
    public const int MaxLength = 100;

    public const string Fallback = "image";

    private const char Replacement = '_';

    /// <summary>
    /// What the person's file name is kept as: for display only (the file is stored under a random name and served under none). Any folder the browser or a hostile client put in
    /// front of it is dropped, control characters go, and the characters that mean something in a path, a command or a page are replaced; what is left is cut to
    /// <see cref="MaxLength"/>, and a name with nothing left is <see cref="Fallback"/>.
    /// </summary>
    public static string Sanitize(string? name)
    {
        var text = name ?? string.Empty;
        var lastSeparator = text.LastIndexOfAny(['/', '\\']);
        if (lastSeparator >= 0)
        {
            text = text[(lastSeparator + 1)..];
        }

        var cleaned = new string(text.Where(character => !char.IsControl(character)).Select(character => character is '<' or '>' or ':' or '"' or '|' or '?' or '*' ? Replacement : character).ToArray()).Trim().Trim('.');

        if (cleaned.Length > MaxLength)
        {
            cleaned = cleaned[..MaxLength].TrimEnd();

            // Never cut a character in two: a lone half of a surrogate pair is not text.
            if (cleaned.Length > 0 && char.IsHighSurrogate(cleaned[^1]))
            {
                cleaned = cleaned[..^1];
            }
        }

        return cleaned.Length == 0 ? Fallback : cleaned;
    }
}

/// <summary>
/// One uploaded image: what it is, what it is for, and where its file is kept. The file lives outside the database, under a random name in the configured folder; the row says
/// which. A replaced or removed image has its file deleted and its row deleted the way every row is (kept, flagged), so what was shown when is never lost.
/// <para>
/// The platform does not audit it row by row: an upload is written by the handler as one <c>ModifySettings</c> entry that says what was replaced by what.
/// </para>
/// </summary>
[NotAudited]
public sealed class MediaAsset : AuditableEntity, IHasAuditLabel
{
    private MediaAsset()
    {
    }

    /// <summary>See <see cref="MediaPurposes"/>.</summary>
    public string Purpose { get; private set; } = string.Empty;

    /// <summary>The name the file had when it was uploaded, tidied (<see cref="MediaFileNames.Sanitize"/>). For showing, never for finding the file.</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>What the content is, decided by reading it (never by what the client said): <c>image/png</c>, <c>image/jpeg</c> or <c>image/webp</c>. It is what the file is served as.</summary>
    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    /// <summary>SHA-256 of the stored bytes, as 64 lower-case hexadecimal digits. The stored bytes are the uploaded bytes: nothing is re-encoded.</summary>
    public string Checksum { get; private set; } = string.Empty;

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>
    /// Where the file is, relative to the configured media folder: the random name it was stored under, and nothing else (no folder, never a name from the client), so it
    /// cannot point anywhere but into that folder. Unique.
    /// </summary>
    public string StoragePath { get; private set; } = string.Empty;

    public string AuditLabel => FileName;

    public static MediaAsset Create(
        string purpose,
        string fileName,
        string contentType,
        long sizeBytes,
        string checksum,
        int width,
        int height,
        string storagePath) => new()
    {
        Purpose = purpose,
        FileName = MediaFileNames.Sanitize(fileName),
        ContentType = contentType,
        SizeBytes = sizeBytes,
        Checksum = checksum,
        Width = width,
        Height = height,
        StoragePath = storagePath,
    };
}
