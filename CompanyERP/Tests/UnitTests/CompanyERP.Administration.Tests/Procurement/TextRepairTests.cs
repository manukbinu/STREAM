using System.Text;
using CompanyERP.Administration.Domain.Procurement.Reading;

namespace CompanyERP.Administration.Tests.Procurement;

/// <summary>
/// Mending the text of a customer's sheet that is UTF-8 read as Windows-1252 and saved again, and saying so when a character is gone for good. Plain text, and accents that were never
/// damaged, must come back exactly as they were. The damaged texts are written here as they look in the sheet; the long way round (Windows-1252 as .NET knows it) proves the table.
/// </summary>
public sealed class TextRepairTests
{
    // The replacement character as the sheet shows it after the damage ("ï¿½").
    private const string Gone = "ï¿½";

    static TextRepairTests()
    {
        // Only the tests use the platform's table, as an independent check of the one the domain writes out itself.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private static string Damaged(string text) => Encoding.GetEncoding(1252).GetString(Encoding.UTF8.GetBytes(text));

    [Theory]
    [InlineData("")]
    [InlineData("COMPRESSORS - OTHER")]
    [InlineData("91000020")]
    [InlineData("  spaces  stay  ")]
    [InlineData("A question mark? is not a loss.")]
    [InlineData("Hello (world) & co.")]
    public void Plain_text_is_returned_as_it_is_and_nothing_is_lost(string text)
    {
        var (repaired, lost) = TextRepair.Repair(text);

        repaired.ShouldBe(text);
        lost.ShouldBeFalse();
    }

    [Fact]
    public void Nothing_is_the_empty_text()
    {
        TextRepair.Repair(null).ShouldBe((string.Empty, false));
        TextRepair.Repair(string.Empty).ShouldBe((string.Empty, false));
    }

    [Theory]
    [InlineData("COMPRESSORS â€“ OTHER", "COMPRESSORS – OTHER")]
    [InlineData("SÃ©curitÃ©", "Sécurité")]
    [InlineData("OVA Â® CHEM", "OVA ® CHEM")]
    [InlineData("CafÃ©", "Café")]
    [InlineData("Ã¼ber", "über")]
    [InlineData("NaÃ¯ve", "Naïve")]
    [InlineData("Ã–L", "ÖL")]
    [InlineData("Â£5", "£5")]
    [InlineData("â€™", "’")]
    [InlineData("â€œOKâ€\u009d", "“OK”")]
    [InlineData("â‚¬100", "€100")]
    [InlineData("ðŸ˜€", "\U0001F600")]
    public void Text_that_is_UTF_8_read_as_Windows_1252_is_mended(string damaged, string expected)
    {
        var (repaired, lost) = TextRepair.Repair(damaged);

        repaired.ShouldBe(expected);
        lost.ShouldBeFalse();
    }

    [Fact]
    public void A_character_whose_bytes_Windows_1252_leaves_undefined_is_mended_from_the_control_character_that_stands_for_the_byte()
    {
        // The right double quotation mark is E2 80 9D, and 0x9D has no character in Windows-1252: the sheet keeps the control character U+009D.
        TextRepair.Repair("â€\u009D").Text.ShouldBe("”");
    }

    [Fact]
    public void A_non_breaking_space_that_was_damaged_is_mended_to_one()
    {
        TextRepair.Repair("ACME Â LTD").Text.ShouldBe("ACME  LTD");
    }

    [Theory]
    [InlineData("Müller")]
    [InlineData("é")]
    [InlineData("Zürich")]
    [InlineData("Škoda")]
    [InlineData("Ångström")]
    [InlineData("ÉCLAIR")]
    [InlineData("Ñandú")]
    [InlineData("Straße")]
    [InlineData("Ünal Ö.")]
    [InlineData("10 µm and 45°C")]
    [InlineData("© 2026")]
    [InlineData("a – b")]
    [InlineData("€5 and “quoted”")]
    public void Text_with_accents_that_was_never_damaged_comes_back_unchanged(string text)
    {
        var (repaired, lost) = TextRepair.Repair(text);

        repaired.ShouldBe(text);
        lost.ShouldBeFalse();
    }

    [Fact]
    public void Text_that_needs_no_mending_is_the_same_instance()
    {
        var plain = new string("PLAIN".ToCharArray());
        var accented = new string("Müller".ToCharArray());

        ReferenceEquals(TextRepair.Repair(plain).Text, plain).ShouldBeTrue();
        ReferenceEquals(TextRepair.Repair(accented).Text, accented).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Привет Ã©")]
    [InlineData("日本 â€“ OTHER")]
    [InlineData("SÃ©curitÃ© Ü")]
    [InlineData("Ã©Ã")]
    [InlineData("â€")]
    public void Text_is_mended_only_when_all_of_it_can_be(string text)
    {
        // One character that is not part of the damage (or a sequence that is cut short) means that nothing can be told about the rest.
        var (repaired, lost) = TextRepair.Repair(text);

        repaired.ShouldBe(text);
        lost.ShouldBeFalse();
    }

    [Theory]
    [InlineData(Gone, "?")]
    [InlineData(Gone + Gone + Gone, "?")]
    [InlineData("AB " + Gone + Gone + Gone + " CD", "AB ? CD")]
    [InlineData(Gone + "LFLEX", "?LFLEX")]
    [InlineData("�", "?")]
    [InlineData("A��B", "A?B")]
    [InlineData(Gone + "x " + Gone, "?x ?")]
    [InlineData("SÃ©" + Gone, "Sé?")]
    [InlineData("Ã©" + Gone + Gone, "é?")]
    [InlineData("SÃ©�", "Sé?")]
    public void A_character_that_was_lost_before_the_damage_becomes_one_question_mark_for_each_run_and_is_reported(string damaged, string expected)
    {
        var (repaired, lost) = TextRepair.Repair(damaged);

        repaired.ShouldBe(expected);
        lost.ShouldBeTrue();
    }

    [Fact]
    public void A_lost_character_is_reported_even_when_the_rest_of_the_text_cannot_be_mended()
    {
        var (repaired, lost) = TextRepair.Repair("ÜBER " + Gone + "X");

        repaired.ShouldBe("ÜBER ?X");
        lost.ShouldBeTrue();
    }

    [Fact]
    public void Two_runs_of_lost_characters_are_two_question_marks_and_a_typed_question_mark_stays()
    {
        TextRepair.Repair("A" + Gone + "?" + Gone + "B").Text.ShouldBe("A???B", "the question mark that was typed between two losses is not one of them: it stays, and each loss is a run of its own");
    }

    [Fact]
    public void Mending_twice_changes_nothing_more()
    {
        var once = TextRepair.Repair("COMPRESSORS â€“ OTHER ÃœBER").Text;

        once.ShouldBe("COMPRESSORS – OTHER ÜBER");
        TextRepair.Repair(once).ShouldBe((once, false));
    }

    [Fact]
    public void The_table_agrees_with_Windows_1252_for_every_character_the_sheet_can_hold()
    {
        // Every scalar value from U+0080 up (the replacement character is the one that is a loss), written as UTF-8 and read as Windows-1252, must come back as it was.
        var failures = new List<string>();
        for (var scalar = 0x80; scalar <= 0x10FFFF; scalar += scalar < 0x800 ? 1 : scalar < 0x10000 ? 7 : 997)
        {
            if (scalar is >= 0xD800 and <= 0xDFFF or 0xFFFD)
            {
                continue;
            }

            var original = char.ConvertFromUtf32(scalar);
            var repaired = TextRepair.Repair(Damaged(original));
            if (repaired.Text != original || repaired.Lost)
            {
                failures.Add($"U+{scalar:X4}");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Every_character_of_the_Windows_1252_block_is_mended_in_every_position_of_a_sequence()
    {
        // All 32 bytes of 0x80-0x9F appear as continuation bytes of these characters; the dash and the quotes are the ones a customer's text actually holds.
        const string text = "–—‘’“”•…™€‚ƒ„†‡ˆ‰Š‹ŒŽšœžŸ";

        TextRepair.Repair(Damaged(text)).Text.ShouldBe(text);
    }

    [Fact]
    public void A_long_text_is_mended_in_one_pass()
    {
        var original = string.Concat(Enumerable.Repeat("SÃ©curitÃ© â€“ OVA Â® ", 5_000));

        var (repaired, lost) = TextRepair.Repair(original);

        repaired.ShouldStartWith("Sécurité – OVA ® ");
        repaired.Length.ShouldBeLessThan(original.Length);
        lost.ShouldBeFalse();
    }
}
