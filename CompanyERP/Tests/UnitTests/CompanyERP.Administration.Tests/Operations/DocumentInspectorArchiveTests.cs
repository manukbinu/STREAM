using System.Buffers.Binary;
using System.IO.Compression;
using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Tests.Operations;

/// <summary>
/// A .zip is a kind of file only where a kind of record asks for it (docs/adr/0059), and then only when every file in it is itself one of the kinds accepted: judged by its bytes, never unpacked to disk,
/// within limits that do not believe what an archive says about itself.
/// </summary>
public sealed class DocumentInspectorArchiveTests
{
    private static readonly byte[] Pdf = "%PDF-1.4\n1 0 obj << >> endobj\ntrailer << >>\n%%EOF\n"u8.ToArray();

    /// <summary>16 x 8 pixels.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAABbElEQVR42gXBAasIQRAA4Cml1BPrRRHRKI7juHaz2WytdlqtjuMYiohoicirpxFRREQREUVEFBFRREQREaWU8nN8H0AFk2uY1cDCFoyB1RbWO9juYX+AoxHOJLiS4U4HT3p4M8AXBphQqam1mtOoxa2yRpFVG53a6dXBoI5FdS6pa1nd69SzXr0b1DdWMLHC0RrnNbi0RWdwjcXNDnd7PBzwRMQLCW9kfNDhix4/DPiDESZVekat5zd6eau90Wut3ur0Xq/Hgj4V9aWkb2X9qNOvev1p0L9Yw0hFM2ta0JBuKRhaZ2mbo32exgOdjnQ50e1Mjzt63dPngX4zwZSKZ9e8qOEVLUfDGyzvcHzAswQ+G/lq4ruZn3b8tuevA/9hhmlVmVuXJU1Z2ZZkyiZbdrlyyJfjoZyP5Xoq93N53pX3ffk+lL9cYHolWMuyRla1ko1ssbLHyREvJ4NcjHIzycMsLzv52MvPQf6x/AcfvHMBqWZOUgAAAABJRU5ErkJggg==");

    private static byte[] Zip(params (string Name, byte[] Content)[] files)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = archive.CreateEntry(name, CompressionLevel.Optimal).Open();
                entry.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static byte[] Office(string main, params string[] more) =>
        Zip([("[Content_Types].xml", "<x/>"u8.ToArray()), (main, "<x/>"u8.ToArray()), .. more.Select(name => (name, "<x/>"u8.ToArray()))]);

    private static string? Judge(byte[] content, string name = "bid.zip", bool allowArchives = true) => DocumentInspector.ContentTypeOf(content, name, allowArchives);

