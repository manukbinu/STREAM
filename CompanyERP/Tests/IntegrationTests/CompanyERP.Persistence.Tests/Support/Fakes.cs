using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Requests;

namespace CompanyERP.Persistence.Tests.Support;

/// <summary>A clock the test controls, and can also put back (FakeTimeProvider only moves forward, and every test starts from the same moment).</summary>
public sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Set(DateTimeOffset value) => _now = value;

    public void Advance(TimeSpan by) => _now += by;
}

public sealed class TestUser : ICurrentUser
{
    public bool IsAuthenticated => UserId is not null;

    public long? UserId { get; set; }

    public string? Username { get; set; }

    public long? SessionId => null;

    public void SignIn(long id, string name)
    {
        UserId = id;
        Username = name;
    }

    public void SignOut()
    {
        UserId = null;
        Username = null;
    }
}

public sealed class TestRequestInfo : IRequestInfo
{
    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public string? RequestId { get; set; }

    public string? CorrelationId { get; set; }

    public void Clear() => IpAddress = UserAgent = RequestId = CorrelationId = null;
}

/// <summary>A destination whose answers the test scripts, and which remembers what it was sent.</summary>
public sealed class FakeOutboxTransport : IOutboxTransport
{
    private readonly object _gate = new();
    private readonly List<Guid[]> _calls = [];

    public Func<string, IReadOnlyList<OutboxMessage>, DeliveryOutcome> Behavior { get; set; } = DeliverEverything;

    public IReadOnlyList<Guid[]> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    public int EventsSeen => Calls.Sum(call => call.Length);

    public static DeliveryOutcome DeliverEverything(string destination, IReadOnlyList<OutboxMessage> messages) =>
        DeliveryOutcome.Completed(messages.ToDictionary(m => m.EventId, _ => new MessageOutcome(MessageDisposition.Delivered)));

    public static DeliveryOutcome RejectEverything(string reason, IReadOnlyList<OutboxMessage> messages) =>
        DeliveryOutcome.Completed(messages.ToDictionary(m => m.EventId, _ => new MessageOutcome(MessageDisposition.Rejected, reason)));

    public void Reset()
    {
        lock (_gate)
        {
            _calls.Clear();
        }

        Behavior = DeliverEverything;
    }

    public Task<DeliveryOutcome> SendAsync(string destination, IReadOnlyList<OutboxMessage> messages, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _calls.Add([.. messages.Select(m => m.EventId)]);
        }

        return Task.FromResult(Behavior(destination, messages));
    }
}
