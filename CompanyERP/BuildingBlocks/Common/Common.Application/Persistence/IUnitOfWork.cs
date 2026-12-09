namespace CompanyERP.Common.Application.Persistence;

/// <summary>
/// The service's database as a unit of work. Handlers depend on this (or a service-specific interface that extends it), never on
/// a concrete DbContext. Commands run inside a transaction automatically (see the transaction decorator).
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    bool HasActiveTransaction { get; }

    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);
}

/// <summary>A started transaction. Disposing it without calling <see cref="CommitAsync"/> rolls it back.</summary>
public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);
}
