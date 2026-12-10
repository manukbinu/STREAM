using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace CompanyERP.Audit.Application.Querying;

/// <summary>
/// A place in the log, as the list is read newest first: the time of an entry and its id (the id breaks ties between entries made at the same time, so no
/// entry is skipped or seen twice from one page to the next). Handed to the client as an opaque word and handed back to ask for the entries older (<c>before</c>) or
/// newer (<c>after</c>) than that entry. Nothing is stored for it: it is only a position, so it does not expire and is no secret. It cannot reach an entry the
/// viewer may not see, because the viewer's scope is applied to every page whatever the cursor says.
/// </summary>
public readonly record struct ActivityCursor(DateTimeOffset Time, long Id)
{
    /// <summary>Longer than any cursor this service writes (two numbers, base 64), so a long word is rejected before it is looked at.</summary>
    private const int MaxLength = 64;

    /// <summary>The opaque word for this position.</summary>
    public string Encode() =>
        Base64Url.EncodeToString(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{Time.UtcTicks}.{Id}")));

    /// <summary>Reads a word this service wrote. Anything else (empty, too long, not base 64, not two numbers, a time or an id that cannot be) is not a cursor.</summary>
    public static bool TryParse(string? text, out ActivityCursor cursor)
    {
        cursor = default;

        if (string.IsNullOrEmpty(text) || text.Length > MaxLength)
        {
            return false;
        }

        // Not TryDecodeFromChars: that one throws on a character that is not base 64, and a word somebody typed into an address is no reason for an exception.
        Span<byte> bytes = stackalloc byte[MaxLength];
        if (Base64Url.DecodeFromChars(text, bytes, out var consumed, out var written) != System.Buffers.OperationStatus.Done || consumed != text.Length)
        {
            return false;
        }

        var parts = Encoding.ASCII.GetString(bytes[..written]).Split('.');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || ticks is < 0 or > 3_155_378_975_999_999_999L
            || id < 1)
        {
            return false;
        }

        cursor = new ActivityCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }
}
