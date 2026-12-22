using System.Collections.Concurrent;
using CompanyERP.Identity.Application.Abstractions;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>One email as Identity handed it to a mail service: the route it went by (who from, which way) and the message.</summary>
public sealed record DeliveredMail(MailRoute Route, EmailMessage Message);

/// <summary>
/// Keeps what Identity would have handed to a mail server or to Microsoft 365 when it sends as a person, so that nothing leaves the machine. It can be told to refuse (the way a mail
/// server refuses an address it does not know) and to take its time (so that two requests for the same mail can overlap).
/// </summary>
public sealed class CapturedDelivery : IMailDelivery
{
    private readonly ConcurrentQueue<DeliveredMail> _delivered = new();
    private volatile string? _refusal;
    private volatile int _delayMilliseconds;
    private int _begun;

    public IReadOnlyList<DeliveredMail> All => [.. _delivered];

    /// <summary>How many mails the mail service has been asked to take since the last <see cref="Reset"/>, whatever came of it.</summary>
    public int Begun => Volatile.Read(ref _begun);

    /// <summary>What was delivered by <paramref name="address"/>, as the message's sender.</summary>
    public IReadOnlyList<DeliveredMail> From(string address) => [.. _delivered.Where(mail => string.Equals(mail.Route.SenderAddress, address, StringComparison.OrdinalIgnoreCase))];

    /// <summary>From now on every delivery is refused, with these words.</summary>
    public void Refuse(string reason) => _refusal = reason;

    public void TakeTime(TimeSpan time) => _delayMilliseconds = (int)time.TotalMilliseconds;

    /// <summary>Back to taking everything at once, and to having delivered nothing: what a test looks at is what it made happen.</summary>
    public void Reset()
    {
        _refusal = null;
        _delayMilliseconds = 0;
        Volatile.Write(ref _begun, 0);
        _delivered.Clear();
    }

    public async Task DeliverAsync(MailRoute route, EmailMessage message, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _begun);
        if (_delayMilliseconds > 0)
        {
            await Task.Delay(_delayMilliseconds, cancellationToken);
        }

        if (_refusal is { } reason)
        {
            throw new MailDeliveryException(reason);
        }

        _delivered.Enqueue(new DeliveredMail(route, message));
    }
}
