using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.Infrastructure.Persistence;

/// <summary>Housekeeping, under <c>Maintenance</c>. On by default; a test that moves the clock a month ahead must not purge shared data, so it turns it off.</summary>
public sealed class MaintenanceOptions
{
    public const string SectionName = "Maintenance";

    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Housekeeping for the tables that only ever grow: the change feed (a day is longer than any service is away), refresh tokens that were spent
/// long ago, and sessions that ended long ago. Hourly, in small statements. Physical deletes by design: these rows are operational, and the
/// durable record of who signed in and out is the activity log.
/// </summary>
internal sealed partial class IdentityMaintenanceService(IServiceScopeFactory scopes, TimeProvider time, IOptions<MaintenanceOptions> options, ILogger<IdentityMaintenanceService> logger) : BackgroundService
{
    internal static readonly TimeSpan FeedRetention = TimeSpan.FromDays(1);
    internal static readonly TimeSpan SpentTokenRetention = TimeSpan.FromDays(2);
    internal static readonly TimeSpan EndedSessionRetention = TimeSpan.FromDays(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), time);

        try
        {
            do
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogFailed(logger, exception);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // stopping
        }
    }

    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Maintenance);
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var now = time.GetUtcNow();

        var feed = await db.AuthzChanges.Where(change => change.CreatedAt < now - FeedRetention).ExecuteDeleteAsync(cancellationToken);

        // A spent token is only still referenced by its successor, which remembers it as its parent: let go of that first.
        var spentBefore = now - SpentTokenRetention;
        await db.RefreshTokens.Where(token => token.ParentId != null && db.RefreshTokens.Any(parent => parent.Id == token.ParentId && parent.UsedAt != null && parent.UsedAt < spentBefore))
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.ParentId, (long?)null), cancellationToken);
        var tokens = await db.RefreshTokens.Where(token => token.UsedAt != null && token.UsedAt < spentBefore).ExecuteDeleteAsync(cancellationToken);

        var endedBefore = now - EndedSessionRetention;
        var endedSessions = db.UserSessions.Where(session => session.RevokedAt != null ? session.RevokedAt < endedBefore : session.ExpiresAt < endedBefore).Select(session => session.Id);
        await db.RefreshTokens.Where(token => endedSessions.Contains(token.SessionId) && token.ParentId != null)
            .ExecuteUpdateAsync(update => update.SetProperty(token => token.ParentId, (long?)null), cancellationToken);
        var endedTokens = await db.RefreshTokens.Where(token => endedSessions.Contains(token.SessionId)).ExecuteDeleteAsync(cancellationToken);
        var sessions = await db.UserSessions.Where(session => session.RevokedAt != null ? session.RevokedAt < endedBefore : session.ExpiresAt < endedBefore).ExecuteDeleteAsync(cancellationToken);

        // A reset link that expired a while ago is of no use to anybody.
        await db.PasswordResetTokens.Where(token => token.ExpiresAt < spentBefore).ExecuteDeleteAsync(cancellationToken);

        if (feed + tokens + endedTokens + sessions > 0)
        {
            LogPurged(logger, feed, tokens + endedTokens, sessions);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Housekeeping removed {FeedEntries} change-feed entries, {Tokens} refresh tokens and {Sessions} ended sessions.")]
    private static partial void LogPurged(ILogger logger, int feedEntries, int tokens, int sessions);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Identity housekeeping failed; it will try again in an hour.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
