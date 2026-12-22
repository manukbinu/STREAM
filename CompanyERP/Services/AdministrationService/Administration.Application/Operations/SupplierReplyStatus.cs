using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// How the reading of what suppliers answer by mail stands (docs/adr/0066), for the settings of the RFQs. The mailbox is the organization's, so this is the same in every company.
/// </summary>
/// <param name="IsEnabled">False where this installation does not read the mailbox because another one does.</param>
/// <param name="Address">The mailbox enquiries go out from and suppliers answer to; null while none is set up.</param>
/// <param name="IsReading">It is being read at this moment.</param>
/// <param name="LastReadAt">When it was last read without trouble.</param>
/// <param name="Problem">What is wrong, in words to act on; null while nothing is.</param>
/// <param name="ProblemSince">Since when reading has failed; null when it has not been tried since the problem arose.</param>
/// <param name="UnfiledCount">How many mails could not be filed, since somebody last said that they had looked: they name an RFQ and it could not be said which, or they could not be opened at all.</param>
public sealed record SupplierReplyStatus(
    bool IsEnabled,
    string? Address,
    bool IsReading,
    DateTimeOffset? LastReadAt,
    MailProblem? Problem,
    DateTimeOffset? ProblemSince,
    int UnfiledCount,
    DateTimeOffset? LastUnfiledAt);

public sealed record GetSupplierReplyStatusQuery : IQuery<SupplierReplyStatus>;

/// <summary>Has the mailbox read now. It is no transaction: the reading keeps what it finds by itself, piece by piece.</summary>
public sealed record CheckSupplierRepliesCommand : IRequest<SupplierReplyStatus>;

/// <summary>Somebody has looked in the mailbox for the mails that could not be filed: the counting starts afresh.</summary>
public sealed record ForgetUnfiledRepliesCommand : IRequest<SupplierReplyStatus>;

/// <summary>Puts the state of the reading together for whoever looks at it.</summary>
internal sealed class SupplierReplyStatusReader(IAdministrationDb db, IMailboxGateway mailbox, ISupplierReplySettings settings, TimeProvider time)
{
    public async Task<SupplierReplyStatus> ReadAsync(CancellationToken cancellationToken)
    {
        var inbox = await db.SupplierReplyInboxes.AsNoTracking().FirstOrDefaultAsync(row => row.Key == SupplierReplyInbox.OnlyKey, cancellationToken);

        // Whether it can be read is asked now, and not taken from the last round: the settings may have been put right, or spoilt, since.
        var described = await mailbox.DescribeAsync(cancellationToken);
        var problem = described.IsFailure ? new MailProblem(described.Error.Code, described.Error.Message) : described.Value.CanBeRead ? null : described.Value.ReadProblem;
        var last = inbox is { ProblemCode: { } code, ProblemMessage: { } message } ? new MailProblem(code, message) : null;

        // The settings may be right and the mail service still refuse: that is known only since it was last tried.
        problem ??= last;
        return new SupplierReplyStatus(
            settings.IsEnabled,
            described.IsSuccess ? described.Value.Address : inbox?.Address,
            inbox is not null && !inbox.CanBeClaimed(time.GetUtcNow()),
            inbox?.LastReadAt,
            problem,
            problem is null ? null : inbox?.ProblemSince,
            inbox?.UnfiledCount ?? 0,
            inbox?.LastUnfiledAt);
    }
}

internal sealed class GetSupplierReplyStatusHandler(SupplierReplyStatusReader status) : IHandler<GetSupplierReplyStatusQuery, SupplierReplyStatus>
{
    public async Task<Result<SupplierReplyStatus>> HandleAsync(GetSupplierReplyStatusQuery query, CancellationToken cancellationToken) => await status.ReadAsync(cancellationToken);
}

internal sealed class CheckSupplierRepliesHandler(ISupplierReplyReader reader, SupplierReplyStatusReader status) : IHandler<CheckSupplierRepliesCommand, SupplierReplyStatus>
{
    /// <summary>The person is waiting. A mailbox with much in it is read on after that, and the answer says that it is being read.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(40);

    public async Task<Result<SupplierReplyStatus>> HandleAsync(CheckSupplierRepliesCommand command, CancellationToken cancellationToken)
    {
        var round = await reader.ReadNowAsync(Patience, cancellationToken);
        return round == ReplyRound.Off
            ? Error.Conflict("supplier_replies.switched_off", "This installation does not read the mailbox, because another one does. It can be switched on where the application is configured.")
            : await status.ReadAsync(cancellationToken);
    }
}

internal sealed class ForgetUnfiledRepliesHandler(IAdministrationDb db, SupplierReplyStatusReader status) : IHandler<ForgetUnfiledRepliesCommand, SupplierReplyStatus>
{
    public Task<Result<SupplierReplyStatus>> HandleAsync(ForgetUnfiledRepliesCommand command, CancellationToken cancellationToken) =>
        Attempts.OfAsync<SupplierReplyStatus>(db, async () =>
        {
            if (await db.SupplierReplyInboxes.FirstOrDefaultAsync(row => row.Key == SupplierReplyInbox.OnlyKey, cancellationToken) is { UnfiledCount: > 0 } inbox)
            {
                inbox.ForgetUnfiled();
                await db.SaveChangesAsync(cancellationToken);
            }

            return await status.ReadAsync(cancellationToken);
        });
}
