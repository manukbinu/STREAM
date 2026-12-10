using CompanyERP.Administration.Domain.Media;

namespace CompanyERP.Administration.Tests.Media;

/// <summary>The small rules of an uploaded image: its checksum algorithm, what it is for, and how its name is tidied.</summary>
public sealed class MediaRulesTests
{
    // ---- the checksum of a PNG chunk ---------------------------------------------------------------------------------------------

    [Fact]
    public void The_CRC_of_the_standard_check_text_is_the_standard_check_value()
    {
        Crc32.Compute("123456789"u8).ShouldBe(0xCBF43926u);
    }

    [Fact]
    public void The_CRC_of_nothing_is_zero_and_of_a_known_chunk_is_what_the_PNG_specification_says()
    {
        Crc32.Compute([]).ShouldBe(0u);

        // The IEND chunk of every PNG: its type and no data. Its CRC is the well-known AE 42 60 82.
        Crc32.Compute("IEND"u8).ShouldBe(0xAE426082u);
    }

    // ---- what an image is for ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_logo_is_at_most_five_mebibytes_and_two_thousand_and_forty_eight_pixels_a_side()
    {
        MediaPurposes.TryGet("login-logo", out var logo).ShouldBeTrue();

        logo!.MaxBytes.ShouldBe(5_242_880);
        logo.MaxSide.ShouldBe(2048);
        logo.Name.ShouldBe("login logo");
    }

    [Fact]
    public void A_background_is_at_most_five_mebibytes_and_four_thousand_and_ninety_six_pixels_a_side()
    {
        MediaPurposes.TryGet("login-background", out var background).ShouldBeTrue();

        background!.MaxBytes.ShouldBe(5_242_880);
        background.MaxSide.ShouldBe(4096);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Login-Logo")]
    [InlineData("login-logo ")]
    [InlineData("favicon")]
    [InlineData("../login-logo")]
    public void A_purpose_that_is_not_listed_exactly_is_not_a_purpose(string? code)
    {
        MediaPurposes.TryGet(code, out _).ShouldBeFalse();
    }

    // ---- the name a file is shown under ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("logo.png", "logo.png")]
    [InlineData("  Acme Logo (final).png  ", "Acme Logo (final).png")]
    [InlineData("C:\\Users\\ada\\Pictures\\logo.png", "logo.png")]
    [InlineData("/home/ada/logo.png", "logo.png")]
    [InlineData("..\\..\\..\\etc\\passwd", "passwd")]
    [InlineData("../../evil.png", "evil.png")]
    [InlineData("a<script>b.png", "a_script_b.png")]
    [InlineData("what?.png", "what_.png")]
    [InlineData("pipe|name\".png", "pipe_name_.png")]
    [InlineData("tab\there.png", "tabhere.png")]
    [InlineData("new\nline.png", "newline.png")]
    [InlineData("null\0byte.png", "nullbyte.png")]
    [InlineData("...", "image")]
    [InlineData("", "image")]
    [InlineData("   ", "image")]
    [InlineData("/", "image")]
    [InlineData(null, "image")]
    [InlineData(".hidden", "hidden")]
    [InlineData("photo.", "photo")]
    public void A_file_name_is_tidied_to_something_that_is_safe_to_show(string? name, string expected)
    {
        MediaFileNames.Sanitize(name).ShouldBe(expected);
    }

    [Fact]
    public void A_long_file_name_is_cut_and_never_in_the_middle_of_a_character()
    {
        MediaFileNames.Sanitize(new string('a', 500) + ".png").Length.ShouldBe(MediaFileNames.MaxLength);

        // 99 letters and then a character outside the Basic Multilingual Plane, which takes two UTF-16 units: cutting at 100 would leave half of it.
        var cut = MediaFileNames.Sanitize(new string('b', 99) + "\U0001F600.png");
        cut.ShouldBe(new string('b', 99));
        char.IsHighSurrogate(cut[^1]).ShouldBeFalse();
    }

    [Fact]
    public void A_new_asset_is_tidied_when_it_is_made_so_the_row_never_holds_what_the_client_sent()
    {
        var asset = MediaAsset.Create("login-logo", "..\\..\\x<y>.png", "image/png", 10, new string('a', 64), 2, 2, new string('b', 32));

        asset.FileName.ShouldBe("x_y_.png");
        asset.AuditLabel.ShouldBe("x_y_.png");
    }
}
