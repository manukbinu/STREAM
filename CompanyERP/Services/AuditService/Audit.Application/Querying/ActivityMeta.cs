using CompanyERP.Audit.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Audit.Application.Querying;

/// <summary>
/// Keeps what <see cref="ActivityMeta"/> says for a minute. The types are constants, but the modules, sections, entities and sources are the distinct values of a table
/// that only grows, and finding them is a scan of it: far too much to do for every person who opens the screen.
/// </summary>
public sealed class ActivityMetaCache(TimeProvider time) : IDisposable
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _loading = new(1, 1);
    private volatile Loaded? _current;

    private sealed record Loaded(ActivityMeta Meta, DateTimeOffset At);

    /// <summary>The meta that was loaded less than a minute ago, or the one <paramref name="load"/> reads now (once, however many ask at the same time). A load that fails is not remembered.</summary>
    public async Task<ActivityMeta> GetAsync(Func<CancellationToken, Task<ActivityMeta>> load, CancellationToken cancellationToken)
    {
        if (Fresh() is { } current)
        {
            return current;
        }

        await _loading.WaitAsync(cancellationToken);
        try
        {
            if (Fresh() is { } loadedMeanwhile)
            {
                return loadedMeanwhile;
            }

            var meta = await load(cancellationToken);
            _current = new Loaded(meta, time.GetUtcNow());
            return meta;
        }
        finally
        {
            _loading.Release();
        }
    }

    private ActivityMeta? Fresh() => _current is { } loaded && time.GetUtcNow() - loaded.At < Lifetime ? loaded.Meta : null;

    public void Dispose() => _loading.Dispose();
}

/// <summary>What the screen offers to filter by. Not limited to what the person may see: the names of modules, sections, entities and services say nothing about anybody's data.</summary>
public sealed record GetActivityMetaQuery : IQuery<ActivityMeta>;

internal sealed class GetActivityMetaHandler(IAuditDb db, ActivityMetaCache cache) : IHandler<GetActivityMetaQuery, ActivityMeta>
{
    public async Task<Result<ActivityMeta>> HandleAsync(GetActivityMetaQuery query, CancellationToken cancellationToken) =>
        await cache.GetAsync(LoadAsync, cancellationToken);

    private async Task<ActivityMeta> LoadAsync(CancellationToken cancellationToken)
    {
        var logs = db.ActivityLogs.AsNoTracking();

        return new ActivityMeta(
            ActivityTypes.All,
            Sorted(await logs.Where(log => log.ModuleName != null).Select(log => log.ModuleName!).Distinct().ToListAsync(cancellationToken)),
            Sorted(await logs.Where(log => log.SectionName != null).Select(log => log.SectionName!).Distinct().ToListAsync(cancellationToken)),
            Sorted(await logs.Where(log => log.EntityName != null).Select(log => log.EntityName!).Distinct().ToListAsync(cancellationToken)),
            Sorted(await logs.Select(log => log.SourceService).Distinct().ToListAsync(cancellationToken)));
    }

    private static List<string> Sorted(List<string> values) => [.. values.Order(StringComparer.OrdinalIgnoreCase)];
}
