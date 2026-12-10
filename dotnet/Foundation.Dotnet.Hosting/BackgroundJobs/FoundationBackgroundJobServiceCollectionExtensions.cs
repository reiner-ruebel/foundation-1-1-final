using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.Notifications;
using Foundation.Dotnet.Application.OperationDelivery;
using Foundation.Dotnet.Hosting.Identity;
using Foundation.Dotnet.Hosting.Audit;
using Foundation.Dotnet.Hosting.Notifications;
using Foundation.Dotnet.Hosting.Persistence;
using Foundation.Dotnet.Hosting.OperationDelivery;
using Foundation.Dotnet.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.BackgroundJobs;

public static class FoundationBackgroundJobServiceCollectionExtensions
{
    /// <summary>
    /// Adds one serial, exact-type fallback without enabling general job dispatch.
    /// The host must explicitly authorize this registration; handler authorization remains required.
    /// </summary>
    public static IServiceCollection AddFoundationBackgroundJobTypeDispatcher(this IServiceCollection services, string jobType)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobType);
        if (!services.Any(item => item.ImplementationInstance is BackgroundJobHandlerDescriptor handler && handler.JobType == jobType))
            throw new InvalidOperationException("A scoped dispatcher requires an already registered job handler.");
        if (services.Any(item => item.ImplementationInstance is JobTypeDispatcherRegistration registration && registration.JobType == jobType))
            return services;
        services.AddSingleton(new JobTypeDispatcherRegistration(jobType));
        services.AddSingleton<IHostedService>(provider => new FoundationBackgroundJobWorker(
            provider.GetRequiredService<IServiceScopeFactory>(), provider.GetRequiredService<IBackgroundJobStore>(),
            provider.GetRequiredService<IBackgroundJobHandlerRegistry>(), provider.GetRequiredService<IOptionsMonitor<FoundationBackgroundJobOptions>>(),
            provider.GetRequiredService<IHostEnvironment>(), provider.GetRequiredService<IFoundationAmbientExecutionContextAccessor>(),
            provider.GetRequiredService<ILogger<FoundationBackgroundJobWorker>>(), jobType));
        return services;
    }

    public static IServiceCollection AddFoundationBackgroundJobs(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationBackgroundJobOptions>()
            .BindConfiguration(FoundationBackgroundJobOptions.SectionName)
            .Validate(options => options.PollIntervalSeconds > 0, "Foundation:BackgroundJobs:PollIntervalSeconds must be greater than zero.")
            .Validate(options => options.MaxConcurrentJobs > 0, "Foundation:BackgroundJobs:MaxConcurrentJobs must be greater than zero.")
            .Validate(options => options.LeaseDurationSeconds > 0, "Foundation:BackgroundJobs:LeaseDurationSeconds must be greater than zero.")
            .Validate(options => options.HeartbeatIntervalSeconds > 0, "Foundation:BackgroundJobs:HeartbeatIntervalSeconds must be greater than zero.")
            .Validate(options => options.DefaultMaxAttempts > 0, "Foundation:BackgroundJobs:DefaultMaxAttempts must be greater than zero.")
            .Validate(options => options.LiveStatusProgressNotificationMinSeconds > 0, "Foundation:BackgroundJobs:LiveStatusProgressNotificationMinSeconds must be greater than zero.")
            .ValidateOnStart();

        services.AddHttpContextAccessor();
        services.TryAddSingleton<IFoundationAmbientExecutionContextAccessor, FoundationAmbientExecutionContextAccessor>();
        services.TryAddScoped<ICurrentExecutionContext, AmbientCurrentExecutionContext>();
        services.TryAddSingleton<IBackgroundJobHandlerRegistry, FoundationBackgroundJobHandlerRegistry>();
        services.TryAddScoped<IBackgroundJobClient, SqlBackgroundJobClient>();
        services.TryAddScoped<IBackgroundJobQueryService, SqlBackgroundJobQueryService>();
        services.TryAddScoped<IBackgroundJobStatusBatchQueryService, SqlBackgroundJobQueryService>();
        services.TryAddScoped<IFoundationImpersonatedBackgroundJobPolicy, DefaultImpersonatedBackgroundJobPolicy>();
        services.TryAddScoped<IBackgroundOperationQueryService, SqlBackgroundJobQueryService>();
        services.TryAddScoped<IBackgroundOperationMaintenanceService, SqlBackgroundOperationMaintenanceService>();
        services.TryAddScoped<IBackgroundJobNotificationSink, LogBackgroundJobNotificationSink>();
        services.TryAddSingleton<IBackgroundJobStore, SqlBackgroundJobStore>();
        services.AddFoundationSql(configuration);
        services.AddFoundationOperationDelivery(configuration);
        services.AddFoundationLiveOperationStatus();

        services.AddHostedService<FoundationBackgroundJobWorker>();
        services.AddFoundationBackgroundJobHandler<SampleDelayJobHandler, SampleDelayJobPayload>(SampleDelayJobHandler.JobType);
        services.AddFoundationBackgroundJobHandler<FoundationAuthAbuseEvidenceRetentionJobHandler, FoundationAuthAbuseEvidenceRetentionJobPayload>(
            FoundationAuthAbuseEvidenceRetentionJobHandler.JobType);
        services.AddFoundationBackgroundJobHandler<FoundationNotificationEmailDeliveryJobHandler, FoundationNotificationEmailDeliveryJobPayload>(
            FoundationNotificationEmailDeliveryJobPayload.JobType);
        services.AddFoundationBackgroundJobHandler<FoundationDistributionEmailDeliveryJobHandler, FoundationDistributionEmailDeliveryJobPayload>(
            FoundationDistributionEmailDeliveryJobPayload.JobType);

        return services;
    }

    private sealed class DefaultImpersonatedBackgroundJobPolicy : IFoundationImpersonatedBackgroundJobPolicy
    {
        public Task<bool> CanExecuteAsync(
            FoundationImpersonatedBackgroundJobAuthorizationRequest request,
            CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    public static IServiceCollection AddFoundationBackgroundJobHandler<THandler, TPayload>(
        this IServiceCollection services,
        string jobType)
        where THandler : class, IBackgroundJobHandler<TPayload>
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobType);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBackgroundJobHandler<TPayload>, THandler>());
        services.TryAddScoped<THandler>();
        services.AddSingleton(new BackgroundJobHandlerDescriptor(jobType, typeof(TPayload), typeof(THandler)));

        return services;
    }

    private sealed class AmbientCurrentExecutionContext(
        IFoundationAmbientExecutionContextAccessor accessor) : ICurrentExecutionContext
    {
        private FoundationExecutionContextSnapshot? Current => accessor.Current;
        public string? CorrelationId => Current?.CorrelationId;
        public string? TraceId => Current?.TraceId;
        public string? RequestId => Current?.RequestId;
        public string? UserId => Current?.UserId;
        public string? UserName => Current?.UserName;
        public string? CompanyId => Current?.CompanyId;
        public string? CompanyName => Current?.CompanyName;
        public bool IsAuthenticated => Current?.UserId is not null;
        public string? RemoteIpAddress => null;
        public string? UserAgent => null;
        public FoundationImpersonationContextDto? ImpersonationContext => Current?.ImpersonationContext;
    }
}
