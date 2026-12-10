using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace CompanyERP.Administration.Tests.Support;

/// <summary>
/// Real image files for the tests, and the tools to make hostile ones. The valid samples are files that other software wrote and reads: a PNG written by Python's zlib, a JPEG written by macOS
/// (<c>sips</c>, with its EXIF and Photoshop segments, as a camera or an editor leaves them) and the four WebP files browsers' feature detection uses (lossy, lossless, extended with alpha, animated).
/// What is hostile is made from them, byte by byte, with an implementation of the CRC that has nothing in common with the one under test.
/// </summary>
internal static class ImageSamples
{
    /// <summary>16 x 8, truecolour, 8 bits, one IDAT: written by Python.</summary>
    public static byte[] Png() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAABbElEQVR42gXBAasIQRAA4Cml1BPrRRHRKI7juHaz2WytdlqtjuMYiohoicirpxFRREQREUVEFBFRREQREaWU8nN8H0AFk2uY1cDCFoyB1RbWO9juYX+AoxHOJLiS4U4HT3p4M8AXBphQqam1mtOoxa2yRpFVG53a6dXBoI5FdS6pa1nd69SzXr0b1DdWMLHC0RrnNbi0RWdwjcXNDnd7PBzwRMQLCW9kfNDhix4/DPiDESZVekat5zd6eau90Wut3ur0Xq/Hgj4V9aWkb2X9qNOvev1p0L9Yw0hFM2ta0JBuKRhaZ2mbo32exgOdjnQ50e1Mjzt63dPngX4zwZSKZ9e8qOEVLUfDGyzvcHzAswQ+G/lq4ruZn3b8tuevA/9hhmlVmVuXJU1Z2ZZkyiZbdrlyyJfjoZyP5Xoq93N53pX3ffk+lL9cYHolWMuyRla1ko1ssbLHyREvJ4NcjHIzycMsLzv52MvPQf6x/AcfvHMBqWZOUgAAAABJRU5ErkJggg==");

    /// <summary>16 x 8, baseline, with EXIF and Photoshop segments, several tables: written by macOS.</summary>
    public static byte[] Jpeg() => Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQAASABIAAD/4QBMRXhpZgAATU0AKgAAAAgAAYdpAAQAAAABAAAAGgAAAAAAA6ABAAMAAAABAAEAAKACAAQAAAABAAAAEKADAAQAAAABAAAACAAAAAD/7QA4UGhvdG9zaG9wIDMuMAA4QklNBAQAAAAAAAA4QklNBCUAAAAAABDUHYzZjwCyBOmACZjs+EJ+/8AAEQgACAAQAwEiAAIRAQMRAf/EAB8AAAEFAQEBAQEBAAAAAAAAAAABAgMEBQYHCAkKC//EALUQAAIBAwMCBAMFBQQEAAABfQECAwAEEQUSITFBBhNRYQcicRQygZGhCCNCscEVUtHwJDNicoIJChYXGBkaJSYnKCkqNDU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6g4SFhoeIiYqSk5SVlpeYmZqio6Slpqeoqaqys7S1tre4ubrCw8TFxsfIycrS09TV1tfY2drh4uPk5ebn6Onq8fLz9PX29/j5+v/EAB8BAAMBAQEBAQEBAQEAAAAAAAABAgMEBQYHCAkKC//EALURAAIBAgQEAwQHBQQEAAECdwABAgMRBAUhMQYSQVEHYXETIjKBCBRCkaGxwQkjM1LwFWJy0QoWJDThJfEXGBkaJicoKSo1Njc4OTpDREVGR0hJSlNUVVZXWFlaY2RlZmdoaWpzdHV2d3h5eoKDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uLj5OXm5+jp6vLz9PX29/j5+v/bAEMAAgICAgICAwICAwUDAwMFBgUFBQUGCAYGBgYGCAoICAgICAgKCgoKCgoKCgwMDAwMDA4ODg4ODw8PDw8PDw8PD//bAEMBAgICBAQEBwQEBxALCQsQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEP/dAAQAAf/aAAwDAQACEQMRAD8A/NTwXov+r+X0r608GaL9z5a+c/Bf/LP8K+tPBn8H4V28dcCZb737s/XvB9fAf//Z");

    /// <summary>1 x 1, lossy ("VP8 ").</summary>
    public static byte[] WebPLossy() => Convert.FromBase64String("UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA");

    /// <summary>1 x 1, lossless ("VP8L").</summary>
    public static byte[] WebPLossless() => Convert.FromBase64String("UklGRhoAAABXRUJQVlA4TA0AAAAvAAAAEAcQERGIiP4HAA==");

    /// <summary>1 x 1, extended ("VP8X") with an alpha chunk.</summary>
    public static byte[] WebPExtended() => Convert.FromBase64String("UklGRkoAAABXRUJQVlA4WAoAAAAQAAAAAAAAAAAAQUxQSAwAAAARBxAR/Q9ERP8DAABWUDggGAAAABQBAJ0BKgEAAQAAAP4AAA3AAP7mtQAAAA==");