    /// <summary>What macOS keeps of a file's attributes in an archive it makes: an AppleDouble header (magic, version, filler, number of parts) and one descriptor and part for each, all within the file.</summary>
    private static byte[] AppleDouble(uint version = 0x00020000, params (uint Id, uint Start, uint Length)[] parts)
    {
        parts = parts.Length == 0 ? [(9, 38, 32)] : parts;
        var bytes = new byte[Math.Max(26 + (12 * parts.Length), (int)parts.Max(part => part.Start + part.Length))];
        byte[] magic = [0x00, 0x05, 0x16, 0x07];
        magic.CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), version);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(24), (ushort)parts.Length);
        for (var index = 0; index < parts.Length; index++)
        {
            var at = 26 + (12 * index);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at), parts[index].Id);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at + 4), parts[index].Start);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at + 8), parts[index].Length);
        }

        return bytes;
    }

    [Fact]
    public void An_archive_of_accepted_files_is_an_archive_where_archives_are_allowed_and_nothing_where_they_are_not()
    {
        var archive = Zip(("tech/bid.pdf", Pdf), ("tech/picture.png", Png), ("tech/book.xlsx", Office("xl/workbook.xml")), ("tech/letter.docx", Office("word/document.xml")));

        Judge(archive).ShouldBe("application/zip");
        Judge(archive, allowArchives: false).ShouldBeNull();
        DocumentInspector.ContentTypeOf(archive, "bid.zip").ShouldBeNull("the default is what every other kind of record has always done");
    }

    [Fact]
    public void An_Office_file_is_still_an_Office_file_and_one_with_a_macro_is_still_refused_even_where_archives_are_allowed()
    {
        Judge(Office("xl/workbook.xml"), "book.xlsx").ShouldBe("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        Judge(Office("word/document.xml"), "letter.docx").ShouldBe("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        Judge(Office("xl/workbook.xml", "xl/vbaProject.bin"), "macro.xlsx").ShouldBeNull();
    }

    [Fact]
    public void Everything_else_in_an_archive_refuses_the_whole_of_it()
    {
        var withText = Zip(("bid.pdf", Pdf), ("notes.txt", "just text"u8.ToArray()));
        var withMacro = Zip(("bid.pdf", Pdf), ("book.xlsx", Office("xl/workbook.xml", "xl/vbaProject.bin")));
        var withinAnArchive = Zip(("bid.pdf", Pdf), ("inner.zip", Zip(("bid.pdf", Pdf))));
        var disguised = Zip(("bid.pdf", Pdf), ("renamed.pdf", "not a pdf at all"u8.ToArray()));
        var empty = Zip(("bid.pdf", Pdf), ("empty.pdf", []));

        foreach (var archive in new[] { withText, withMacro, withinAnArchive, disguised, empty })
        {
            Judge(archive).ShouldBeNull();
        }
    }

    [Fact]
    public void An_archive_of_only_folders_or_nothing_is_not_an_archive_of_anything()
    {
        Judge(Zip(("folder/", []))).ShouldBeNull();
        Judge(Zip()).ShouldBeNull();
    }

    [Theory]
    [InlineData("../bid.pdf")]
    [InlineData("tech/../../bid.pdf")]
    [InlineData("/bid.pdf")]
    [InlineData("C:/bid.pdf")]
    [InlineData("tech\\..\\bid.pdf")]
    public void A_file_that_would_unpack_outside_its_folder_refuses_the_archive(string name) =>
        Judge(Zip((name, Pdf))).ShouldBeNull();

    [Fact]
    public void What_macOS_adds_to_an_archive_it_makes_is_let_through_only_when_it_is_what_it_says_it_is()
    {
        var appleDouble = AppleDouble();
        byte[] dsStore = [0, 0, 0, 1, (byte)'B', (byte)'u', (byte)'d', (byte)'1', 0, 0];

        Judge(Zip(("bid.pdf", Pdf), ("__MACOSX/._bid.pdf", appleDouble), (".DS_Store", dsStore), ("tech/.DS_Store", dsStore))).ShouldBe("application/zip");
        Judge(Zip(("bid.pdf", Pdf), ("__MACOSX/tech/._bid.pdf", AppleDouble(0x00010000)))).ShouldBe("application/zip", "version 1 of the format is one too");

        // A file of another kind under the same names is not metadata, and a metadata file alone is not what an archive is for.
        Judge(Zip(("bid.pdf", Pdf), ("__MACOSX/._bid.pdf", "not an AppleDouble file"u8.ToArray()))).ShouldBeNull();
        Judge(Zip(("bid.pdf", Pdf), (".DS_Store", "not a DS_Store file"u8.ToArray()))).ShouldBeNull();
        Judge(Zip(("__MACOSX/._bid.pdf", appleDouble), (".DS_Store", dsStore))).ShouldBeNull();
        Judge(Zip(("bid.pdf", Pdf), ("elsewhere/._bid.pdf", appleDouble))).ShouldBeNull("only the folder macOS makes is let through");

        // A document under those names is not metadata either, however well it is a document.
        Judge(Zip(("bid.pdf", Pdf), ("__MACOSX/._other.pdf", Pdf))).ShouldBeNull();
        Judge(Zip(("bid.pdf", Pdf), (".DS_Store", Pdf))).ShouldBeNull();
    }

    [Fact]
    public void Metadata_that_is_not_shaped_like_it_or_is_larger_than_any_could_be_refuses_the_archive()
    {
        // The right first bytes are not enough: a header that is cut short, a version that is not one, a part that reaches beyond the file, too many parts.
        var cutShort = AppleDouble()[..20];
        var otherVersion = AppleDouble(0x00030000);
        var beyond = AppleDouble();
        BinaryPrimitives.WriteUInt32BigEndian(beyond.AsSpan(34), 5_000);
        var manyParts = new byte[26 + (12 * 40)];
        AppleDouble()[..26].CopyTo(manyParts, 0);
        BinaryPrimitives.WriteUInt16BigEndian(manyParts.AsSpan(24), 40);

        foreach (var broken in new[] { cutShort, otherVersion, beyond, manyParts })
        {
            Judge(Zip(("bid.pdf", Pdf), ("__MACOSX/._bid.pdf", broken))).ShouldBeNull();
        }

        // And it is small: it carries a few attributes, never a document. Something that is right in every way but its size is refused.
        var heavy = new byte[(DocumentInspector.MaxMacMetadataBytes) + 1];
        AppleDouble().CopyTo(heavy, 0);
        Judge(Zip(("bid.pdf", Pdf), ("__MACOSX/._bid.pdf", heavy))).ShouldBeNull();
        var heavyStore = new byte[DocumentInspector.MaxMacMetadataBytes + 1];
        new byte[] { 0, 0, 0, 1, (byte)'B', (byte)'u', (byte)'d', (byte)'1' }.CopyTo(heavyStore, 0);
        Judge(Zip(("bid.pdf", Pdf), (".DS_Store", heavyStore))).ShouldBeNull();

        var atTheLimit = new byte[DocumentInspector.MaxMacMetadataBytes];
        AppleDouble().CopyTo(atTheLimit, 0);
        Judge(Zip(("bid.pdf", Pdf), ("__MACOSX/._bid.pdf", atTheLimit))).ShouldBe("application/zip");
    }

    [Fact]
    public void A_folder_is_judged_as_a_name_is_and_one_that_carries_bytes_is_a_file_in_disguise()
    {
        Judge(Zip(("bid.pdf", Pdf), ("tech/", []), ("tech/more/", []))).ShouldBe("application/zip");

        // Folders are named by plain paths too; and a tool that keeps a trailing backslash as part of a name unpacks it as a file.
        Judge(Zip(("bid.pdf", Pdf), ("payload.exe\\", [1, 2, 3]))).ShouldBeNull();
        Judge(Zip(("bid.pdf", Pdf), ("payload.exe/", [1, 2, 3]))).ShouldBeNull();
        Judge(Zip(("bid.pdf", Pdf), ("../../out/", []))).ShouldBeNull();
        Judge(Zip(("bid.pdf", Pdf), ("/etc/", []))).ShouldBeNull();
        Judge(Zip(("bid.pdf", Pdf), ("C:/Windows/", []))).ShouldBeNull();
        Judge(Zip(("bid.pdf", Pdf), ("tech\\..\\..\\", []))).ShouldBeNull();
    }

    [Fact]
    public void An_archive_that_lists_more_entries_than_a_bid_could_have_is_refused_and_one_at_the_limit_is_not()
    {
        // Folders count as entries too: 200 files and 200 folders are the most.
        var files = Enumerable.Range(1, DocumentInspector.MaxArchiveFiles).Select(number => ($"f{number}.pdf", Pdf));
        var folders = Enumerable.Range(1, DocumentInspector.MaxArchiveEntries - DocumentInspector.MaxArchiveFiles).Select(number => ($"d{number}/", Array.Empty<byte>()));
        Judge(Zip([.. files, .. folders])).ShouldBe("application/zip");
        Judge(Zip([.. files, .. folders, ("one-more/", [])])).ShouldBeNull();

        // A list longer than any archive's could be is refused before it is read; where archives are not allowed it is judged as it always was.
        var endless = Zip([("bid.pdf", Pdf), .. Enumerable.Range(1, DocumentInspector.MaxListedEntries + 1).Select(number => ($"d{number}/", Array.Empty<byte>()))]);
        Judge(endless).ShouldBeNull();
        Judge(endless, allowArchives: false).ShouldBeNull();

        // An Office file is an archive too, with as many parts as it needs: the limit of a bid's archive is not its limit.
        Judge(Office("xl/workbook.xml", [.. Enumerable.Range(1, 500).Select(number => $"xl/worksheets/sheet{number}.xml")]), "book.xlsx")
            .ShouldBe("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    [Fact]
    public void A_file_that_unpacks_to_less_than_the_archive_says_it_does_is_refused()
    {
        var archive = Zip(("bid.pdf", Pdf));
        Judge(archive).ShouldBe("application/zip");

        // The size an entry says it unpacks to is the 24th byte of its entry in the central directory.
        var claimed = archive.ToArray();
        var patched = 0;
        for (var at = 0; at + 28 < claimed.Length; at++)
        {
            if (claimed[at] == 0x50 && claimed[at + 1] == 0x4B && claimed[at + 2] == 0x01 && claimed[at + 3] == 0x02)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(claimed.AsSpan(at + 24), (uint)Pdf.Length + 100);
                patched++;
                break;
            }
        }

        patched.ShouldBe(1);
        Judge(claimed).ShouldBeNull();
    }

    [Fact]
    public void An_encrypted_file_in_an_archive_refuses_it()
    {
        var archive = Zip(("bid.pdf", Pdf), ("secret.pdf", Pdf));
        Judge(archive).ShouldBe("application/zip");

        // The bit that says a file is encrypted is the first of the flags of its entry in the central directory.
        var flagged = archive.ToArray();
        var marked = 0;
        for (var at = 0; at + 10 < flagged.Length; at++)
        {
            if (flagged[at] == 0x50 && flagged[at + 1] == 0x4B && flagged[at + 2] == 0x01 && flagged[at + 3] == 0x02)
            {
                flagged[at + 8] |= 0x01;
                marked++;
                break;
            }
        }

        marked.ShouldBe(1);
        Judge(flagged).ShouldBeNull();
    }

    [Fact]
    public void An_archive_of_too_many_files_is_refused_and_one_at_the_limit_is_not()
    {
        Judge(Zip([.. Enumerable.Range(1, DocumentInspector.MaxArchiveFiles).Select(number => ($"f{number}.pdf", Pdf))])).ShouldBe("application/zip");
        Judge(Zip([.. Enumerable.Range(1, DocumentInspector.MaxArchiveFiles + 1).Select(number => ($"f{number}.pdf", Pdf))])).ShouldBeNull();
    }

    [Fact]
    public void A_file_that_unpacks_larger_than_the_limit_refuses_the_archive_however_small_the_archive_is()
    {
        // 51 MB of zeros packs into a few kilobytes: it is what it unpacks to that counts.
        var bomb = new byte[(int)(DocumentInspector.MaxArchiveFileBytes + 1024 * 1024)];
        var archive = Zip(("big.pdf", bomb));

        archive.Length.ShouldBeLessThan(200_000);
        Judge(archive).ShouldBeNull();
    }

    [Fact]
    public void Files_that_are_each_within_the_limit_but_come_to_more_than_the_archive_can_hold_refuse_it()
    {
        // A PDF padded with zeros packs into a few kilobytes: 40 MB each, two are within the 100 MB an archive can hold unpacked and three are not.
        static byte[] Padded(int size)
        {
            var bytes = new byte[size];
            "%PDF-1.4\n"u8.CopyTo(bytes);
            "\n%%EOF\n"u8.CopyTo(bytes.AsSpan(size - 8));
            return bytes;
        }

        var forty = 40 * 1024 * 1024;
        Judge(Zip(("a.pdf", Padded(forty)), ("b.pdf", Padded(forty)))).ShouldBe("application/zip");
        Judge(Zip(("a.pdf", Padded(forty)), ("b.pdf", Padded(forty)), ("c.pdf", Padded(forty)))).ShouldBeNull();
    }

    [Fact]
    public void An_archive_that_does_not_read_is_not_an_archive()
    {
        var archive = Zip(("bid.pdf", Pdf));

        Judge(archive[..(archive.Length - 10)]).ShouldBeNull("its end is missing");
        Judge([0x50, 0x4B, 0x03, 0x04, 1, 2, 3]).ShouldBeNull();
        Judge([]).ShouldBeNull();
    }
}
