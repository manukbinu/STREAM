using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// The rounds of reading (docs/adr/0066). A round holds the one row that says where the reading stands with a lease, so two processes never read at the same time; it asks for the mails since then, a few at a
/// time and the oldest first; and it files each in a unit of work of its own. A mail that cannot be filed holds up nobody else's: the others are filed, and it is tried again for about an hour. Until then the
/// row does not move past it, so that nothing is lost if the process ends. What was looked at is remembered here only to spare the mailbox: a process that starts anew looks at a few mails twice, and files
/// none twice.
/// </summary>
internal sealed partial class SupplierReplyReader(
    IServiceScopeFactory scopes,
    ISupplierReplySettings settings,
    TimeProvider time,
    ILogger<SupplierReplyReader> logger) : ISupplierReplyReader, IDisposable
{
    /// <summary>A round that was cut off lets go of the mailbox after this long.</summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);

    /// <summary>A round that takes long says that it is still at work this often.</summary>
    private static readonly TimeSpan RenewAfter = TimeSpan.FromMinutes(2);

    /// <summary>Each round starts this much before the last one ended: a mail can show up in the mailbox a little after the time it carries.</summary>
    internal static readonly TimeSpan Overlap = TimeSpan.FromMinutes(10);

    /// <summary>A mailbox that cannot be read for this long is not a passing trouble: people are told.</summary>
    internal static readonly TimeSpan TellAfter = TimeSpan.FromHours(1);

    /// <summary>How long after each try a mail that could not be filed is tried again. After the last it is given up.</summary>
    private static readonly TimeSpan[] Pauses = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(30)];

    private static readonly MailProblem Broken = new("mail.reading_broke_off", "The reading broke off because of a fault in the application. It is tried again every few minutes.");

    /// <summary>How often a mail is started over when somebody else changes the same quotation at the same moment.</summary>
    private const int MostStarts = 4;

    private readonly CancellationTokenSource stopping = new();

    /// <summary>1 while a round is at work in this process: what is remembered below is one round's at a time.</summary>
    private int reading;

    /// <summary>The mails that were looked at and are done with, each with a time it was not received after.</summary>
    private readonly Dictionary<string, DateTimeOffset> done = new(StringComparer.Ordinal);

    /// <summary>The mails that could not be filed yet: how often they were tried, and when they are tried again.</summary>
    private readonly Dictionary<string, Trouble> troubles = new(StringComparer.Ordinal);

    /// <param name="At">When the mail came.</param>
    private sealed record Trouble(int Tries, DateTimeOffset Next, DateTimeOffset At);

    /// <summary>A mail that could not be filed at all, and the RFQs it is about if that is known.</summary>
    private sealed record Unfiled(string MessageId, DateTimeOffset At, IReadOnlyList<ReplyRfq> About);

    public void Dispose()
    {
        stopping.Cancel();
        stopping.Dispose();
    }

    public async Task<ReplyRound> ReadNowAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        Task<ReplyRound> round;

        // Nothing of the request goes along: not who asks, and not that they may go away.
        using (ExecutionContext.SuppressFlow())
        {
            var stop = stopping.Token;
            round = Task.Run(() => ReadAsync(stop), stop);
        }

        try
        {
            return await round.WaitAsync(wait, time, cancellationToken);
        }
        catch (TimeoutException)
        {
            return ReplyRound.Busy;
        }
    }

    public async Task<ReplyRound> ReadAsync(CancellationToken cancellationToken)
    {
        if (!settings.IsEnabled)
        {
            return ReplyRound.Off;
        }

        if (Interlocked.CompareExchange(ref reading, 1, 0) != 0)
        {
            return ReplyRound.Busy;
        }

        try
        {
            if (await ClaimAsync(cancellationToken) is not { } hold)
            {
                return ReplyRound.Busy;
            }

            try
            {
                return await ReadAsync(hold, cancellationToken);
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                // The process is ending. The one that starts next need not wait for the lease to run out.
                await SaveAsync(hold, (inbox, _) => inbox.Release(), CancellationToken.None);
                throw;
            }
            catch (Exception exception)
            {
                LogRoundFailed(logger, exception.GetType().Name);
                return await FailAsync(hold, Broken, CancellationToken.None);
            }
        }
        finally
        {
            Volatile.Write(ref reading, 0);
        }
    }

    private async Task<ReplyRound> ReadAsync(Hold hold, CancellationToken cancellationToken)
    {
        // Which mailbox it is, first: when it is another one than before, the reading starts afresh.
        var described = await WithMailboxAsync(mailbox => mailbox.DescribeAsync(cancellationToken));
        var problem = described.IsFailure
            ? new MailProblem(described.Error.Code, described.Error.Message)
            : described.Value is { CanBeRead: true, Address: not null } ? null : described.Value.ReadProblem ?? new MailProblem("mail.unavailable", "The mailbox cannot be read.");
        if (problem is not null)
        {
            return await FailAsync(hold, problem, cancellationToken);
        }

        var address = described.Value.Address!;
        var cursor = time.GetUtcNow();
        if (!await SaveAsync(hold, (inbox, _) => cursor = inbox.StartReading(address, time.GetUtcNow()), cancellationToken))
        {
            return ReplyRound.Busy;
        }

        var since = cursor - Overlap;
        Forget(since);

        // A mail that is tried again is not asked for before its time: opening one that cannot be opened takes as long each time. The row does not move past it meanwhile.
        var started = time.GetUtcNow();
        var waiting = troubles.Where(one => one.Value.Next > started).ToDictionary(one => one.Key, one => one.Value.At, StringComparer.Ordinal);
        var filed = 0;
        while (true)
        {
            var asked = new ReadMailboxRequest(since, [.. waiting.Keys.Concat(done.Keys).Take(MailboxLimits.MaxSkip)], MailboxLimits.MaxAtOnce);
            var read = await WithMailboxAsync(mailbox => mailbox.ReadAsync(asked, cancellationToken));
            if (read.IsFailure)
            {
                return await FailAsync(hold, new MailProblem(read.Error.Code, read.Error.Message), cancellationToken);
            }

            // Somebody has just set up another mailbox: the next round starts with it.
            var found = read.Value;
            if (!string.Equals(found.Address, address, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            var unfiled = new List<Unfiled>();
            var lost = false;
            foreach (var message in found.Messages)
            {
                if (hold.Taken + RenewAfter <= time.GetUtcNow() && !await SaveAsync(hold, (_, _) => { }, cancellationToken))
                {
                    lost = true;
                    break;
                }

                switch (await TakeAsync(message, address, unfiled, cancellationToken))
                {
                    case ReplyOutcome.Kept:
                        filed++;
                        break;
                    case ReplyOutcome.Later or ReplyOutcome.Failed:
                        waiting[message.MessageId] = message.At;
                        break;
                }
            }

            if (lost)
            {
                return ReplyRound.Busy;
            }

            foreach (var mail in found.Unreadable)
            {
                if (PutBy(mail.MessageId, mail.At))
                {
                    waiting[mail.MessageId] = mail.At;
                }
                else if (!mail.IsSent)
                {
                    unfiled.Add(new Unfiled(mail.MessageId, mail.At, []));
                }
            }

            var upTo = waiting.Count == 0 ? found.ReadUpTo : Earlier(found.ReadUpTo, waiting.Values.Min());
            var kept = await SaveAsync(
                hold,
                async (inbox, provider) =>
                {
                    if (upTo is { } moment)
                    {
                        inbox.Advance(moment, time.GetUtcNow());
                    }

                    await CountAsync(inbox, unfiled, provider, cancellationToken);
                },
                cancellationToken);
            if (!kept)
            {
                return ReplyRound.Busy;
            }

            // Everything that was looked at is done with, except what is tried again. Only now: had the counting not been saved, it would have to be done again.
            foreach (var id in found.LookedAt.Where(id => !waiting.ContainsKey(id)))
            {
                done[id] = found.ReadUpTo ?? time.GetUtcNow();
                troubles.Remove(id);
            }

            if (!found.HasMore || found.LookedAt.Count == 0)
            {
                break;
            }

            since = found.ReadUpTo is { } last && last > since ? last : since;
        }

        if (filed > 0 || waiting.Count > 0)
        {
            LogRound(logger, filed, waiting.Count);
        }

        await SaveAsync(hold, (inbox, _) => inbox.Succeed(time.GetUtcNow()), CancellationToken.None);
        return ReplyRound.Read;
    }

    /// <summary>Files one mail, or finds out why not. A mail that is waiting to be tried again is not touched before its time.</summary>
    private async Task<ReplyOutcome> TakeAsync(MailboxMessage message, string address, List<Unfiled> unfiled, CancellationToken cancellationToken)
    {
        var trouble = troubles.GetValueOrDefault(message.MessageId);
        if (trouble is not null && time.GetUtcNow() < trouble.Next)
        {
            return ReplyOutcome.Later;
        }

        var tries = (trouble?.Tries ?? 0) + 1;
        var last = tries > Pauses.Length;
        var (outcome, about) = await FileAsync(message, address, last, cancellationToken);
        if (outcome == ReplyOutcome.Unclear)
        {
            unfiled.Add(new Unfiled(message.MessageId, message.At, about));
        }
        else if (outcome is ReplyOutcome.Later or ReplyOutcome.Failed && !PutBy(message.MessageId, message.At))
        {
            unfiled.Add(new Unfiled(message.MessageId, message.At, about));
            return ReplyOutcome.Ignored;
        }

        return outcome;
    }

    /// <summary>Puts a mail by to be tried again. False when it has been tried often enough: it is then given up.</summary>
    private bool PutBy(string messageId, DateTimeOffset at)
    {
        var tries = (troubles.GetValueOrDefault(messageId)?.Tries ?? 0) + 1;
        if (tries > Pauses.Length)
        {
            LogGivenUp(logger, tries);
            return false;
        }

        troubles[messageId] = new Trouble(tries, time.GetUtcNow() + Pauses[tries - 1], at);
        return true;
    }

    /// <summary>Each try is a unit of work of its own. When somebody else has just changed the same quotation, or filed the same mail, it is started over at once with what is there now.</summary>
    private async Task<(ReplyOutcome Outcome, IReadOnlyList<ReplyRfq> About)> FileAsync(MailboxMessage message, string address, bool last, CancellationToken cancellationToken)
    {
        for (var start = 1; ; start++)
        {
            await using var scope = scopes.CreateAsyncScope();
            var intake = scope.ServiceProvider.GetRequiredService<SupplierReplyIntake>();
            try
            {
                return (await intake.TakeAsync(message, address, last, cancellationToken), intake.About);
            }
            catch (Exception exception) when (start < MostStarts && (exception is ConcurrencyConflictException || (exception is DbUpdateException update && DbFailures.IsUniqueViolation(update))))
            {
                continue;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // What the mail says, and who wrote it, never reach the log.
                LogMailFailed(logger, exception.GetType().Name);
                return (ReplyOutcome.Failed, intake.About);
            }
        }
    }

    /// <summary>
    /// Counts the mails that could not be filed, and tells the roles the companies chose: a person has to look in the mailbox. About a mail that names an RFQ only that RFQ's company is told; about one of which
    /// nothing is known, because it could not be opened, every company is.
    /// </summary>
    private static async Task CountAsync(SupplierReplyInbox inbox, List<Unfiled> unfiled, IServiceProvider provider, CancellationToken cancellationToken)
    {
        var counted = unfiled.OrderBy(one => one.At).Where(one => inbox.CountUnfiled(one.MessageId, one.At)).ToList();
        if (counted.Count == 0)
        {
            return;
        }

        var notifier = provider.GetRequiredService<Notifier>();
        var chosen = await provider.GetRequiredService<IAdministrationDb>().RfqSettings.AsNoTracking().ToListAsync(cancellationToken);
        if (counted.Exists(one => one.About.Count == 0))
        {
            foreach (var row in chosen)
            {
                notifier.ToRolesAboutMailbox(
                    [.. row.QuotationRoles().Select(role => role.Id)],
                    row.CompanyId,
                    branchId: null,
                    "A mail in the mailbox that suppliers answer to could not be opened",
                    "It may be a supplier's answer, or a customer's. RFQ Settings says when it came: look for it in the mailbox, and add a supplier's quotation by hand.",
                    Notifier.LinkToMailbox);
            }
        }

        foreach (var rfqs in counted.SelectMany(one => one.About).DistinctBy(rfq => rfq.Id).GroupBy(rfq => (rfq.CompanyId, rfq.BranchId)))
        {
            // Each company reads about its own RFQs only.
            var numbers = string.Join(", ", rfqs.Select(rfq => rfq.Number).Order(StringComparer.Ordinal).Take(3));
            notifier.ToRolesAboutMailbox(
                [.. chosen.Where(row => row.CompanyId == rfqs.Key.CompanyId).SelectMany(row => row.QuotationRoles()).Select(role => role.Id)],
                rfqs.Key.CompanyId,
                rfqs.Key.BranchId,
                $"A mail that names {numbers} could not be filed",
                "Look for it in the mailbox. If a supplier sent it, add the quotation by hand; if the customer did, add its files to the proposal.",
                Notifier.LinkToMailbox);
        }
    }

    /// <summary>The mailbox could not be read. When that has lasted for an hour, the roles of every company that chose some are told, once.</summary>
    private async Task<ReplyRound> FailAsync(Hold hold, MailProblem problem, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        await SaveAsync(
            hold,
            async (inbox, provider) =>
            {
                inbox.Fail(problem.Code, problem.Message, now);
                if (!inbox.ShouldTell(now, TellAfter))
                {
                    return;
                }

                var notifier = provider.GetRequiredService<Notifier>();
                foreach (var row in await provider.GetRequiredService<IAdministrationDb>().RfqSettings.AsNoTracking().ToListAsync(cancellationToken))
                {
                    notifier.ToRolesAboutMailbox(
                        [.. row.QuotationRoles().Select(role => role.Id)],
                        row.CompanyId,
                        branchId: null,
                        "The mailbox that suppliers answer to cannot be read",
                        $"Quotations that arrive by mail are not filed until it can. {problem.Message}",
                        Notifier.LinkToMailbox);
                }

                inbox.Told(now);
            },
            cancellationToken);
        return ReplyRound.Failed;
    }

    /// <summary>What this round holds the mailbox with.</summary>
    private sealed class Hold(DateTimeOffset taken, DateTimeOffset until)
    {
        public DateTimeOffset Taken { get; private set; } = taken;

        public DateTimeOffset Until { get; private set; } = until;

        public void Renew(DateTimeOffset now, DateTimeOffset until) => (Taken, Until) = (now, until);
    }

    /// <summary>Takes the mailbox for this round; null when somebody else has it.</summary>
    private async Task<Hold?> ClaimAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = OpenInbox(scope.ServiceProvider);
        var now = time.GetUtcNow();
        var inbox = await db.SupplierReplyInboxes.FirstOrDefaultAsync(row => row.Key == SupplierReplyInbox.OnlyKey, cancellationToken);
        if (inbox is null)
        {
            inbox = SupplierReplyInbox.Create();
            db.SupplierReplyInboxes.Add(inbox);
        }
        else if (!inbox.CanBeClaimed(now))
        {
            return null;
        }

        var hold = new Hold(now, Until(now));
        inbox.Claim(hold.Until);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return hold;
        }
        catch (Exception exception) when (exception is ConcurrencyConflictException || (exception is DbUpdateException update && DbFailures.IsUniqueViolation(update)))
        {
            // Another process took it at the same moment.
            return null;
        }
    }

    private Task<bool> SaveAsync(Hold hold, Action<SupplierReplyInbox, IServiceProvider> change, CancellationToken cancellationToken) =>
        SaveAsync(
            hold,
            (inbox, provider) =>
            {
                change(inbox, provider);
                return Task.CompletedTask;
            },
            cancellationToken);

    /// <summary>Changes the row while this round still holds it, and holds it on unless the change let go of it. False when somebody else has taken it over meanwhile: the round is then theirs.</summary>
    private async Task<bool> SaveAsync(Hold hold, Func<SupplierReplyInbox, IServiceProvider, Task> change, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = OpenInbox(scope.ServiceProvider);
        var inbox = await db.SupplierReplyInboxes.FirstOrDefaultAsync(row => row.Key == SupplierReplyInbox.OnlyKey, cancellationToken);
        if (inbox is null || inbox.LeaseUntil != hold.Until)
        {
            return false;
        }

        var now = time.GetUtcNow();
        inbox.Claim(Until(now));
        await change(inbox, scope.ServiceProvider);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return false;
        }

        if (inbox.LeaseUntil is { } until)
        {
            hold.Renew(now, until);
        }

        return true;
    }

    private static IAdministrationDb OpenInbox(IServiceProvider provider)
    {
        provider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.SupplierReplies);
        return provider.GetRequiredService<IAdministrationDb>();
    }

    private async Task<Result<T>> WithMailboxAsync<T>(Func<IMailboxGateway, Task<Result<T>>> ask)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await ask(scope.ServiceProvider.GetRequiredService<IMailboxGateway>());
    }

    /// <summary>What was received before the round starts is not listed again, so it need not be remembered.</summary>
    private void Forget(DateTimeOffset since)
    {
        foreach (var id in done.Where(one => one.Value < since).Select(one => one.Key).ToList())
        {
            done.Remove(id);
        }

        // One that was to be tried again and is no longer in the mailbox: the row has moved past it.
        foreach (var id in troubles.Where(one => one.Value.At < since).Select(one => one.Key).ToList())
        {
            troubles.Remove(id);
        }
    }

    /// <summary>Whole seconds, so that the moment that comes back from the database is the one that was written.</summary>
    private static DateTimeOffset Until(DateTimeOffset now)
    {
        var until = now + Lease;
        return until.AddTicks(-(until.Ticks % TimeSpan.TicksPerSecond));
    }

    private static DateTimeOffset? Earlier(DateTimeOffset? one, DateTimeOffset other) => one is { } first && first < other ? first : other;

    [LoggerMessage(Level = LogLevel.Information, Message = "Read the suppliers' replies: {Filed} filed, {Waiting} to be tried again.")]
    private static partial void LogRound(ILogger logger, int filed, int waiting);

    [LoggerMessage(Level = LogLevel.Error, Message = "Reading the suppliers' replies met a failure ({ExceptionType}).")]
    private static partial void LogRoundFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A mail could not be filed ({ExceptionType}).")]
    private static partial void LogMailFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "A mail was given up after {Tries} tries: it could not be opened, or not be filed. It is still in the mailbox.")]
    private static partial void LogGivenUp(ILogger logger, int tries);
}
