namespace CompanyERP.SharedKernel.Activity;

/// <summary>
/// What an operator may do about a service's outbox: put the events that were parked (refused repeatedly by their receiver) back in the queue, once whatever
/// was wrong at the receiving end has been put right. Implemented next to the outbox, in the persistence layer; the web layer reaches it through here, so that it
/// does not have to know about the database.
/// </summary>
public interface IOutboxMaintenance
{
    /// <summary>Puts every parked event back in the queue with its attempts forgotten, and says how many. Nothing is ever dropped.</summary>
    Task<int> RequeueParkedAsync(CancellationToken cancellationToken = default);
}
