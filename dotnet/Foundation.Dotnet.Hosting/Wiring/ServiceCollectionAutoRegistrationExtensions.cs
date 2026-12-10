using Foundation.Dotnet.Application.DependencyInjection;
using Foundation.Dotnet.Application.Validation;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace Foundation.Dotnet.Hosting.Wiring;

public static class ServiceCollectionAutoRegistrationExtensions
{
    public static IServiceCollection AddAutoDependencies(
        this IServiceCollection services,
        params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assemblies);

        foreach (var assembly in assemblies.Where(a => a is not null).Distinct())
        {
            RegisterFromAssembly(services, assembly);
        }

        return services;
    }

    private static void RegisterFromAssembly(
        IServiceCollection services,
        Assembly assembly)
    {
        var types = assembly.GetTypes()
            .Where(t =>
                t.IsClass &&
                !t.IsAbstract &&
                !t.IsGenericTypeDefinition)
            .ToList();

        foreach (var implementationType in types)
        {
            RegisterValidators(services, implementationType);

            var interfaces = implementationType.GetInterfaces();
            var lifetime = ResolveLifetime(interfaces);
            if (lifetime is null)
            {
                continue;
            }

            var serviceInterfaces = interfaces
                .Except(
                [
                    typeof(ITransientDependency),
                    typeof(IScopedDependency),
                    typeof(ISingletonDependency)
                ])
                .Where(i => !IsValidatorInterface(i))
                .ToList();

            if (serviceInterfaces.Count == 0)
            {
                TryAddDescriptor(
                    services,
                    implementationType,
                    implementationType,
                    lifetime.Value);
            }
            else
            {
                foreach (var serviceInterface in serviceInterfaces)
                {
                    TryAddDescriptor(
                        services,
                        serviceInterface,
                        implementationType,
                        lifetime.Value);
                }
            }
        }
    }

    private static void RegisterValidators(
        IServiceCollection services,
        Type implementationType)
    {
        var validatorInterfaces = implementationType.GetInterfaces()
            .Where(IsValidatorInterface)
            .ToList();

        foreach (var validatorInterface in validatorInterfaces)
        {
            TryAddDescriptor(
                services,
                validatorInterface,
                implementationType,
                ServiceLifetime.Scoped);
        }
    }

    private static ServiceLifetime? ResolveLifetime(IReadOnlyCollection<Type> interfaces)
    {
        if (interfaces.Contains(typeof(ITransientDependency)))
        {
            return ServiceLifetime.Transient;
        }

        if (interfaces.Contains(typeof(IScopedDependency)))
        {
            return ServiceLifetime.Scoped;
        }

        if (interfaces.Contains(typeof(ISingletonDependency)))
        {
            return ServiceLifetime.Singleton;
        }

        return null;
    }

    private static bool IsValidatorInterface(Type type)
    {
        return type.IsGenericType &&
               type.GetGenericTypeDefinition() == typeof(IValidator<>);
    }

    private static void TryAddDescriptor(
        IServiceCollection services,
        Type serviceType,
        Type implementationType,
        ServiceLifetime lifetime)
    {
        var alreadyRegistered = services.Any(d =>
            d.ServiceType == serviceType &&
            d.ImplementationType == implementationType);

        if (alreadyRegistered)
        {
            return;
        }

        services.Add(new ServiceDescriptor(
            serviceType,
            implementationType,
            lifetime));
    }
}