    /// <summary>1 x 1, extended with the animation flag, an "ANIM" and an "ANMF" chunk.</summary>
    public static byte[] WebPAnimated() => Convert.FromBase64String("UklGRlIAAABXRUJQVlA4WAoAAAASAAAAAAAAAAAAQU5JTQYAAAD/////AABBTk1GJgAAAAAAAAAAAAAAAAAAAGQAAABWUDhMDQAAAC8AAAAQBxAREYiI/gcA");

    public static byte[] Gif() => Concat("GIF89a"u8.ToArray(), [0x01, 0x00, 0x01, 0x00, 0x80, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x2C, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x02, 0x02, 0x44, 0x01, 0x00, 0x3B]);

    public static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    public static byte[] SvgWithScript() => Text("""<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><script>alert(document.cookie)</script><rect width="10" height="10"/></svg>""");

    public static byte[] Concat(params byte[][] parts) => [.. parts.SelectMany(part => part)];

    // ---- PNG made by hand ------------------------------------------------------------------------------------------------------

    public static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>One chunk: length, type, data and the CRC of type and data. With <paramref name="crcDelta"/> not zero the CRC is wrong by that much.</summary>
    public static byte[] PngChunk(string type, byte[] data, uint crcDelta = 0)
    {
        var typeBytes = Encoding.ASCII.GetBytes(type);
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
        typeBytes.CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), TestCrc(Concat(typeBytes, data)) + crcDelta);
        return chunk;
    }

    public static byte[] PngHeader(uint width, uint height, byte depth = 8, byte colourType = 2, byte compression = 0, byte filter = 0, byte interlace = 0)
    {
        var data = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(data, width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4), height);
        data[8] = depth;
        data[9] = colourType;
        data[10] = compression;
        data[11] = filter;
        data[12] = interlace;
        return PngChunk("IHDR", data);
    }

    /// <summary>The compressed data of a picture of that size: only as large as it has to be to be one (the scanlines of a picture of the given size, all zero, compressed).</summary>
    public static byte[] PngData(uint width, uint height)
    {
        var rows = (int)Math.Min(height, 64);
        var raw = new byte[rows * (1 + ((int)Math.Min(width, 64) * 3))];
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        return output.ToArray();
    }

    /// <summary>A whole PNG of the size (an honest header, a small data chunk, the end) with more chunks wherever the test puts them.</summary>
    public static byte[] PngOf(uint width, uint height, params byte[][] extraBeforeData) =>
        Concat(PngSignature, PngHeader(width, height), Concat(extraBeforeData), PngChunk("IDAT", PngData(width, height)), PngChunk("IEND", []));

    /// <summary>A whole PNG of exactly this many bytes: the smallest honest picture of the size, and a private ancillary chunk of zeros to make up the weight.</summary>
    public static byte[] PngOfExactSize(uint width, uint height, int totalBytes)
    {
        var plain = PngOf(width, height);
        var filler = totalBytes - plain.Length - 12;
        if (filler < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalBytes), $"A picture of that size cannot weigh less than {plain.Length + 12} bytes.");
        }

        var padded = PngOf(width, height, PngChunk("prVt", new byte[filler]));
        return padded.Length == totalBytes ? padded : throw new InvalidOperationException("The padding did not make the size asked for.");
    }

    private static uint TestCrc(byte[] data)
    {
        // Bit by bit, from the definition (reflected, polynomial 0xEDB88320): nothing in common with the table the code under test uses.
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    // ---- JPEG and WebP made from the real ones -----------------------------------------------------------------------------------

    /// <summary>The place of a marker in a JPEG, found the way a decoder would: by walking its segments, not by searching its bytes (the entropy-coded data can hold anything).</summary>
    public static int JpegMarkerAt(byte[] jpeg, byte marker)
    {
        var position = 2;
        while (position + 4 <= jpeg.Length)
        {
            if (jpeg[position] != 0xFF)
            {
                throw new InvalidOperationException("The sample is not what the helper expects.");
            }

            if (jpeg[position + 1] == marker)
            {
                return position;
            }

            if (jpeg[position + 1] == 0xDA)
            {
                break;
            }

            position += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(position + 2));
        }

        throw new InvalidOperationException($"The sample has no marker {marker:X2} before its scan.");
    }

    /// <summary>The JPEG with the width and height of its frame header changed.</summary>
    public static byte[] JpegWithSize(byte[] jpeg, ushort width, ushort height)
    {
        var copy = (byte[])jpeg.Clone();
        var frame = JpegMarkerAt(copy, 0xC0);
        BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(frame + 5), height);
        BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(frame + 7), width);
        return copy;
    }

    /// <summary>The same bytes with one byte changed.</summary>
    public static byte[] With(byte[] bytes, int index, byte value)
    {
        var copy = (byte[])bytes.Clone();
        copy[index] = value;
        return copy;
    }

    /// <summary>The same bytes cut short.</summary>
    public static byte[] Prefix(byte[] bytes, int length) => bytes[..length];
}
