using System.Buffers.Binary;
using CompanyERP.Administration.Domain.Media;
using CompanyERP.Administration.Tests.Support;

namespace CompanyERP.Administration.Tests.Media;

/// <summary>
/// What the platform makes of an uploaded file, from its bytes: which kind of image it is and how many pixels, or why it is not one. The valid files are real ones, written by other software;
/// the hostile ones are made from them. Every check here is about the bytes alone: the inspector is never given a name or a declared type, so it cannot be fooled by them.
/// </summary>
public sealed class ImageInspectorTests
{
    private static void ShouldBeImage(byte[] bytes, ImageFormat format, int width, int height)
    {
        var inspection = ImageInspector.Inspect(bytes);

        inspection.Problem.ShouldBeNull();
        inspection.Info.ShouldBe(new ImageInfo(format, width, height));
    }

    private static void ShouldBeRefused(byte[] bytes, ImageProblem problem)
    {
        var inspection = ImageInspector.Inspect(bytes);

        inspection.IsImage.ShouldBeFalse();
        inspection.Problem.ShouldBe(problem);
    }

    private static void ShouldBeRefused(byte[] bytes, params ImageProblem[] anyOf)
    {
        var inspection = ImageInspector.Inspect(bytes);

        inspection.IsImage.ShouldBeFalse();
        anyOf.ShouldContain(inspection.Problem!.Value);
    }

    // ---- what is accepted -----------------------------------------------------------------------------------------------------

    [Fact]
    public void A_real_PNG_is_a_PNG_with_the_size_its_header_says()
    {
        ShouldBeImage(ImageSamples.Png(), ImageFormat.Png, 16, 8);
        ImageInspector.Inspect(ImageSamples.Png()).Info!.Value.ContentType.ShouldBe("image/png");
    }

    [Fact]
    public void A_real_JPEG_with_its_EXIF_and_editor_segments_is_a_JPEG_with_the_size_its_frame_header_says()
    {
        ShouldBeImage(ImageSamples.Jpeg(), ImageFormat.Jpeg, 16, 8);
        ImageInspector.Inspect(ImageSamples.Jpeg()).Info!.Value.ContentType.ShouldBe("image/jpeg");
    }

    [Fact]
    public void A_lossy_a_lossless_and_an_extended_WebP_are_each_a_WebP_with_their_size()
    {
        ShouldBeImage(ImageSamples.WebPLossy(), ImageFormat.WebP, 1, 1);
        ShouldBeImage(ImageSamples.WebPLossless(), ImageFormat.WebP, 1, 1);
        ShouldBeImage(ImageSamples.WebPExtended(), ImageFormat.WebP, 1, 1);
        ImageInspector.Inspect(ImageSamples.WebPLossy()).Info!.Value.ContentType.ShouldBe("image/webp");
    }

    [Theory]
    [InlineData(1u, 1u)]
    [InlineData(1024u, 1024u)]
    [InlineData(4096u, 4096u)]
    [InlineData(65535u, 65535u)]
    [InlineData(2147483647u, 2147483647u)]
    public void A_PNG_that_announces_a_huge_picture_is_still_read_for_its_size_which_is_the_purposes_to_judge(uint width, uint height)
    {
        // A "decompression bomb": a few dozen bytes that say the picture is gigapixels. The inspector reports the size from the header, without decoding anything, so the limit can refuse it.
        ShouldBeImage(ImageSamples.PngOf(width, height), ImageFormat.Png, (int)width, (int)height);
    }

    [Fact]
    public void A_JPEG_that_announces_a_huge_picture_is_read_for_its_size_without_decoding_anything()
    {
        ShouldBeImage(ImageSamples.JpegWithSize(ImageSamples.Jpeg(), 65535, 65535), ImageFormat.Jpeg, 65535, 65535);
    }

    [Fact]
    public void A_lossless_WebP_that_announces_the_biggest_picture_its_format_has_is_read_for_its_size()
    {
        var bytes = (byte[])ImageSamples.WebPLossless().Clone();

        // 14 bits of width less one and 14 of height less one, after the signature byte, in the first four bytes of the picture's data.
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(21), 0x3FFF | (0x3FFFu << 14));

