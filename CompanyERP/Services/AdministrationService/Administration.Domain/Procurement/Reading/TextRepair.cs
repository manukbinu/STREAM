using System.Text;

namespace CompanyERP.Administration.Domain.Procurement.Reading;

/// <summary>
/// Mends the text of a customer's sheet that was damaged on its way through other systems: text that is UTF-8 and was read as Windows-1252 and saved again ("COMPRESSORS â€“ OTHER" for
/// "COMPRESSORS – OTHER", "SÃ©curitÃ©" for "Sécurité", "OVA Â® CHEM" for "OVA ® CHEM"). It undoes that where the damage is plain to see and nowhere else: the text is turned back into the
/// bytes Windows-1252 gives its characters and read as UTF-8, and the result is used only when every one of its characters was explained that way. Text that was never damaged ("Müller",
/// "é") does not read as UTF-8 and comes back exactly as it was. Where the character itself was lost before the damage ("ï¿½", which is the replacement character read the same way),
/// nothing can bring it back, so a question mark takes its place and the caller is told.
/// </summary>
/// <remarks>
/// The code page is written out here, not asked of the platform: the domain does not depend on code-page providers, and what the result is must not depend on the machine it runs on.
/// </remarks>
public static class TextRepair
{
    private const char Replacement = '�';

    /// <summary>The characters Windows-1252 has at the bytes 0x80 to 0x9F, in order. The five bytes it leaves undefined are the control characters of the same number.</summary>
    private static readonly char[] HighBlock =
    [
        '€', '\u0081', '‚', 'ƒ', '„', '…', '†', '‡',
        'ˆ', '‰', 'Š', '‹', 'Œ', '\u008D', 'Ž', '\u008F',
        '\u0090', '‘', '’', '“', '”', '•', '–', '—',
        '˜', '™', 'š', '›', 'œ', '\u009D', 'ž', 'Ÿ',
    ];

    /// <summary>
    /// The text mended, and whether a character was found to be lost. Each run of lost characters (the replacement character, or what it turns into when it is read as Windows-1252)
    /// becomes one question mark. Text with nothing to mend is returned as it is. Nothing (null) is the empty text.
    /// </summary>
    public static (string Text, bool Lost) Repair(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return (string.Empty, false);
        }

        // Plain ASCII has nothing to mend, and nearly all of a sheet is that.
        if (!text.AsSpan().ContainsAnyExceptInRange('\0', '\u007F'))
        {
            return (text, false);
        }

        var withoutLoss = ReplaceLostCharacters(text, out var lost);
        return (ReadAsUtf8(withoutLoss) ?? withoutLoss, lost);
    }

    /// <summary>The text with each run of lost characters as one question mark. Both forms of a lost character are looked for: the replacement character itself and "ï¿½".</summary>
    private static string ReplaceLostCharacters(string text, out bool lost)
    {
        lost = false;
        var result = new StringBuilder(text.Length);
        var inGap = false;
        var index = 0;

        while (index < text.Length)
        {
            var length = LostLengthAt(text, index);
            if (length == 0)
            {
                inGap = false;
                result.Append(text[index]);
                index++;
                continue;
            }

            lost = true;
            if (!inGap)
            {
                result.Append('?');
                inGap = true;
            }

            index += length;
        }

        return lost ? result.ToString() : text;
    }

    /// <summary>The length of the lost character that starts at <paramref name="index"/> (1 for the replacement character, 3 for "ï¿½"); 0 when none does.</summary>
    private static int LostLengthAt(string text, int index)
    {
        if (text[index] == Replacement)
        {
            return 1;
        }

        return text[index] == 'ï' && index + 2 < text.Length && text[index + 1] == '¿' && text[index + 2] == '½' ? 3 : 0;
    }

    /// <summary>
    /// The text read as UTF-8 written in Windows-1252, or null when it cannot be: when a character has no byte there, or a byte is not part of a well-formed sequence. Nothing is repaired
    /// unless all of it can be, and null is also what a text that comes out unchanged answers.
    /// </summary>
    private static string? ReadAsUtf8(string text)
    {
        var result = new StringBuilder(text.Length);
        var changed = false;
        var index = 0;

        while (index < text.Length)
        {
            var character = text[index];
            if (character < '\u0080')
            {
                result.Append(character);
                index++;
                continue;
            }

            var length = Decode(text, index, out var scalar);
            if (length == 0)
            {
                return null;
            }

            changed = true;
            result.Append(new Rune(scalar));
            index += length;
        }

        return changed ? result.ToString() : null;
    }

    /// <summary>
    /// The length of the UTF-8 sequence (in characters of the text) that starts at <paramref name="index"/> when each character is read as the Windows-1252 byte it stands for, and the
    /// character it is; 0 when no well-formed sequence starts there. Overlong forms, surrogates and what is past U+10FFFF are not sequences.
    /// </summary>
    private static int Decode(string text, int index, out int scalar)
    {
        scalar = 0;
        var lead = ByteOf(text[index]);

        int length;
        int bits;
        if (lead is >= 0xC2 and <= 0xDF)
        {
            length = 2;
            bits = lead & 0x1F;
        }
        else if (lead is >= 0xE0 and <= 0xEF)
        {
            length = 3;
            bits = lead & 0x0F;
        }
        else if (lead is >= 0xF0 and <= 0xF4)
        {
            length = 4;
            bits = lead & 0x07;
        }
        else
        {
            return 0;
        }

        if (index + length > text.Length)
        {
            return 0;
        }

        for (var next = 1; next < length; next++)
        {
            var continuation = ByteOf(text[index + next]);
            if (continuation is < 0x80 or > 0xBF)
            {
                return 0;
            }

            bits = (bits << 6) | (continuation & 0x3F);
        }

        var wellFormed = length switch
        {
            2 => true,
            3 => bits >= 0x800 && bits is not (>= 0xD800 and <= 0xDFFF),
            _ => bits is >= 0x10000 and <= 0x10FFFF,
        };

        if (!wellFormed)
        {
            return 0;
        }

        scalar = bits;
        return length;
    }

    /// <summary>
    /// The byte a character stands for in Windows-1252, or -1 when it stands for none. ASCII and the characters U+00A0 to U+00FF are their own byte; so are the control characters U+0080 to
    /// U+009F, which covers the bytes Windows-1252 leaves undefined (U+009D is the byte 0x9D); the rest of the block 0x80 to 0x9F is the table.
    /// </summary>
    private static int ByteOf(char character)
    {
        if (character <= 'ÿ')
        {
            return character;
        }

        var index = Array.IndexOf(HighBlock, character);
        return index < 0 ? -1 : 0x80 + index;
    }
}
