using System.Reflection;
using PdfSharp.Fonts;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>
/// The typeface of every PDF the service writes. PDFsharp has no fonts on a server, so it is given one: Noto Sans (SIL Open Font License 1.1), regular and bold, embedded in this assembly. Every family
/// name asked for is answered with it, so a document cannot end up in a font that is not there. It covers Latin, Greek and Cyrillic; a letter it does not have is drawn as its "missing" box.
/// </summary>
internal sealed class PdfFonts : IFontResolver
{
    public const string FamilyName = "Noto Sans";

    private const string Regular = "NotoSans-Regular";
    private const string Bold = "NotoSans-Bold";

    private static readonly Lock Gate = new();
    private static bool installed;

    private static readonly Lazy<byte[]> RegularBytes = new(() => Read("NotoSans-Regular.ttf"));
    private static readonly Lazy<byte[]> BoldBytes = new(() => Read("NotoSans-Bold.ttf"));

    /// <summary>Makes PDFsharp use these fonts. It is done once for the process, before the first document.</summary>
    public static void Install()
    {
        lock (Gate)
        {
            if (!installed)
            {
                GlobalFontSettings.FontResolver = new PdfFonts();
                installed = true;
            }
        }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) => new(isBold ? Bold : Regular);

    public byte[]? GetFont(string faceName) => faceName == Bold ? BoldBytes.Value : faceName == Regular ? RegularBytes.Value : null;

    private static byte[] Read(string name)
    {
        using var stream = typeof(PdfFonts).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"The font {name} is not part of the service.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
