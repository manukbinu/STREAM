using System.Reflection;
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

    private static object Decorate(IServiceProvider provider, Type implementation, Type handlerInterface)
    {
        var typeArguments = handlerInterface.GetGenericArguments();
        var handler = provider.GetRequiredService(implementation);

        var validating = ActivatorUtilities.CreateInstance(
            provider, typeof(ValidationHandlerDecorator<,>).MakeGenericType(typeArguments), handler);

        return ActivatorUtilities.CreateInstance(
            provider, typeof(LoggingHandlerDecorator<,>).MakeGenericType(typeArguments), validating);
    }
}
