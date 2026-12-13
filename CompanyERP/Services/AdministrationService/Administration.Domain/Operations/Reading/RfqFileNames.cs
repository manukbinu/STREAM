using CompanyERP.Administration.Domain.Procurement;

namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>What a customer's own name for a file says about the RFQ in it. Customers name their files <c>RFQ 6000158172</c>, or <c>RFQ 6000158172-TRANSFORMERS - RFQ</c>: the number, and what it is about.</summary>
public static class RfqFileNames
{
    /// <returns>The RFQ number the name carries, and the title after it, either of which may be missing.</returns>
    public static (string? Number, string? Title) Parse(string? fileName)
    {
        var name = ProcurementText.Tidy(Path.GetFileNameWithoutExtension(fileName ?? string.Empty));
        if (name is null || SapPatterns.FileName().Match(name) is not { Success: true } match)
        {
            return (null, null);
        }

        var title = ProcurementText.Tidy(match.Groups["rest"].Success ? match.Groups["rest"].Value : null)?.Trim(' ', '-', '_', '.');
        if (title is not null && title.EndsWith("RFQ", StringComparison.OrdinalIgnoreCase))
        {
            // "TRANSFORMERS - RFQ": the last word says what kind of file it is.
            title = ProcurementText.Tidy(title[..^3])?.Trim(' ', '-', '_', '.');
        }

        return (match.Groups["number"].Value, string.IsNullOrEmpty(title) ? null : title);
    }
}
