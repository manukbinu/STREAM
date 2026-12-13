namespace CompanyERP.Administration.Domain.Operations.Reading;

/// <summary>The layouts that are read by rules, in the order they are tried.</summary>
public static class RfqLayoutReaders
{
    public static IReadOnlyList<IRfqLayoutReader> BuiltIn { get; } = [new SapRfqFormReader(), new SapAribaBidSheetReader()];

    /// <returns>The reader for this document, or null if no built-in rule knows its layout.</returns>
    public static IRfqLayoutReader? For(SourceDocument document) => BuiltIn.FirstOrDefault(reader => reader.Recognizes(document));
}
