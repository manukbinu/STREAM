using System.Reflection;
using CompanyERP.Common.Application.Persistence;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CompanyERP.Common.Application.Messaging;

public static class HandlerRegistration
{
    /// <summary>
    /// Registers every <see cref="IHandler{TRequest, TResponse}"/> and FluentValidation validator in <paramref name="assembly"/>.
    /// Resolving the handler interface returns the handler wrapped as Logging(Validation(handler)).
    /// </summary>
    public static IServiceCollection AddHandlersFromAssembly(this IServiceCollection services, Assembly assembly)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        foreach (var implementation in assembly.GetTypes().Where(IsConcreteClass))
        {
            foreach (var handlerInterface in implementation.GetInterfaces().Where(IsHandlerInterface))
            {
                services.TryAddScoped(implementation);
                services.AddScoped(handlerInterface, provider => Decorate(provider, implementation, handlerInterface));
            }
        }

        return services;
    }

    private static bool IsConcreteClass(Type type) =>
        type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false };

    private static bool IsHandlerInterface(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IHandler<,>);

    /// <summary>
    /// Resolving a handler yields Logging(Validation(Transaction(handler))); the transaction layer applies to commands only. A command that
    /// posts to a financial period (<see cref="IPostsToPeriod"/>) also gets the posting guard, after validation and before the transaction opens.
    /// </summary>
    private static object Decorate(IServiceProvider provider, Type implementation, Type handlerInterface)
    {
        var typeArguments = handlerInterface.GetGenericArguments();
        var handler = provider.GetRequiredService(implementation);

        var isCommand = typeof(ICommand<>).MakeGenericType(typeArguments[1]).IsAssignableFrom(typeArguments[0]);
        var unitOfWork = isCommand ? provider.GetService<IUnitOfWork>() : null;

        var current = handler;
        if (unitOfWork is not null)
        {
            current = ActivatorUtilities.CreateInstance(
                provider, typeof(TransactionHandlerDecorator<,>).MakeGenericType(typeArguments), current);
        }

        if (typeof(IPostsToPeriod).IsAssignableFrom(typeArguments[0]))
        {
            current = ActivatorUtilities.CreateInstance(
                provider, typeof(PostingGuardHandlerDecorator<,>).MakeGenericType(typeArguments), current);
        }

        current = ActivatorUtilities.CreateInstance(
            provider, typeof(ValidationHandlerDecorator<,>).MakeGenericType(typeArguments), current);

        return ActivatorUtilities.CreateInstance(
            provider, typeof(LoggingHandlerDecorator<,>).MakeGenericType(typeArguments), current);
    }
}
