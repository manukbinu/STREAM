using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Application;

public sealed record PostReceiptCommand(DateOnly TransactionDate, string? Memo) : ICommand<string>, IPostsToPeriod;

public sealed class PostReceiptValidator : AbstractValidator<PostReceiptCommand>
{
    public PostReceiptValidator() => RuleFor(command => command.Memo).NotEmpty().WithMessage("A memo is required.");
}

public sealed class PostingProbe
{
    public int Posted { get; set; }
}

public sealed class PostReceiptHandler(PostingProbe probe) : IHandler<PostReceiptCommand, string>
{
    public Task<Result<string>> HandleAsync(PostReceiptCommand request, CancellationToken cancellationToken)
    {
        probe.Posted++;
        return Task.FromResult(Result.Success("posted"));
    }
}

/// <summary>A command that posts to a financial period is refused before its handler runs, with a code and words a person can act on.</summary>
public sealed class PostingGuardTests
{
    private static readonly DateOnly December15 = new(2026, 12, 15);

    private sealed class Periods : IFinancialPeriodLookup
    {
        public Dictionary<long, FinancialPeriodInfo> Known { get; } = [];

        public Task<FinancialPeriodInfo?> FindAsync(long periodId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Known.GetValueOrDefault(periodId));
    }

    private sealed class Harness
    {
        public Harness()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(Probe);
            services.AddSingleton(Org);
            services.AddSingleton<IOrgContext>(Org);
            services.AddSingleton<IFinancialPeriodLookup>(Lookup);
            services.AddHandlersFromAssembly(typeof(PostReceiptHandler).Assembly);
            Handler = services.BuildServiceProvider().GetRequiredService<IHandler<PostReceiptCommand, string>>();
        }

        public PostingProbe Probe { get; } = new();

        public OrgContext Org { get; } = new();

        public Periods Lookup { get; } = new();

        public IHandler<PostReceiptCommand, string> Handler { get; }

        public Harness WithPeriod(long id, FinancialPeriodStatus status = FinancialPeriodStatus.Open, bool active = true, long company = 1)
        {
            Lookup.Known[id] = new FinancialPeriodInfo(id, company, "2026-12", "December 2026", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), status, active);
            return this;
        }

        public Task<Result<string>> PostAsync(DateOnly? date = null, string? memo = "payment") =>
            Handler.HandleAsync(new PostReceiptCommand(date ?? December15, memo), Ct);
    }

    [Fact]
    public async Task An_open_period_and_a_date_inside_it_reach_the_handler()
    {
        var harness = new Harness().WithPeriod(1052);
        harness.Org.SetScoped(1, branchId: 10, financialPeriodId: 1052);

        var result = await harness.PostAsync();

        result.IsSuccess.ShouldBeTrue();
        harness.Probe.Posted.ShouldBe(1);
    }

    [Fact]
    public async Task With_no_period_selected_the_handler_is_never_reached_and_the_person_is_told_to_select_one()
    {
        var harness = new Harness();
        harness.Org.SetScoped(1);

        var result = await harness.PostAsync();

        result.Error.Code.ShouldBe(ContextCodes.PeriodRequired);
        result.Error.Type.ShouldBe(ErrorType.Validation);
        harness.Probe.Posted.ShouldBe(0);
    }

    [Fact]
    public async Task With_no_company_the_handler_is_never_reached()
    {
        var harness = new Harness();

        (await harness.PostAsync()).Error.Code.ShouldBe(ContextCodes.CompanyRequired);
        harness.Probe.Posted.ShouldBe(0);
    }

    [Fact]
    public async Task A_period_that_does_not_exist_or_belongs_to_another_company_is_unavailable()
    {
        var harness = new Harness().WithPeriod(2000, company: 2);

        harness.Org.SetScoped(1, financialPeriodId: 999);
        (await harness.PostAsync()).Error.Code.ShouldBe(ContextCodes.PeriodUnavailable);

        harness.Org.SetScoped(1, financialPeriodId: 2000);
        (await harness.PostAsync()).Error.Code.ShouldBe(ContextCodes.PeriodUnavailable);

        harness.Probe.Posted.ShouldBe(0);
    }

    [Theory]
    [InlineData(FinancialPeriodStatus.Draft, true, PeriodCodes.NotOpen)]
    [InlineData(FinancialPeriodStatus.Open, false, PeriodCodes.NotOpen)]
    [InlineData(FinancialPeriodStatus.Closed, true, PeriodCodes.Closed)]
    [InlineData(FinancialPeriodStatus.Locked, true, PeriodCodes.Locked)]
    public async Task A_period_that_is_not_open_refuses_the_command_with_its_own_code(FinancialPeriodStatus status, bool active, string code)
    {
        var harness = new Harness().WithPeriod(1052, status, active);
        harness.Org.SetScoped(1, financialPeriodId: 1052);

        var result = await harness.PostAsync();

        result.Error.Code.ShouldBe(code);
        result.Error.Type.ShouldBe(ErrorType.BusinessRule);
        harness.Probe.Posted.ShouldBe(0);
    }

    [Fact]
    public async Task A_date_outside_the_period_is_reported_on_the_date_field()
    {
        var harness = new Harness().WithPeriod(1052);
        harness.Org.SetScoped(1, financialPeriodId: 1052);

        var result = await harness.PostAsync(new DateOnly(2027, 1, 2));

        result.Error.Code.ShouldBe(PeriodCodes.DateOutOfRange);
        result.Error.FieldErrors.ShouldNotBeNull().ShouldContainKey("transactionDate");
        harness.Probe.Posted.ShouldBe(0);
    }

    [Fact]
    public async Task Mistakes_in_the_command_itself_are_reported_before_the_period_is_looked_at()
    {
        var harness = new Harness().WithPeriod(1052, FinancialPeriodStatus.Closed);
        harness.Org.SetScoped(1, financialPeriodId: 1052);

        var result = await harness.PostAsync(memo: "");

        result.Error.Type.ShouldBe(ErrorType.Validation);
        result.Error.FieldErrors!["memo"].ShouldBe(["A memo is required."]);
    }

    [Fact]
    public async Task Background_work_names_its_own_period_and_is_left_to_the_data_layer()
    {
        var harness = new Harness(); // no period known at all
        harness.Org.SetSystem(SystemScopeReasons.Maintenance);

        (await harness.PostAsync()).IsSuccess.ShouldBeTrue();
        harness.Probe.Posted.ShouldBe(1);
    }
}
