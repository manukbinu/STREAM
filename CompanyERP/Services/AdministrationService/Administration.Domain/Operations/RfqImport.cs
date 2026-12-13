using System.Text.Json;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Operations;

/// <summary>Where the reading of a customer's files stands.</summary>
public enum RfqImportStatus
{
    /// <summary>Being read, by a reader that takes a while (the AI reader). The RFQ does not exist yet.</summary>
    Reading = 0,

    /// <summary>Read: the RFQ was made from what the files said, with the remarks about it.</summary>
    Ready = 1,

    /// <summary>No reader knows the layout of the files. An RFQ was made with the files attached and no lines, to be entered by hand.</summary>
    Unreadable = 2,

    /// <summary>The reading went wrong and made no RFQ.</summary>
    Failed = 3,

    /// <summary>The AI reader has read the files and what it said is kept; the RFQ is made from it by the next request of the person who asked, with their own rights. The RFQ does not exist yet.</summary>
    Read = 4,
}

/// <summary>
/// The reading of one customer's file or files into an RFQ: which files, which reader, what it had to say about the result, and whether a person still has to look at that (what a
/// reader took from a guess, a file name or a machine). It is bookkeeping about how an RFQ came to be, so it is not written to the activity log; the RFQ's own creation is.
/// </summary>
[NotAudited]
public sealed class RfqImport : BranchEntity
{
    public const int MaxReader = 200;
    public const int MaxErrorCode = 100;
    public const int MaxErrorMessage = 500;
    public const int MaxCheckedByName = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private RfqImport()
    {
    }

    /// <summary>The RFQ made from the files; null while they are being read, or if the reading failed.</summary>
    public long? RfqId { get; private set; }

    public long CustomerId { get; private set; }

    public RfqImportStatus Status { get; private set; }

    /// <summary>The reader that read them, as the person sees it ("SAP RFQ form + SAP Ariba bid sheet"); null if none did.</summary>
    public string? Reader { get; private set; }

    /// <summary>The ids of the files, as a JSON list, in the order they were given.</summary>
    public string FileIdsJson { get; private set; } = "[]";

    /// <summary>What the reading had to say, as a JSON list of <c>{ code, message, line, severity }</c>.</summary>
    public string WarningsJson { get; private set; } = "[]";

    /// <summary>Whether something in the result is to be looked at before it is relied on, and has not been yet.</summary>
    public bool NeedsCheck { get; private set; }

    public DateTimeOffset? CheckedAt { get; private set; }

    public string? CheckedByName { get; private set; }

    public string? ErrorCode { get; private set; }

    public string? ErrorMessage { get; private set; }

    /// <summary>What the AI reader said, as a JSON <see cref="RfqReading"/>, until the RFQ has been made from it.</summary>
    public string? ReadingJson { get; private set; }

    /// <summary>While a worker is reading it: until when the claim holds. A reading whose worker has gone is taken up again once it has run out.</summary>
    public DateTimeOffset? LeaseUntil { get; private set; }

    /// <summary>How many times a worker has taken it up.</summary>
    public int ReadAttempts { get; private set; }

    /// <summary>The model that read it, and what the reading cost in tokens: kept so that the cost of the AI reader can be seen.</summary>
    public string? AiModel { get; private set; }

    public int? InputTokens { get; private set; }

    public int? OutputTokens { get; private set; }

    public const int MostAttempts = 3;
    public const int MaxAiModel = 100;

    /// <summary>Waiting to be read by the AI reader and not claimed (or its claim has run out), and not tried too often.</summary>
    public bool CanBeClaimed(DateTimeOffset now) => Status == RfqImportStatus.Reading && ReadAttempts < MostAttempts && (LeaseUntil is null || LeaseUntil <= now);

    /// <summary>A worker takes it up, for this long.</summary>
    public void Claim(DateTimeOffset until)
    {
        LeaseUntil = until;
        ReadAttempts++;
    }

    /// <summary>The AI reader has read the files: what it said is kept until the person's next request makes the RFQ from it.</summary>
    public void StoreReading(RfqReading reading, string model, int inputTokens, int outputTokens)
    {
        ReadingJson = JsonSerializer.Serialize(reading, Json);
        AiModel = model.Length > MaxAiModel ? model[..MaxAiModel] : model;
        InputTokens = inputTokens;
        OutputTokens = outputTokens;
        LeaseUntil = null;
        Status = RfqImportStatus.Read;
    }

    public RfqReading? StoredReading() => ReadingJson is null ? null : JsonSerializer.Deserialize<RfqReading>(ReadingJson, Json);

    /// <summary>The reading is over for good: what was kept of it is dropped (it can hold the customer's wording).</summary>
    public void ForgetReading() => ReadingJson = null;

    /// <summary>A reading that has begun. Its branch and company are stamped by the platform when it is saved.</summary>
    public static RfqImport Start(long customerId, IReadOnlyList<long> fileIds) => new()
    {
        CustomerId = customerId,
        Status = RfqImportStatus.Reading,
        FileIdsJson = JsonSerializer.Serialize(fileIds, Json),
    };

    /// <summary>The reading is done and made an RFQ.</summary>
    public void Finish(long rfqId, RfqImportStatus status, string? reader, IReadOnlyList<ReadWarning> warnings)
    {
        ReadingJson = null;
        RfqId = rfqId;
        Status = status;
        Reader = reader?.Length > MaxReader ? reader[..MaxReader] : reader;
        WarningsJson = JsonSerializer.Serialize(warnings.Select(warning => new StoredWarning(warning.Code, warning.Message, warning.Line, warning.Severity.ToString().ToLowerInvariant())).ToList(), Json);
        NeedsCheck = warnings.Any(warning => warning.Severity == ReadSeverity.Check);
    }

    /// <summary>The reading went wrong.</summary>
    public void Fail(string code, string message)
    {
        Status = RfqImportStatus.Failed;
        LeaseUntil = null;
        ErrorCode = code.Length > MaxErrorCode ? code[..MaxErrorCode] : code;
        ErrorMessage = message.Length > MaxErrorMessage ? message[..MaxErrorMessage] : message;
    }

    /// <summary>A person has looked at what was to be looked at.</summary>
    public void MarkChecked(DateTimeOffset at, string byName)
    {
        CheckedAt = at;
        CheckedByName = byName.Length > MaxCheckedByName ? byName[..MaxCheckedByName] : byName;
    }

    public IReadOnlyList<long> FileIds() => JsonSerializer.Deserialize<List<long>>(FileIdsJson, Json) ?? [];

    public IReadOnlyList<ReadWarning> Warnings() =>
        [.. (JsonSerializer.Deserialize<List<StoredWarning>>(WarningsJson, Json) ?? [])
            .Select(stored => new ReadWarning(stored.Code, stored.Message, stored.Line, Enum.TryParse<ReadSeverity>(stored.Severity, ignoreCase: true, out var severity) ? severity : ReadSeverity.Warning))];

    private sealed record StoredWarning(string Code, string Message, int? Line, string Severity);
}
