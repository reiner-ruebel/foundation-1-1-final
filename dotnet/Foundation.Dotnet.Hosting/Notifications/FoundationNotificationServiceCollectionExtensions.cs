using Foundation.Dotnet.Application.Notifications;
using Foundation.Dotnet.Infrastructure.Notifications;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Foundation.Dotnet.Hosting.Notifications;

public static class FoundationNotificationServiceCollectionExtensions
{
    /// <summary>
    /// Adds generic authenticated notification state only. It intentionally
    /// adds no producer, UI, configuration, or destination policy;
    /// applications must compose those later and explicitly.
    /// </summary>
    public static IServiceCollection AddFoundationNotifications(
        this IServiceCollection services,
        Action<FoundationNotificationOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new FoundationNotificationOptions();
        configure?.Invoke(options);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSignalR();
        services.TryAddSingleton<IFoundationNotificationInvalidationPublisher, SignalRFoundationNotificationInvalidationPublisher>();
        services.TryAddScoped<FoundationNotificationInvalidationCommitTracker>();
        services.TryAddScoped<FoundationNotificationSaveChangesInterceptor>();
        services.TryAddScoped<FoundationNotificationTransactionInterceptor>();
        if (!services.Any(descriptor =>
            descriptor.ServiceType == typeof(FoundationNotificationInterceptorRegistrationMarker)))
        {
            services.AddSingleton<FoundationNotificationInterceptorRegistrationMarker>();
            services.ConfigureDbContext<FoundationDbContext>((provider, dbOptions) =>
                dbOptions.AddInterceptors(
                    provider.GetRequiredService<FoundationNotificationSaveChangesInterceptor>(),
                    provider.GetRequiredService<FoundationNotificationTransactionInterceptor>()));
        }
        services.TryAddSingleton<IFoundationNotificationDestinationResolver, DefaultFoundationNotificationDestinationResolver>();
        services.TryAddSingleton<IFoundationNotificationDescriptorRegistry>(
            new FoundationNotificationDescriptorRegistry(options.Descriptors));
        services.TryAddScoped<SqlFoundationNotificationService>();
        services.TryAddScoped<IFoundationNotificationPublisher>(provider =>
            provider.GetRequiredService<SqlFoundationNotificationService>());
        services.TryAddScoped<IFoundationNotificationUnitOfWorkPublisher>(provider =>
            provider.GetRequiredService<SqlFoundationNotificationService>());
        services.TryAddScoped<IFoundationNotificationEmailIntentPublisher, SqlFoundationNotificationEmailIntentPublisher>();
        services.TryAddScoped<IFoundationNotificationEmailDeliveryResolver, SqlFoundationNotificationEmailDeliveryResolver>();
        services.TryAddScoped<IFoundationNotificationRecipientService>(provider =>
            provider.GetRequiredService<SqlFoundationNotificationService>());
        services.TryAddScoped<IFoundationNotificationDestinationService>(provider =>
            provider.GetRequiredService<SqlFoundationNotificationService>());
        services.TryAddScoped<SqlFoundationNotificationRetentionService>();
        services.AddHostedService<FoundationNotificationRetentionWorker>();

        return services;
    }
}

internal sealed class FoundationNotificationInterceptorRegistrationMarker;

/// <summary>
/// Service-composition-only registration for generic, stable notification
/// descriptors. The registry is finite for a process lifetime and publishes
/// only GUID-derived opaque storage values.
/// </summary>
public sealed class FoundationNotificationOptions
{
    private readonly List<FoundationNotificationDescriptor> descriptors =
        [
            FoundationNotificationDescriptors.Generic,
            FoundationNotificationDescriptors.TableImportCompleted
        ];

    internal IReadOnlyCollection<FoundationNotificationDescriptor> Descriptors => descriptors;

    public void RegisterDescriptor(FoundationNotificationDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        if (descriptors.Any(candidate => candidate.StableId == descriptor.StableId))
        {
            throw new ArgumentException("The notification descriptor is already registered.", nameof(descriptor));
        }

        descriptors.Add(descriptor);
    }
}
