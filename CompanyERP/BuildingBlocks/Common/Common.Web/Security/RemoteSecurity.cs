using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Web.Security;

/// <summary>
/// A service's view of "who may do what", for every service but Identity. It asks Identity for a user's security snapshot, keeps it, and
/// drops it the moment the change feed says it may have changed; the time limit is only a safety net. Three rules keep it honest:
/// <list type="bullet">
/// <item>it trusts nothing until it has heard from the change feed at least once, and stops trusting anything if the feed has been silent
/// for longer than <see cref="IdentityClientOptions.FailClosedAfter"/>: a service that cannot confirm refuses, it never guesses;</item>
/// <item>after such a silence it throws away everything it holds, because changes may have been missed;</item>
/// <item>a snapshot fetched while the feed reported a change is used for that request but not kept, because it may predate the change.</item>
/// </list>
/// </summary>
internal sealed partial class RemoteSecuritySnapshotSource(
    IHttpClientFactory httpClients,
    IOptions<IdentityClientOptions> options,
    TimeProvider time,
    ILogger<RemoteSecuritySnapshotSource> logger) : ISecuritySnapshotSource
{
    public const string ClientName = InternalClients.Identity;

    private readonly ConcurrentDictionary<long, CacheEntry> _cache = new();
    private readonly ConcurrentDictionary<long, TaskCompletionSource<SecuritySnapshot?>> _inFlight = new();
    private long _generation;
    private long _lastFeedSuccessTicks = long.MinValue;

    /// <summary>The position in the change feed. Null until the first poll has set the baseline.</summary>
    public long? Cursor { get; private set; }

    public bool IsTrusted => IsTrustedAt(time.GetUtcNow());

    public int CachedCount => _cache.Count;

    public async ValueTask<SecuritySnapshot?> GetAsync(long userId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (!IsTrustedAt(now))
        {
            throw new SecurityUnavailableException("Permissions cannot be confirmed: the change feed from Identity has not been heard recently.");
        }

        if (_cache.TryGetValue(userId, out var entry) && now - entry.FetchedAt < options.Value.SnapshotTtl)
        {
            return entry.Snapshot;
        }

        // Concurrent requests for the same user share one fetch. The change feed removes the entry when the user changes, so a request that
        // arrives after that starts a fetch of its own instead of joining one that may have been answered before the change.
        var started = new TaskCompletionSource<SecuritySnapshot?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fetch = _inFlight.GetOrAdd(userId, started);
        if (ReferenceEquals(fetch, started))
        {
            _ = RunFetchAsync(userId, started);
        }

        return await fetch.Task.WaitAsync(cancellationToken);
    }

    /// <summary>Applies one answer of the change feed. Returns true when it ended a period in which changes could have been missed.</summary>
    public void Apply(AuthzChanges changes)
    {
        var now = time.GetUtcNow();
        var wasSilent = !IsTrustedAt(now);

        if (wasSilent || Cursor is null)
        {
            // Nothing held before the feed was heard (or after a silence) can be believed.
            Clear();
        }
        else if (changes.Everyone)
        {
            Clear();
        }
        else
        {
            foreach (var userId in changes.UserIds)
            {
                Interlocked.Increment(ref _generation);
                _cache.TryRemove(userId, out _);

                // A fetch still running may be answered with the state before this change: those already waiting for it get that answer (and it
                // is not kept), but nobody new joins it.
                _inFlight.TryRemove(userId, out _);
            }
        }

        Cursor = changes.Cursor;
        Interlocked.Exchange(ref _lastFeedSuccessTicks, now.UtcTicks);
    }

    public void Clear()
    {
        Interlocked.Increment(ref _generation);
        _cache.Clear();
        _inFlight.Clear();
    }

    /// <summary>Whether the change feed has been heard recently enough to believe what is held.</summary>
    private bool IsTrustedAt(DateTimeOffset now)
    {
        var last = Interlocked.Read(ref _lastFeedSuccessTicks);
        return last != long.MinValue && now - new DateTimeOffset(last, TimeSpan.Zero) <= options.Value.FailClosedAfter;
    }

    private async Task RunFetchAsync(long userId, TaskCompletionSource<SecuritySnapshot?> started)
    {
        try
        {
            started.SetResult(await FetchAsync(userId));
        }
        catch (Exception exception)
        {
            started.SetException(exception);

            // Everyone waiting sees the failure; if they all gave up first, it must not surface later as an unobserved task exception.
            _ = started.Task.Exception;
        }
        finally
        {
            // Only this fetch's own entry: after a change a newer fetch may already hold the slot.
            _inFlight.TryRemove(new KeyValuePair<long, TaskCompletionSource<SecuritySnapshot?>>(userId, started));
        }
    }

    private async Task<SecuritySnapshot?> FetchAsync(long userId)
    {
        var generationAtStart = Interlocked.Read(ref _generation);

        try
        {
            using var client = httpClients.CreateClient(ClientName);
            using var response = await client.GetAsync(new Uri($"{InternalRoutes.SecuritySnapshots}/{userId}", UriKind.Relative));

            SecuritySnapshot? snapshot;
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                snapshot = null;
            }
            else if (response.IsSuccessStatusCode)
            {
                snapshot = await response.Content.ReadFromJsonAsync<SecuritySnapshot>();
            }
            else
            {
                throw new SecurityUnavailableException($"Identity answered {(int)response.StatusCode} when asked for a security snapshot.");
            }

            // Keep it only if nothing was evicted while it was being fetched: it may describe the state before a change.
            if (Interlocked.Read(ref _generation) == generationAtStart)
            {
                _cache[userId] = new CacheEntry(snapshot, time.GetUtcNow());
            }

            return snapshot;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            LogFetchFailed(logger, userId, exception.Message);
            throw new SecurityUnavailableException("Identity could not be asked for a security snapshot.", exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not fetch the security snapshot of user {UserId} from Identity: {Reason}")]
    private static partial void LogFetchFailed(ILogger logger, long userId, string reason);

    private sealed record CacheEntry(SecuritySnapshot? Snapshot, DateTimeOffset FetchedAt);
}

/// <summary>Polls Identity's change feed so the snapshots this service has cached are dropped within about two seconds of a change.</summary>
internal sealed partial class SecurityChangePoller(
    IHttpClientFactory httpClients,
    RemoteSecuritySnapshotSource source,
    IOptions<IdentityClientOptions> options,
    TimeProvider time,
    ILogger<SecurityChangePoller> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var failing = false;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PollOnceAsync(stoppingToken);
                if (failing)
                {
                    LogRecovered(logger);
                    failing = false;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                // Said once per outage, not every two seconds; the source stops trusting itself when the silence lasts.
                if (!failing)
                {
                    LogFeedUnavailable(logger, exception.Message);
                    failing = true;
                }
            }

            try
            {
                await Task.Delay(options.Value.ChangePollInterval, time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>One poll. Public to the assembly so a test can drive it without waiting.</summary>
    internal async Task PollOnceAsync(CancellationToken cancellationToken)
    {
        using var client = httpClients.CreateClient(RemoteSecuritySnapshotSource.ClientName);
        var path = source.Cursor is { } cursor ? $"{InternalRoutes.SecurityChanges}?after={cursor}" : InternalRoutes.SecurityChanges;

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);
        response.EnsureSuccessStatusCode();

        var changes = await response.Content.ReadFromJsonAsync<AuthzChanges>(cancellationToken)
            ?? throw new InvalidOperationException("Identity's change feed answered with nothing.");
        source.Apply(changes);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Identity's change feed cannot be reached ({Reason}). Cached permissions are trusted for a few more minutes, then requests are refused until it returns.")]
    private static partial void LogFeedUnavailable(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Identity's change feed is reachable again.")]
    private static partial void LogRecovered(ILogger logger);
}

/// <summary>Adds the internal API key to every request to Identity: snapshots, the change feed and the signing keys all go through the same client.</summary>
internal sealed class InternalKeyHandler(IOptions<IdentityClientOptions> options) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (options.Value.InternalApiKey is { Length: > 0 } key)
        {
            request.Headers.TryAddWithoutValidation(ErpHeaders.InternalApiKey, key);
        }

        return base.SendAsync(request, cancellationToken);
    }
}

internal sealed class SecurityHealthCheck(RemoteSecuritySnapshotSource source) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(source.IsTrusted
            ? HealthCheckResult.Healthy("The change feed from Identity is being followed.")
            : HealthCheckResult.Unhealthy("Permissions cannot be confirmed: the change feed from Identity has not been heard recently."));
}
