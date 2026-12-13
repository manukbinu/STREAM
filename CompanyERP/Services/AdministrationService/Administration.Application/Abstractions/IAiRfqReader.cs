using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>One of a customer's files, as the AI reader is given it: the bytes the person uploaded (a PDF goes to the service as a document) and what the server itself took out of it (an Excel sheet goes as text).</summary>
public sealed record AiSourceFile(string FileName, string ContentType, byte[] Content, SourceDocument Document)
{
    // The customer's file never reaches a log through the record being written as text.
    public override string ToString() => $"{nameof(AiSourceFile)} ({Content.Length} bytes)";
}

/// <summary>What the AI reader made of the files, and what that cost.</summary>
public sealed record AiReadResult(RfqReading Reading, string Model, int InputTokens, int OutputTokens);

/// <summary>
/// Reads a customer's file whose layout no built-in reader knows, with an AI service (docs/adr/0051). It exists only when a key is configured; without one <see cref="IsConfigured"/> is false and nothing
/// changes. The files leave the server for this one call and for no other purpose. A failure to read is a failed result with words a person can act on, never an exception.
/// </summary>
public interface IAiRfqReader
{
    bool IsConfigured { get; }

    Task<Result<AiReadResult>> ReadAsync(IReadOnlyList<AiSourceFile> files, CancellationToken cancellationToken);
}
