using CompanyERP.Common.Application.Messaging;
using CompanyERP.Common.Application.Persistence;
using CompanyERP.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Application;

public sealed record SaveThing(string Outcome) : ICommand<int>;

public sealed record ReadThing : IQuery<int>;

public sealed class SaveThingHandler : IHandler<SaveThing, int>
{
    public Task<Result<int>> HandleAsync(SaveThing request, CancellationToken cancellationToken) => request.Outcome switch
    {
        "ok" => Task.FromResult(Result.Success(7)),
        "fail" => Task.FromResult(Result.Failure<int>(Error.Conflict("thing.duplicate", "Already there."))),
        _ => throw new InvalidOperationException("boom"),
    };
}

public sealed class ReadThingHandler : IHandler<ReadThing, int>
{
    public Task<Result<int>> HandleAsync(ReadThing request, CancellationToken cancellationToken) => Task.FromResult(Result.Success(1));
}

public sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Begun { get; private set; }

    public int Committed { get; private set; }

    public int RolledBack { get; private set; }

    public bool HasActiveTransaction { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        Begun++;
        HasActiveTransaction = true;
        return Task.FromResult<IUnitOfWorkTransaction>(new FakeTransaction(this));
    }

    private sealed class FakeTransaction(FakeUnitOfWork owner) : IUnitOfWorkTransaction
    {
        private bool _committed;

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            _committed = true;
            owner.Committed++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            if (!_committed)
            {
                owner.RolledBack++;
            }

            owner.HasActiveTransaction = false;
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Commands run in one transaction that commits on success and rolls back on a failed result or an exception.</summary>
public sealed class TransactionDecoratorTests
{
    private static (ServiceProvider Provider, FakeUnitOfWork Unit) Build(bool withUnitOfWork = true)
    {
        var unit = new FakeUnitOfWork();
        var services = new ServiceCollection();
        services.AddLogging();
        if (withUnitOfWork)
        {
            services.AddSingleton<IUnitOfWork>(unit);
        }

        services.AddHandlersFromAssembly(typeof(SaveThingHandler).Assembly);
        return (services.BuildServiceProvider(), unit);
    }

    [Fact]
    public async Task A_successful_command_commits()
    {
        var (provider, unit) = Build();
        var handler = provider.GetRequiredService<IHandler<SaveThing, int>>();

        var result = await handler.HandleAsync(new SaveThing("ok"), Ct);

        result.IsSuccess.ShouldBeTrue();
        (unit.Begun, unit.Committed, unit.RolledBack).ShouldBe((1, 1, 0));
    }

    [Fact]
    public async Task A_failed_result_rolls_everything_back()
    {
        var (provider, unit) = Build();
        var handler = provider.GetRequiredService<IHandler<SaveThing, int>>();

        var result = await handler.HandleAsync(new SaveThing("fail"), Ct);

        result.IsFailure.ShouldBeTrue();
        (unit.Begun, unit.Committed, unit.RolledBack).ShouldBe((1, 0, 1));
    }

    [Fact]
    public async Task An_exception_rolls_everything_back_and_propagates()
    {
        var (provider, unit) = Build();
        var handler = provider.GetRequiredService<IHandler<SaveThing, int>>();

        await Should.ThrowAsync<InvalidOperationException>(() => handler.HandleAsync(new SaveThing("throw"), Ct));

        (unit.Begun, unit.Committed, unit.RolledBack).ShouldBe((1, 0, 1));
    }

    [Fact]
    public async Task A_query_never_opens_a_transaction()
    {
        var (provider, unit) = Build();
        var handler = provider.GetRequiredService<IHandler<ReadThing, int>>();

        (await handler.HandleAsync(new ReadThing(), Ct)).IsSuccess.ShouldBeTrue();

        unit.Begun.ShouldBe(0);
    }

    [Fact]
    public async Task A_command_called_inside_an_open_transaction_joins_it_instead_of_nesting()
    {
        var (provider, unit) = Build();
        var handler = provider.GetRequiredService<IHandler<SaveThing, int>>();

        await using var outer = await unit.BeginTransactionAsync(Ct);
        await handler.HandleAsync(new SaveThing("ok"), Ct);

        unit.Begun.ShouldBe(1, "no second transaction was started");
        unit.Committed.ShouldBe(0, "committing is the outer owner's decision");
    }

    [Fact]
    public async Task A_service_without_a_database_still_works_and_simply_has_no_transaction()
    {
        var (provider, unit) = Build(withUnitOfWork: false);
        var handler = provider.GetRequiredService<IHandler<SaveThing, int>>();

        (await handler.HandleAsync(new SaveThing("ok"), Ct)).Value.ShouldBe(7);

        unit.Begun.ShouldBe(0);
    }
}