        ShouldBeImage(bytes, ImageFormat.WebP, 16384, 16384);
    }

    // ---- what follows the end of the picture is not part of it ------------------------------------------------------------------

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<?php system($_GET['c']); ?>")]
    [InlineData("MZ\0\0 not a program")]
    public void A_PNG_with_bytes_after_its_end_chunk_is_accepted_and_is_the_same_picture(string tail)
    {
        ShouldBeImage(ImageSamples.Concat(ImageSamples.Png(), ImageSamples.Text(tail)), ImageFormat.Png, 16, 8);
    }

    [Fact]
    public void A_JPEG_with_bytes_after_its_end_marker_is_accepted_and_is_the_same_picture()
    {
        ShouldBeImage(ImageSamples.Concat(ImageSamples.Jpeg(), ImageSamples.Text("<script>alert(1)</script>")), ImageFormat.Jpeg, 16, 8);
    }

    [Fact]
    public void A_WebP_with_bytes_after_its_RIFF_size_is_accepted_and_is_the_same_picture()
    {
        ShouldBeImage(ImageSamples.Concat(ImageSamples.WebPLossless(), ImageSamples.Text("<script>alert(1)</script>")), ImageFormat.WebP, 1, 1);
    }

    [Fact]
    public void Text_inside_a_chunk_or_a_segment_the_picture_does_not_need_is_just_data_and_the_file_is_accepted()
    {
        ShouldBeImage(ImageSamples.PngOf(4, 4, ImageSamples.PngChunk("tEXt", ImageSamples.Text("Comment\0<script>alert(1)</script>"))), ImageFormat.Png, 4, 4);

        // A comment segment (0xFF 0xFE) with a script in it, right after the start marker of the real JPEG.
        var comment = ImageSamples.Text("<script>alert(1)</script>");
        var segment = new byte[4 + comment.Length];
        segment[0] = 0xFF;
        segment[1] = 0xFE;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(2 + comment.Length));
        comment.CopyTo(segment, 4);
        var jpeg = ImageSamples.Jpeg();
        ShouldBeImage(ImageSamples.Concat(jpeg[..2], segment, jpeg[2..]), ImageFormat.Jpeg, 16, 8);
    }

    // ---- what is not an image ------------------------------------------------------------------------------------------------

    [Fact]
    public void Nothing_is_not_an_image()
    {
        ShouldBeRefused([], ImageProblem.Empty);
    }

    [Theory]
    [InlineData("hello, this is a text file that somebody named logo.png")]
    [InlineData("<html><body><script>alert(1)</script></body></html>")]
    [InlineData("<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("%PDF-1.7 not an image")]
    [InlineData("PK\u0003\u0004 not an image")]
    [InlineData("BM not an image")]
    [InlineData("#!/bin/sh\nrm -rf /\n")]
    public void A_file_that_is_none_of_the_three_formats_is_refused_whatever_it_was_called(string content)
    {
        ShouldBeRefused(ImageSamples.Text(content), ImageProblem.UnsupportedFormat);
    }

    [Fact]
    public void A_GIF_is_refused_it_may_animate_and_is_not_one_of_the_three()
    {
        ShouldBeRefused(ImageSamples.Gif(), ImageProblem.UnsupportedFormat);
    }

    [Fact]
    public void An_SVG_with_a_script_is_refused()
    {
        ShouldBeRefused(ImageSamples.SvgWithScript(), ImageProblem.UnsupportedFormat);
    }

    [Fact]
    public void A_GIF_that_is_also_a_script_the_classic_polyglot_is_refused_for_what_it_starts_with()
    {
        ShouldBeRefused(ImageSamples.Text("GIF89a/*\0\0\0\0*/=1;alert(document.cookie);"), ImageProblem.UnsupportedFormat);
    }

    [Fact]
    public void A_RIFF_file_that_is_not_a_WebP_is_refused()
    {
        var wave = ImageSamples.Concat("RIFF"u8.ToArray(), [0x24, 0x00, 0x00, 0x00], "WAVEfmt "u8.ToArray(), new byte[28]);

        ShouldBeRefused(wave, ImageProblem.UnsupportedFormat);
    }

    // ---- files that start as images and are not whole -------------------------------------------------------------------------------

    [Fact]
    public void Every_cut_of_a_PNG_short_of_its_end_is_refused_and_the_whole_file_is_not()
    {
        var png = ImageSamples.Png();

        for (var length = 0; length < png.Length; length++)
        {
            ImageInspector.Inspect(ImageSamples.Prefix(png, length)).IsImage.ShouldBeFalse($"a PNG cut after {length} of {png.Length} bytes");
        }

        ImageInspector.Inspect(png).IsImage.ShouldBeTrue();
    }

    [Fact]
    public void Every_cut_of_a_JPEG_short_of_its_end_marker_is_refused_and_the_whole_file_is_not()
    {
        var jpeg = ImageSamples.Jpeg();

        for (var length = 0; length < jpeg.Length; length++)
        {
            ImageInspector.Inspect(ImageSamples.Prefix(jpeg, length)).IsImage.ShouldBeFalse($"a JPEG cut after {length} of {jpeg.Length} bytes");
        }

        ImageInspector.Inspect(jpeg).IsImage.ShouldBeTrue();
    }

    [Theory]
    [InlineData("lossy")]
    [InlineData("lossless")]
    [InlineData("extended")]
    public void Every_cut_of_a_WebP_short_of_the_size_its_RIFF_header_says_is_refused_and_the_whole_file_is_not(string kind)
    {
        var webp = kind switch
        {
            "lossy" => ImageSamples.WebPLossy(),
            "lossless" => ImageSamples.WebPLossless(),
            _ => ImageSamples.WebPExtended(),
        };

        for (var length = 0; length < webp.Length; length++)
        {
            ImageInspector.Inspect(ImageSamples.Prefix(webp, length)).IsImage.ShouldBeFalse($"a {kind} WebP cut after {length} of {webp.Length} bytes");
        }

        ImageInspector.Inspect(webp).IsImage.ShouldBeTrue();
    }

    [Fact]
    public void A_truncated_PNG_is_called_truncated()
    {
        var png = ImageSamples.Png();

        ShouldBeRefused(ImageSamples.Prefix(png, png.Length / 2), ImageProblem.Truncated);
        ShouldBeRefused(ImageSamples.Prefix(png, png.Length - 12), ImageProblem.Truncated);
        ShouldBeRefused(ImageSamples.PngSignature, ImageProblem.Truncated);
    }

    [Fact]
    public void A_truncated_JPEG_is_called_truncated()
    {
        var jpeg = ImageSamples.Jpeg();

        ShouldBeRefused(ImageSamples.Prefix(jpeg, jpeg.Length / 2), ImageProblem.Truncated);
        ShouldBeRefused(ImageSamples.Prefix(jpeg, jpeg.Length - 2), ImageProblem.Truncated);
    }

    [Fact]
    public void A_WebP_whose_RIFF_header_promises_more_than_the_file_has_is_called_truncated()
    {
        var webp = ImageSamples.WebPLossless();

        ShouldBeRefused(ImageSamples.Prefix(webp, webp.Length - 1), ImageProblem.Truncated);
    }

    // ---- files that start as images and are broken or are something else dressed as one ----------------------------------------------

    [Fact]
    public void A_PNG_signature_followed_by_a_page_is_not_a_PNG()
    {
        // A polyglot attempt: the first eight bytes of a PNG, then what a browser would run if it ever took the file for a page.
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.Text("<html><script>alert(1)</script></html>")), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.Text("<script>alert(1)</script>"), new byte[64]), ImageProblem.Corrupt);
    }

    [Fact]
    public void A_JPEG_start_followed_by_a_page_is_not_a_JPEG()
    {
        ShouldBeRefused(ImageSamples.Concat([0xFF, 0xD8, 0xFF], ImageSamples.Text("<html><script>alert(1)</script></html>")), ImageProblem.Corrupt, ImageProblem.Truncated);
        ShouldBeRefused(ImageSamples.Concat([0xFF, 0xD8], ImageSamples.Text("<script>alert(1)</script>")), ImageProblem.Corrupt, ImageProblem.Truncated);
    }

    [Fact]
    public void A_WebP_header_followed_by_a_page_is_not_a_WebP()
    {
        var header = ImageSamples.Concat("RIFF"u8.ToArray(), [0x40, 0x00, 0x00, 0x00], "WEBP"u8.ToArray());

        ShouldBeRefused(ImageSamples.Concat(header, ImageSamples.Text("<html><script>alert(1)</script></html>"), new byte[64]), ImageProblem.Corrupt, ImageProblem.Truncated);
    }

    [Fact]
    public void A_PNG_with_one_changed_byte_in_a_chunk_is_refused_by_its_checksum()
    {
        var png = ImageSamples.Png();

        // The header's width, and the middle of the picture's data: each chunk's CRC says it is not what was written.
        ShouldBeRefused(ImageSamples.With(png, 19, (byte)(png[19] ^ 0x01)), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.With(png, png.Length / 2, (byte)(png[png.Length / 2] ^ 0xFF)), ImageProblem.Corrupt);
    }

    [Fact]
    public void A_PNG_chunk_whose_checksum_is_wrong_is_refused()
    {
        var bad = ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngChunk("IHDR", new byte[13], crcDelta: 1));

        ShouldBeRefused(bad, ImageProblem.Corrupt);
    }

    [Fact]
    public void A_PNG_with_a_header_that_cannot_be_is_refused()
    {
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(0, 5), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(5, 0), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.PngOf(0x80000000u, 1), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(5, 5, depth: 7), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(5, 5, depth: 16, colourType: 3), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(5, 5, colourType: 5), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(5, 5, compression: 1), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(5, 5, filter: 1), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(5, 5, interlace: 2), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
    }

    [Fact]
    public void A_PNG_whose_first_chunk_is_not_the_header_is_refused()
    {
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngChunk("tEXt", [1, 2, 3]), ImageSamples.PngHeader(2, 2), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2), ImageSamples.PngHeader(2, 2), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
    }

    [Fact]
    public void A_PNG_with_no_picture_data_or_an_end_that_holds_something_or_data_in_two_runs_is_refused()
    {
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [9])), ImageProblem.Corrupt);
        ShouldBeRefused(
            ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("tEXt", [1]), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])),
            ImageProblem.Corrupt);
    }

    [Fact]
    public void A_PNG_that_never_ends_is_called_truncated_and_one_with_a_chunk_that_the_format_does_not_define_but_requires_is_corrupt()
    {
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2), ImageSamples.PngChunk("IDAT", [1])), ImageProblem.Truncated);
        ShouldBeRefused(ImageSamples.PngOf(2, 2, ImageSamples.PngChunk("ABCD", [1, 2, 3])), ImageProblem.Corrupt);

        // The same chunk with a lower-case first letter is ancillary: a decoder may ignore it.
        ShouldBeImage(ImageSamples.PngOf(2, 2, ImageSamples.PngChunk("abCD", [1, 2, 3])), ImageFormat.Png, 2, 2);
    }

    [Fact]
    public void A_PNG_that_needs_a_palette_has_one_and_one_that_does_not_has_none()
    {
        var palette = ImageSamples.PngChunk("PLTE", [255, 0, 0, 0, 255, 0]);

        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2, depth: 8, colourType: 3), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeImage(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2, depth: 8, colourType: 3), palette, ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageFormat.Png, 2, 2);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2, depth: 8, colourType: 0), palette, ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2, depth: 8, colourType: 3), ImageSamples.PngChunk("PLTE", [1, 2, 3, 4]), ImageSamples.PngChunk("IDAT", [1]), ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.Concat(ImageSamples.PngSignature, ImageSamples.PngHeader(2, 2, depth: 8, colourType: 3), ImageSamples.PngChunk("IDAT", [1]), palette, ImageSamples.PngChunk("IEND", [])), ImageProblem.Corrupt);
    }

    [Fact]
    public void An_animated_PNG_is_refused()
    {
        ShouldBeRefused(ImageSamples.PngOf(2, 2, ImageSamples.PngChunk("acTL", new byte[8])), ImageProblem.Animated);
    }

    [Fact]
    public void A_JPEG_with_no_picture_in_it_is_refused()
    {
        ShouldBeRefused([0xFF, 0xD8, 0xFF, 0xD9], ImageProblem.Corrupt);
        ShouldBeRefused([0xFF, 0xD8, 0xFF, 0xFE, 0x00, 0x04, 0x41, 0x42, 0xFF, 0xD9], ImageProblem.Corrupt);
    }

    [Fact]
    public void A_JPEG_with_a_zero_size_or_a_frame_header_of_the_wrong_length_is_refused()
    {
        ShouldBeRefused(ImageSamples.JpegWithSize(ImageSamples.Jpeg(), 0, 8), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.JpegWithSize(ImageSamples.Jpeg(), 16, 0), ImageProblem.Corrupt);

        var jpeg = ImageSamples.Jpeg();
        var frame = ImageSamples.JpegMarkerAt(jpeg, 0xC0);
        ShouldBeRefused(ImageSamples.With(jpeg, frame + 9, 2), ImageProblem.Corrupt); // two components, but the segment holds three
        ShouldBeRefused(ImageSamples.With(jpeg, frame + 9, 5), ImageProblem.Corrupt, ImageProblem.Truncated);
    }

    [Fact]
    public void A_JPEG_of_a_kind_that_browsers_do_not_all_show_is_refused_for_that_reason()
    {
        var jpeg = ImageSamples.Jpeg();
        var frame = ImageSamples.JpegMarkerAt(jpeg, 0xC0);

        ShouldBeRefused(ImageSamples.With(jpeg, frame + 1, 0xC3), ImageProblem.UnsupportedEncoding); // lossless
        ShouldBeRefused(ImageSamples.With(jpeg, frame + 1, 0xC9), ImageProblem.UnsupportedEncoding); // arithmetic coding
        ShouldBeRefused(ImageSamples.With(jpeg, frame + 1, 0xC5), ImageProblem.UnsupportedEncoding); // hierarchical
        ShouldBeRefused(ImageSamples.With(jpeg, frame + 4, 12), ImageProblem.UnsupportedEncoding); // twelve bits to the sample

        // The progressive and the extended sequential kinds are what browsers show.
        ShouldBeImage(ImageSamples.With(jpeg, frame + 1, 0xC2), ImageFormat.Jpeg, 16, 8);
        ShouldBeImage(ImageSamples.With(jpeg, frame + 1, 0xC1), ImageFormat.Jpeg, 16, 8);
    }

    [Fact]
    public void A_JPEG_with_a_second_start_marker_or_a_scan_before_its_frame_header_is_refused()
    {
        var jpeg = ImageSamples.Jpeg();

        ShouldBeRefused(ImageSamples.Concat(jpeg[..2], [0xFF, 0xD8], jpeg[2..]), ImageProblem.Corrupt);

        // The frame header turned into a comment: the scan comes with no picture to scan.
        ShouldBeRefused(ImageSamples.With(jpeg, ImageSamples.JpegMarkerAt(jpeg, 0xC0) + 1, 0xFE), ImageProblem.Corrupt);
    }

    [Fact]
    public void A_WebP_that_is_an_animation_is_refused_whichever_way_it_says_so()
    {
        ShouldBeRefused(ImageSamples.WebPAnimated(), ImageProblem.Animated);

        // The animation flag alone, in a file that is otherwise a still extended one.
        var flagged = ImageSamples.With(ImageSamples.WebPExtended(), 20, (byte)(ImageSamples.WebPExtended()[20] | 0x02));
        ShouldBeRefused(flagged, ImageProblem.Animated);
    }

    [Fact]
    public void An_extended_WebP_whose_canvas_is_not_its_picture_or_that_has_no_picture_is_refused()
    {
        var extended = ImageSamples.WebPExtended();

        // The canvas width is the three bytes at 24 (width less one): the picture says 1, the canvas now says 2.
        ShouldBeRefused(ImageSamples.With(extended, 24, 1), ImageProblem.Corrupt);

        // The picture's chunk renamed to a chunk nobody asked for: there is a canvas and no picture in it.
        var unnamed = (byte[])extended.Clone();
        "XXXX"u8.CopyTo(unnamed.AsSpan(unnamed.AsSpan().IndexOf("VP8 "u8)));
        ShouldBeRefused(unnamed, ImageProblem.Corrupt);
    }

    [Fact]
    public void A_WebP_whose_picture_header_is_not_one_is_refused()
    {
        // The lossless signature byte (0x2F), and the lossy start code (9D 01 2A), changed.
        ShouldBeRefused(ImageSamples.With(ImageSamples.WebPLossless(), 20, 0x2E), ImageProblem.Corrupt);
        ShouldBeRefused(ImageSamples.With(ImageSamples.WebPLossy(), 23, 0x00), ImageProblem.Corrupt);
    }

    [Fact]
    public void Nothing_here_looks_at_a_name_so_a_picture_named_anything_is_the_picture_it_is_and_a_script_named_logo_png_is_not()
    {
        // The inspector has no way to be told a name. These are the two cases an extension check would get wrong.
        ShouldBeImage(ImageSamples.Png(), ImageFormat.Png, 16, 8);
        ShouldBeRefused(ImageSamples.Text("alert(document.cookie)"), ImageProblem.UnsupportedFormat);
    }

    [Fact]
    public void The_size_of_a_picture_that_is_not_one_cannot_be_made_up()
    {
        ImageInspection.Image(ImageFormat.Png, 0, 5).IsImage.ShouldBeFalse();
        ImageInspection.Image(ImageFormat.Png, 5, 0).IsImage.ShouldBeFalse();
        ImageInspection.Image(ImageFormat.Png, int.MaxValue + 1L, 5).IsImage.ShouldBeFalse();
        ImageInspection.Image(ImageFormat.Png, 5, 5).IsImage.ShouldBeTrue();
    }
}
