namespace CompanyERP.Administration.Domain.Media;

/// <summary>
/// The CRC-32 of the ZIP and PNG formats (polynomial 0xEDB88320, reflected, initial value and final xor 0xFFFFFFFF). A PNG file states the CRC of every chunk, and checking them is
/// how a file that was cut, or edited by hand, is told from one that was written whole. No package: the whole algorithm is the table and the loop.
/// </summary>
public static class Crc32
{
    private static readonly uint[] Table = BuildTable();

    /// <summary>The CRC-32 of the bytes. The standard check value is <c>Compute("123456789"u8) == 0xCBF43926</c>.</summary>
    public static uint Compute(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;

        foreach (var value in data)
        {
            crc = Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static uint[] BuildTable()
    {
        var table = new uint[256];

        for (uint index = 0; index < table.Length; index++)
        {
            var entry = index;
            for (var bit = 0; bit < 8; bit++)
            {
                entry = (entry & 1) != 0 ? 0xEDB88320u ^ (entry >> 1) : entry >> 1;
            }

            table[index] = entry;
        }

        return table;
    }
}
