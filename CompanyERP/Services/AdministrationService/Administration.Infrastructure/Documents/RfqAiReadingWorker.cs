using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Administration.Infrastructure.Documents;

/// <summary>
/// Has the AI reader read the files of every RFQ import that is waiting for it (docs/adr/0051). It takes one reading at a time, holds it with a lease (so a worker that dies leaves it to be taken up
/// again, at most three times), opens the files, and keeps what the reader said on the import for the person who asked to make the RFQ from: it never makes an RFQ itself, because it acts for nobody.
/// It runs across companies under its own reason for doing so, and does nothing at all while no key is configured.
/// </summary>
internal sealed partial class RfqAiReadingWorker(IServiceScopeFactory scopes, IOptions<RfqAiOptions> options, TimeProvider time, ILogger<RfqAiReadingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var worked = false;
            try
            {
                worked = await ReadOneAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogFailed(logger, exception.GetType().Name);
            }

            if (!worked)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, options.Value.PollSeconds)), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Takes up one waiting reading and does it. False when there was none to take.</summary>
    internal async Task<bool> ReadOneAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var reader = provider.GetRequiredService<IAiRfqReader>();
        if (!reader.IsConfigured)
        {
            return false;
        }

        provider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.RfqAiReading);
        var db = provider.GetRequiredService<IAdministrationDb>();

        var now = time.GetUtcNow();
        var waiting = await db.RfqImports.Where(candidate => candidate.Status == RfqImportStatus.Reading).OrderBy(candidate => candidate.Id).Take(20).ToListAsync(cancellationToken);
        var import = waiting.FirstOrDefault(candidate => candidate.CanBeClaimed(now));
        if (import is null)
        {
            // A reading that has been tried as often as it may be, and has not come to anything, is over.
            foreach (var spent in waiting.Where(candidate => candidate.ReadAttempts >= RfqImport.MostAttempts && (candidate.LeaseUntil is null || candidate.LeaseUntil <= now)))
            {
                spent.Fail("rfq_ai.gave_up", "The AI reader could not read these files. Enter the RFQ by hand.");
            }

            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return false;
        }

        // The claim is one save: if another worker took it first, this one's save is refused and it leaves the reading to them.
        import.Claim(now + TimeSpan.FromMinutes(Math.Max(2, options.Value.LeaseMinutes)));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return true;
        }

        var files = await OpenAsync(provider, db, import, cancellationToken);
        if (files.IsFailure)
        {
            import.Fail(files.Error.Code, files.Error.Message);
            await db.SaveChangesAsync(CancellationToken.None);
            return true;
        }

        var result = await reader.ReadAsync(files.Value, cancellationToken);
        if (result.IsFailure)
        {
            import.Fail(result.Error.Code, result.Error.Message);
        }
        else
        {
            import.StoreReading(result.Value.Reading, result.Value.Model, result.Value.InputTokens, result.Value.OutputTokens);
        }

        await db.SaveChangesAsync(CancellationToken.None);
        return true;
    }

    private static async Task<Result<IReadOnlyList<AiSourceFile>>> OpenAsync(IServiceProvider provider, IAdministrationDb db, RfqImport import, CancellationToken cancellationToken)
    {
        var store = provider.GetRequiredService<IPrivateFileStore>();
        var loader = provider.GetRequiredService<ISourceDocumentLoader>();
        var ids = import.FileIds();
        var rows = await db.RfqFiles.AsNoTracking().Where(file => ids.Contains(file.Id)).ToListAsync(cancellationToken);

        var files = new List<AiSourceFile>();
        foreach (var id in ids)
        {
            var row = rows.FirstOrDefault(file => file.Id == id);
            if (row is null)
            {
                return SourceDocumentErrors.Unreadable("one of the files");
            }

            var opened = await store.OpenReadAsync(row.StorageName, cancellationToken);
            if (opened.IsFailure)
            {
                return SourceDocumentErrors.Unreadable(row.FileName);
            }

            await using var stream = opened.Value;
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();

            var loaded = await loader.LoadAsync(row.FileName, row.ContentType, bytes, cancellationToken);
            if (loaded.IsFailure)
            {
                return loaded.Error;
            }

            files.Add(new AiSourceFile(row.FileName, row.ContentType, bytes, loaded.Value));
        }

        return files;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The AI reading worker met a failure ({ExceptionType}).")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
