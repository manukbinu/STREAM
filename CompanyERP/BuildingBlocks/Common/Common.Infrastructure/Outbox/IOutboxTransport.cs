namespace CompanyERP.Common.Infrastructure.Outbox;

public enum MessageDisposition
{
    /// <summary>The destination has it (stored now, or already had it).</summary>
    Delivered = 0,

    /// <summary>The destination will never accept it as it is.</summary>
    Rejected = 1,
}

public readonly record struct MessageOutcome(MessageDisposition Disposition, string? Reason = null);

/// <summary>
/// What happened to a batch. <see cref="IsUnavailable"/> means the destination could not be reached or could not take the batch
/// for a reason that is not the messages' fault (down, timing out, wrong credentials): nothing is learnt about any message and
/// nothing is counted against it. Otherwise <see cref="Messages"/> holds a verdict per event.
/// </summary>
public sealed record DeliveryOutcome(bool IsUnavailable, string? Reason, IReadOnlyDictionary<Guid, MessageOutcome> Messages)
{
    public static DeliveryOutcome Unavailable(string reason) =>
        new(true, reason, new Dictionary<Guid, MessageOutcome>());

    public static DeliveryOutcome Completed(IReadOnlyDictionary<Guid, MessageOutcome> messages) =>
        new(false, null, messages);
}

/// <summary>Carries a batch of outbox messages to a destination. HTTP today; a broker could replace it without touching business code.</summary>
public interface IOutboxTransport
{
    Task<DeliveryOutcome> SendAsync(string destination, IReadOnlyList<OutboxMessage> messages, CancellationToken cancellationToken);
}
