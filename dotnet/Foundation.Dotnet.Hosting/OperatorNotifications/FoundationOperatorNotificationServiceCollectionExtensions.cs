using Foundation.Dotnet.Application.OperatorNotifications;
using Foundation.Dotnet.Infrastructure.OperatorNotifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Foundation.Dotnet.Hosting.OperatorNotifications;

public static class FoundationOperatorNotificationServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationOperatorNotifications(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationOperatorNotificationOptions>()
            .BindConfiguration(FoundationOperatorNotificationOptions.SectionName)
            .ValidateOnStart();

        services.AddLogging();
        services.AddSingleton<IFoundationOperatorEventManifestRegistry, FoundationOperatorEventManifestRegistry>();
        services.AddSingleton<IFoundationOperatorNotificationRecipientResolver, FoundationOperatorNotificationRecipientResolver>();
        services.AddSingleton<IFoundationOperatorNotificationReadinessEvaluator, FoundationOperatorNotificationReadinessEvaluator>();
        services.AddSingleton<IFoundationOperatorNotificationSuppressionStore, FoundationOperatorNotificationInMemorySuppressionStore>();
        services.AddSingleton<IFoundationOperatorNotificationDeliveryAdapter, FoundationOperatorNotificationFileDeliveryAdapter>();
        services.AddSingleton<IFoundationOperatorNotificationDeliveryAdapter, FoundationOperatorNotificationApplicationMailDeliveryAdapter>();
        services.AddSingleton<IFoundationOperatorNotificationDispatcher, FoundationOperatorNotificationDispatcher>();

        return services;
    }
}
