using System.Buffers.Binary;

namespace CompanyERP.Administration.Domain.Media;

/// <summary>The kinds of image the platform accepts.</summary>
public enum ImageFormat
{
    Png,
    Jpeg,
    WebP,
}

/// <summary>Why a file is not an image the platform accepts.</summary>
public enum ImageProblem
{
    /// <summary>There is nothing in the file.</summary>
    Empty,

    /// <summary>It is not a PNG, a JPEG or a WebP: a text file, a script, a GIF, an SVG, a document, anything else.</summary>
    UnsupportedFormat,

    /// <summary>It is one of the three, but of a kind that is not shown everywhere (a JPEG with arithmetic coding or twelve bits, say).</summary>
    UnsupportedEncoding,

    /// <summary>It starts as an image and ends before the image does.</summary>
    Truncated,

    /// <summary>It starts as an image and is not one: its structure is broken, or it is something else dressed as an image.</summary>
    Corrupt,

    /// <summary>It is an animation. A logo or a background is a still picture.</summary>
    Animated,
}

/// <summary>What was read from an image file: which kind it is and how many pixels it has, as its own header says.</summary>
public readonly record struct ImageInfo(ImageFormat Format, int Width, int Height)
{
    /// <summary>What the file is served as.</summary>
    public string ContentType => Format switch
    {
        ImageFormat.Png => "image/png",
        ImageFormat.Jpeg => "image/jpeg",
        _ => "image/webp",
    };
}

/// <summary>The outcome of looking at a file: the image it is, or why it is not one.</summary>
public readonly record struct ImageInspection(ImageInfo? Info, ImageProblem? Problem)
{
    public bool IsImage => Info is not null;

    public static ImageInspection Image(ImageFormat format, long width, long height) =>
        width is >= 1 and <= int.MaxValue && height is >= 1 and <= int.MaxValue
            ? new(new ImageInfo(format, (int)width, (int)height), null)
            : Failed(ImageProblem.Corrupt);

    public static ImageInspection Failed(ImageProblem problem) => new(null, problem);
}

