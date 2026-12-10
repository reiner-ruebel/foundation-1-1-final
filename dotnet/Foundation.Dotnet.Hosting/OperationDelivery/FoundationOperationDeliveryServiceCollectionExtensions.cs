using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.OperationDelivery;
using Foundation.Dotnet.Infrastructure.Delivery;
using Foundation.Dotnet.Infrastructure.OperationDelivery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Foundation.Dotnet.Hosting.OperationDelivery;

public static class FoundationOperationDeliveryServiceCollectionExtensions
{
    /// <summary>
    /// Adds only generic durable operation-delivery mechanics. A consuming
    /// application remains responsible for registering code-owned templates,
    /// producers, recipients, action policy, and evidence policy.
    /// </summary>
    public static IServiceCollection AddFoundationOperationDelivery(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationOperationDeliveryDispatchOptions>()
            .Bind(configuration.GetSection(FoundationOperationDeliveryDispatchOptions.SectionName))
            .Validate(
                options => options.PollIntervalMilliseconds is >= FoundationOperationDeliveryDispatchOptions.MinimumPollIntervalMilliseconds and <= FoundationOperationDeliveryDispatchOptions.MaximumPollIntervalMilliseconds,
                $"Foundation:OperationDelivery:PollIntervalMilliseconds must be between {FoundationOperationDeliveryDispatchOptions.MinimumPollIntervalMilliseconds} and {FoundationOperationDeliveryDispatchOptions.MaximumPollIntervalMilliseconds}.")
            .Validate(
                options => options.LeaseDurationSeconds is >= FoundationOperationDeliveryDispatchOptions.MinimumLeaseDurationSeconds and <= FoundationOperationDeliveryDispatchOptions.MaximumLeaseDurationSeconds,
                $"Foundation:OperationDelivery:LeaseDurationSeconds must be between {FoundationOperationDeliveryDispatchOptions.MinimumLeaseDurationSeconds} and {FoundationOperationDeliveryDispatchOptions.MaximumLeaseDurationSeconds}.")
            .Validate(
                options => options.MaxItemsPerPoll is >= FoundationOperationDeliveryDispatchOptions.MinimumItemsPerPoll and <= FoundationOperationDeliveryDispatchOptions.MaximumItemsPerPoll,
                $"Foundation:OperationDelivery:MaxItemsPerPoll must be between {FoundationOperationDeliveryDispatchOptions.MinimumItemsPerPoll} and {FoundationOperationDeliveryDispatchOptions.MaximumItemsPerPoll}.")
            .ValidateOnStart();

        services.AddOptions<FoundationDeliveryOptions>().BindConfiguration(FoundationDeliveryOptions.SectionName);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<FoundationSmtpDeliveryService>();
        services.TryAddScoped<IFoundationSmtpSender, FoundationSmtpSender>();
        services.TryAddScoped<FoundationGmailDeliveryService>();
        services.TryAddScoped<IFoundationGmailSender, FoundationGmailSender>();
        services.TryAddScoped<IFoundationOperationDeliveryMultipartSender, FoundationOperationMailSender>();
        services.TryAddSingleton<IFoundationOperationDeliveryTemplateCatalog, FoundationOperationDeliveryTemplateCatalog>();
        services.TryAddScoped<IFoundationOperationDeliveryIntentService, SqlFoundationOperationDeliveryIntentService>();
        services.TryAddScoped<IFoundationDistributionEmailIntentPublisher, FoundationDistributionEmailIntentPublisher>();
        services.TryAddScoped<IFoundationDistributionEmailDeliveryResolver, FoundationDistributionEmailDeliveryResolver>();
        services.TryAddScoped<IFoundationOperationDeliveryOutboxProcessor, SqlFoundationOperationDeliveryOutboxProcessor>();
        services.TryAddScoped<IFoundationOperationDeliveryEvidenceQueryService, SqlFoundationOperationDeliveryEvidenceQueryService>();
        services.TryAddSingleton<IFoundationOperationDeliveryActionResolver, DefaultFoundationOperationDeliveryActionResolver>();
        services.TryAddSingleton<IFoundationOperationDeliveryEvidenceAuthorizer, DefaultFoundationOperationDeliveryEvidenceAuthorizer>();
        services.AddHostedService<FoundationOperationDeliveryOutboxDispatcher>();

        return services;
    }

    /// <summary>
    /// This is the sole publication mechanism: the host registers immutable
    /// template source in developer-controlled startup code. No endpoint,
    /// settings editor, or runtime write API exists.
    /// </summary>
    public static IServiceCollection AddDeveloperPublishedOperationDeliveryTemplate(
        this IServiceCollection services,
        FoundationOperationDeliveryTemplate template)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(template);
        services.AddSingleton(template);
        return services;
    }
}
