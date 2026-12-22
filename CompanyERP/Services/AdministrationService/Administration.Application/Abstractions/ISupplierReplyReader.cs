namespace CompanyERP.Administration.Application.Abstractions;

/// <summary>How a round of reading the organization's mailbox ended.</summary>
public enum ReplyRound
{
    /// <summary>The mailbox was read, and everything in it that belongs to an RFQ is on its quotation.</summary>
    Read,

    /// <summary>Somebody else is reading it at this moment.</summary>
    Busy,

    /// <summary>It could not be read. What is wrong is kept, for the settings of the RFQs to show.</summary>
    Failed,

    /// <summary>This installation does not read it (<see cref="ISupplierReplySettings.IsEnabled"/>).</summary>
    Off,
}

/// <summary>
/// Reads what suppliers answer to the organization's mailbox, and files it (docs/adr/0066). The worker asks for it every few minutes and a person may ask for it at once; there is one round at a time, however
/// many ask, in however many processes.
/// </summary>
public interface ISupplierReplyReader
{
    Task<ReplyRound> ReadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Has a round done at once because a person asks, and waits for it this long at most. The round belongs to nobody: what it files is not that person's work, and it goes on when they go away.
    /// </summary>
    /// <returns>How it ended; <see cref="ReplyRound.Busy"/> also when it is still at work after that time.</returns>
    Task<ReplyRound> ReadNowAsync(TimeSpan wait, CancellationToken cancellationToken);
}
