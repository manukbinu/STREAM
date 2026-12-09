using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.BuildingBlocks.Tests.TestSupport.TestCancellation;

namespace CompanyERP.BuildingBlocks.Tests.Application;

public sealed record GreetCommand(string? Name, GreetAddress? Address) : ICommand<string>;

public sealed record GreetAddress(string? PostalCode);

public sealed class GreetCommandHandler : IHandler<GreetCommand, string>
{
    public Task<Result<string>> HandleAsync(GreetCommand request, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success($"Hello {request.Name}"));
}

public sealed class GreetCommandValidator : AbstractValidator<GreetCommand>
{
    public GreetCommandValidator()
    {
        RuleFor(command => command.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(command => command.Address!.PostalCode).NotEmpty().When(command => command.Address is not null);
    }
}

public sealed class HandlerPipelineTests
{
    private static IHandler<GreetCommand, string> Resolve()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHandlersFromAssembly(typeof(GreetCommandHandler).Assembly);

        return services.BuildServiceProvider().GetRequiredService<IHandler<GreetCommand, string>>();
    }

    [Fact]
    public async Task A_valid_request_reaches_the_handler()
    {
        var result = await Resolve().HandleAsync(new GreetCommand("Ada", null), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe("Hello Ada");
    }

    [Fact]
    public async Task An_invalid_request_never_reaches_the_handler_and_returns_field_errors()
    {
        var result = await Resolve().HandleAsync(new GreetCommand("", null), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Error.Type.ShouldBe(ErrorType.Validation);
        result.Error.Code.ShouldBe(ValidationErrors.Code);
        result.Error.FieldErrors.ShouldNotBeNull();
        result.Error.FieldErrors["name"].ShouldBe(["Name is required."]);
    }

    [Fact]
    public async Task Nested_property_errors_use_camel_case_paths()
    {
        var result = await Resolve().HandleAsync(new GreetCommand("Ada", new GreetAddress("")), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Error.FieldErrors.ShouldNotBeNull();
        result.Error.FieldErrors.Keys.ShouldContain("address.postalCode");
    }

    [Fact]
    public void Handlers_are_wrapped_in_the_standard_decorators()
    {
        var handler = Resolve();

        handler.GetType().Name.ShouldStartWith("LoggingHandlerDecorator");
        handler.ShouldNotBeOfType<GreetCommandHandler>();
    }
}
