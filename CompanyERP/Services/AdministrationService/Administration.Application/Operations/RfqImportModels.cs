using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Operations;

/// <param name="Severity">One of <c>info</c> (done for the person), <c>check</c> (taken from a guess, a file name or a machine: look at it) and <c>warning</c> (missing, does not agree, or could not be matched).</param>
/// <param name="Line">The line the remark is about, from 1, or null if it is about the RFQ or the files as a whole.</param>
public sealed record RfqImportWarningDetail(string Code, string Severity, string Message, int? Line);

/// <summary>How a customer's files were read into an RFQ, and what the reading had to say about it.</summary>
/// <param name="Status">One of <c>reading</c>, <c>ready</c>, <c>unreadable</c> (no reader knows the layout: the RFQ has the files and no lines), <c>failed</c>.</param>
/// <param name="NeedsCheck">Something in the result is to be looked at before it is relied on, and has not been.</param>
public sealed record RfqImportDetail(
    long Id,
    string Status,
    long? RfqId,
    string? Reader,
    bool NeedsCheck,
    bool IsChecked,
    IReadOnlyList<RfqImportWarningDetail> Warnings,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>What the import window sends: the customer, and the ids of the files uploaded to <c>rfq-files</c> (one PDF and one Excel sheet of the same RFQ, or either).</summary>
public record ImportRfqInput
{
    public long? CustomerId { get; init; }

    public IReadOnlyList<long>? FileIds { get; init; }
}

public sealed record ImportRfqCommand : ImportRfqInput, ICommand<RfqImportDetail>
{
    public ImportRfqCommand(ImportRfqInput input)
        : base(input)
    {
    }
}

public sealed record GetRfqImportQuery(long Id) : IRequest<RfqImportDetail>;

public sealed record MarkRfqImportCheckedCommand(long Id) : IRequest<RfqImportDetail>;

internal static class RfqImportErrors
{
    public static readonly Error NotFound = Error.NotFound("rfq_import.not_found", "The reading was not found.");

    /// <summary>What a screen is told. A reading that the AI has finished and that is waiting for the person to make the RFQ is still "reading" to a screen: it is not over until the RFQ is there.</summary>
    public static string Wire(RfqImportStatus status) => status == RfqImportStatus.Read ? "reading" : status.ToString().ToLowerInvariant();

    public static RfqImportDetail Detail(RfqImport import) => new(
        import.Id,
        Wire(import.Status),
        import.RfqId,
        import.Reader,
        import.NeedsCheck && import.CheckedAt is null,
        import.CheckedAt is not null,
        [.. import.Warnings().Select(warning => new RfqImportWarningDetail(warning.Code, warning.Severity.ToString().ToLowerInvariant(), warning.Message, warning.Line))],
        import.ErrorCode,
        import.ErrorMessage);
}