/// <summary>
/// Reads an uploaded file and says what it is, from its bytes alone: never from its name or from the type the client declared, which anybody can write anything in. It accepts
/// a PNG, a JPEG or a WebP, and only when the file is whole: the signature, the structure that follows it (the chunks of a PNG with their checksums, the segments and the
/// scans of a JPEG, the chunks of a WebP inside its RIFF size) and the end of the picture must all be there. The width and the height come from the header, so a file that
/// announces a picture too big to be shown safely is refused without anything having to decode it.
/// <para>
/// What follows the end of the picture (a PNG after its end chunk, a JPEG after its end marker, bytes after the RIFF size of a WebP) is not looked at: files with such a
/// tail are ordinary, and the tail cannot be run, because the file is served as the image it is, under a type that browsers are told not to guess (<c>nosniff</c>).
/// The platform has no image library to re-encode with, so it does not change the file: what is stored is what was uploaded, and what is served is what is stored.
/// </para>
/// </summary>
public static class ImageInspector
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static ImageInspection Inspect(ReadOnlySpan<byte> content)
    {
        if (content.IsEmpty)
        {
            return ImageInspection.Failed(ImageProblem.Empty);
        }

        if (content.StartsWith(PngSignature))
        {
            return InspectPng(content);
        }

        if (content.Length >= 2 && content[0] == 0xFF && content[1] == 0xD8)
        {
            return InspectJpeg(content);
        }

        if (content.Length >= 12 && content[..4].SequenceEqual("RIFF"u8) && content.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return InspectWebP(content);
        }

        return ImageInspection.Failed(ImageProblem.UnsupportedFormat);
    }

    // ---- PNG -------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The signature, then chunks of length, type, data and the CRC-32 of type and data. The first is IHDR (the size, the depth, the colour type), then come the chunks of the
    /// picture (PLTE where the colour type has a palette, IDAT, one or more in a row) and the last is IEND. A file that ends before IEND is cut, a chunk whose CRC is wrong is damaged.
    /// </summary>
    private static ImageInspection InspectPng(ReadOnlySpan<byte> data)
    {
        var position = PngSignature.Length;
        var sawHeader = false;
        var sawPalette = false;
        var sawData = false;
        var dataEnded = false;
        byte colourType = 0;
        uint width = 0;
        uint height = 0;

        while (true)
        {
            // A chunk is at least twelve bytes: length, type and CRC around no data at all.
            if (data.Length - position < 12)
            {
                return ImageInspection.Failed(ImageProblem.Truncated);
            }

            var length = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);
            var type = data.Slice(position + 4, 4);

            if (length > int.MaxValue || !IsChunkType(type))
            {
                return ImageInspection.Failed(ImageProblem.Corrupt);
            }

            // The first chunk is the header and nothing else can be first: a file that says otherwise is not a PNG, whatever its first eight bytes are.
            if (!sawHeader && (length != 13 || !type.SequenceEqual("IHDR"u8)))
            {
                return ImageInspection.Failed(ImageProblem.Corrupt);
            }

            if (position + 12L + length > data.Length)
            {
                return ImageInspection.Failed(ImageProblem.Truncated);
            }

            var body = data.Slice(position + 8, (int)length);
            var stored = BinaryPrimitives.ReadUInt32BigEndian(data[(position + 8 + (int)length)..]);
            if (Crc32.Compute(data.Slice(position + 4, 4 + (int)length)) != stored)
            {
                return ImageInspection.Failed(ImageProblem.Corrupt);
            }

            if (!sawHeader)
            {
                width = BinaryPrimitives.ReadUInt32BigEndian(body);
                height = BinaryPrimitives.ReadUInt32BigEndian(body[4..]);
                var depth = body[8];
                colourType = body[9];
                var compression = body[10];
                var filter = body[11];
                var interlace = body[12];

                if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue || !IsPngDepth(colourType, depth) || compression != 0 || filter != 0 || interlace > 1)
                {
                    return ImageInspection.Failed(ImageProblem.Corrupt);
                }

                sawHeader = true;
            }
            else if (type.SequenceEqual("IHDR"u8))
            {
                return ImageInspection.Failed(ImageProblem.Corrupt);
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                // The end of the picture: it holds nothing, and the picture and its palette (if its colours are in one) must have come before it.
                return length == 0 && sawData && (colourType != 3 || sawPalette)
                    ? ImageInspection.Image(ImageFormat.Png, width, height)
                    : ImageInspection.Failed(ImageProblem.Corrupt);
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                // The data of the picture is one run of IDAT chunks: nothing but IDAT between the first and the last.
                if (dataEnded)
                {
                    return ImageInspection.Failed(ImageProblem.Corrupt);
                }

                sawData = true;
            }
            else
            {
                if (sawData)
                {
                    dataEnded = true;
                }

                if (type.SequenceEqual("acTL"u8))
                {
                    // An animated PNG (APNG): the first frame is the picture in a viewer that cannot animate, and every browser does.
                    return ImageInspection.Failed(ImageProblem.Animated);
                }

                if (type.SequenceEqual("PLTE"u8))
                {
                    // Only a picture with a palette has one (a grey picture never does), once, before the data, with a whole number of three-byte colours, at most 256.
                    if (sawPalette || sawData || colourType is 0 or 4 || length is 0 or > 768 || length % 3 != 0)
                    {
                        return ImageInspection.Failed(ImageProblem.Corrupt);
                    }

                    sawPalette = true;
                }
                else if (char.IsAsciiLetterUpper((char)type[0]))
                {
                    // A critical chunk that this file has and the format does not define: a decoder that does not know it cannot show the picture.
                    return ImageInspection.Failed(ImageProblem.Corrupt);
                }
            }

            position += 12 + (int)length;
        }
    }

    private static bool IsChunkType(ReadOnlySpan<byte> type)
    {
        foreach (var letter in type)
        {
            if (!char.IsAsciiLetter((char)letter))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The bit depths each colour type may have, as the PNG specification lists them.</summary>
    private static bool IsPngDepth(byte colourType, byte depth) => colourType switch
    {
        0 => depth is 1 or 2 or 4 or 8 or 16,
        2 or 4 or 6 => depth is 8 or 16,
        3 => depth is 1 or 2 or 4 or 8,
        _ => false,
    };

    // ---- JPEG ------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A JPEG is markers, each an 0xFF and a code. After the start marker come segments (a code and a length that includes its own two bytes): the frame header (SOF), which holds the
    /// size, the tables, the comments and the like; then one scan (or several, in a progressive file) of entropy-coded data, which runs until the next real marker (a stuffed 0xFF 0x00
    /// and the restart markers belong to the data); and the end marker. A file with no frame header, no scan or no end marker is not a whole picture.
    /// </summary>
    private static ImageInspection InspectJpeg(ReadOnlySpan<byte> data)
    {
        var position = 2;
        var sawFrame = false;
        var sawScan = false;
        long width = 0;
        long height = 0;

        while (true)
        {
            if (position >= data.Length)
            {
                return ImageInspection.Failed(ImageProblem.Truncated);
            }

            if (data[position] != 0xFF)
            {
                return ImageInspection.Failed(ImageProblem.Corrupt);
            }

            // Any number of 0xFF fill bytes may come before the code.
            while (position < data.Length && data[position] == 0xFF)
            {
                position++;
            }

            if (position >= data.Length)
            {
                return ImageInspection.Failed(ImageProblem.Truncated);
            }

            var marker = data[position++];

            if (marker == 0xD9)
            {
                return sawFrame && sawScan
                    ? ImageInspection.Image(ImageFormat.Jpeg, width, height)
                    : ImageInspection.Failed(ImageProblem.Corrupt);
            }

            if (marker is 0x00 or 0xD8)
            {
                // 0xFF 0x00 is a stuffed byte of a scan and a second start marker is nonsense: neither belongs between segments.
                return ImageInspection.Failed(ImageProblem.Corrupt);
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
            {
                continue; // markers that stand alone
            }

            if (data.Length - position < 2)
            {
                return ImageInspection.Failed(ImageProblem.Truncated);
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
            if (length < 2)
            {
                return ImageInspection.Failed(ImageProblem.Corrupt);
            }

            if (position + length > data.Length)
            {
                return ImageInspection.Failed(ImageProblem.Truncated);
            }

            var segment = data.Slice(position + 2, length - 2);

            if (IsStartOfFrame(marker))
            {
                // Baseline, extended sequential and progressive Huffman coding are what browsers show. The lossless, hierarchical and arithmetic-coded kinds are not shown everywhere.
                if (marker is not (0xC0 or 0xC1 or 0xC2))
                {
                    return ImageInspection.Failed(ImageProblem.UnsupportedEncoding);
                }

                if (sawFrame || segment.Length < 6)
                {
                    return ImageInspection.Failed(ImageProblem.Corrupt);
                }

                var precision = segment[0];
                height = BinaryPrimitives.ReadUInt16BigEndian(segment[1..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(segment[3..]);
                var components = segment[5];

                if (width == 0 || height == 0 || components is not (1 or 3 or 4) || segment.Length != 6 + (3 * components))
                {
                    return ImageInspection.Failed(ImageProblem.Corrupt);
                }

                if (precision != 8)
                {
                    return ImageInspection.Failed(ImageProblem.UnsupportedEncoding);
                }

                sawFrame = true;
            }

            position += length;

            if (marker == 0xDA)
            {
                if (!sawFrame)
                {
                    return ImageInspection.Failed(ImageProblem.Corrupt);
                }

                sawScan = true;

                // The entropy-coded data: on to the next marker that is not part of it.
                while (true)
                {
                    if (position >= data.Length)
                    {
                        return ImageInspection.Failed(ImageProblem.Truncated);
                    }

                    if (data[position] != 0xFF)
                    {
                        position++;
                        continue;
                    }

                    var next = position + 1;
                    while (next < data.Length && data[next] == 0xFF)
                    {
                        next++;
                    }

                    if (next >= data.Length)
                    {
                        return ImageInspection.Failed(ImageProblem.Truncated);
                    }

                    var code = data[next];
                    if (code == 0x00 || code is >= 0xD0 and <= 0xD7)
                    {
                        position = next + 1; // a stuffed byte, or a restart marker: still the data
                        continue;
                    }

                    position = next - 1; // the 0xFF in front of the code: where the next marker starts
                    break;
                }
            }
        }
    }

    /// <summary>The codes of the frame headers: 0xC0 to 0xCF except the tables that share the range (DHT 0xC4, JPG 0xC8, DAC 0xCC).</summary>
    private static bool IsStartOfFrame(byte marker) => marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC);

    // ---- WebP ------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A WebP is a RIFF file: "RIFF", the size of what follows, "WEBP", then chunks of a four-letter name, a size and the data (padded to an even length). A plain file has one chunk,
    /// of the picture ("VP8 " lossy or "VP8L" lossless); an extended one starts with "VP8X" (the canvas size and the flags: animation is one) and has the picture's chunk among others.
    /// The file must be at least as long as the RIFF size says (a shorter one is cut); bytes after that size are not part of the file.
    /// </summary>
    private static ImageInspection InspectWebP(ReadOnlySpan<byte> data)
    {
        var riffSize = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (riffSize < 12)
        {
            return ImageInspection.Failed(ImageProblem.Corrupt);
        }

        if (riffSize + 8L > data.Length)
        {
            return ImageInspection.Failed(ImageProblem.Truncated);
        }

        var file = data[..(int)(riffSize + 8)];
        var position = 12;

        if (!ReadChunk(file, position, out var name, out var body, out var next, out var cut))
        {
            return ImageInspection.Failed(cut ? ImageProblem.Truncated : ImageProblem.Corrupt);
        }

        if (name.SequenceEqual("VP8 "u8))
        {
            return ReadLossy(body) is { } lossy ? ImageInspection.Image(ImageFormat.WebP, lossy.Width, lossy.Height) : ImageInspection.Failed(ImageProblem.Corrupt);
        }

        if (name.SequenceEqual("VP8L"u8))
        {
            return ReadLossless(body) is { } lossless ? ImageInspection.Image(ImageFormat.WebP, lossless.Width, lossless.Height) : ImageInspection.Failed(ImageProblem.Corrupt);
        }

        if (!name.SequenceEqual("VP8X"u8) || body.Length < 10)
        {
            return ImageInspection.Failed(ImageProblem.Corrupt);
        }

        if ((body[0] & 0x02) != 0)
        {
            return ImageInspection.Failed(ImageProblem.Animated);
        }

        var canvasWidth = 1L + ReadUInt24LittleEndian(body[4..]);
        var canvasHeight = 1L + ReadUInt24LittleEndian(body[7..]);

        // The picture is in one of the chunks that follow, with others (alpha, a colour profile, metadata) in between and after.
        position = next;
        while (position < file.Length)
        {
            if (!ReadChunk(file, position, out name, out body, out next, out cut))
            {
                return ImageInspection.Failed(cut ? ImageProblem.Truncated : ImageProblem.Corrupt);
            }

            if (name.SequenceEqual("ANIM"u8) || name.SequenceEqual("ANMF"u8))
            {
                return ImageInspection.Failed(ImageProblem.Animated);
            }

            if (name.SequenceEqual("VP8 "u8) || name.SequenceEqual("VP8L"u8))
            {
                var size = name.SequenceEqual("VP8 "u8) ? ReadLossy(body) : ReadLossless(body);

                // A still picture is its canvas: a header that says otherwise has been tampered with, or was never an image.
                return size is { } found && found.Width == canvasWidth && found.Height == canvasHeight
                    ? ImageInspection.Image(ImageFormat.WebP, canvasWidth, canvasHeight)
                    : ImageInspection.Failed(ImageProblem.Corrupt);
            }

            position = next;
        }

        return ImageInspection.Failed(ImageProblem.Corrupt);
    }

    /// <summary>One chunk of a RIFF file at <paramref name="position"/>: its name, its data and where the next one starts (after the padding that makes its length even).</summary>
    private static bool ReadChunk(ReadOnlySpan<byte> file, int position, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> body, out int next, out bool cut)
    {
        name = default;
        body = default;
        next = file.Length;
        cut = false;

        if (file.Length - position < 8)
        {
            cut = true;
            return false;
        }

        var size = BinaryPrimitives.ReadUInt32LittleEndian(file[(position + 4)..]);
        if (position + 8L + size > file.Length)
        {
            cut = true;
            return false;
        }

        name = file.Slice(position, 4);
        body = file.Slice(position + 8, (int)size);
        next = (int)Math.Min(file.Length, position + 8L + size + (size & 1));
        return true;
    }

    /// <summary>The size in the frame header of a lossy picture: a key frame (its start code follows the three bytes of the frame tag), then 14 bits of width and of height.</summary>
    private static (int Width, int Height)? ReadLossy(ReadOnlySpan<byte> body)
    {
        if (body.Length < 10 || (body[0] & 0x01) != 0 || body[3] != 0x9D || body[4] != 0x01 || body[5] != 0x2A)
        {
            return null;
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(body[6..]) & 0x3FFF;
        var height = BinaryPrimitives.ReadUInt16LittleEndian(body[8..]) & 0x3FFF;
        return width == 0 || height == 0 ? null : (width, height);
    }

    /// <summary>The size in the header of a lossless picture: the signature byte 0x2F, then 14 bits of width less one, 14 of height less one, a flag for alpha and three bits of version (zero).</summary>
    private static (int Width, int Height)? ReadLossless(ReadOnlySpan<byte> body)
    {
        if (body.Length < 5 || body[0] != 0x2F)
        {
            return null;
        }

        var bits = BinaryPrimitives.ReadUInt32LittleEndian(body[1..]);
        return (bits >> 29) != 0 ? null : ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
    }

    private static uint ReadUInt24LittleEndian(ReadOnlySpan<byte> bytes) => (uint)(bytes[0] | (bytes[1] << 8) | (bytes[2] << 16));
}
