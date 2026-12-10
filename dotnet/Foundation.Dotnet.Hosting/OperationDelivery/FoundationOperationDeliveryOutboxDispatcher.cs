using Foundation.Dotnet.Application.OperationDelivery;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.OperationDelivery;

/// <summary>
/// Owns only the host polling boundary. Durable claim, fence, retry, and
/// dead-letter transitions remain exclusively in the outbox processor.
/// </summary>
internal sealed class FoundationOperationDeliveryOutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<FoundationOperationDeliveryDispatchOptions> options,
    TimeProvider timeProvider,
    ILogger<FoundationOperationDeliveryOutboxDispatcher> logger) : BackgroundService
{
    private static readonly TimeSpan FaultRecoveryBackoff = TimeSpan.FromMilliseconds(100);

    // A GUID-only suffix keeps every process identity distinct while remaining
    // well below the persisted LeaseOwner bound without relying on host names.
    private readonly string workerId = $"foundation-operation-delivery-{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Foundation operation-delivery dispatcher {WorkerId} starting.", workerId);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var currentOptions = options.CurrentValue;
                if (currentOptions.Enabled)
                {
                    await DispatchDueItemsAsync(currentOptions, stoppingToken);
                }

                await Task.Delay(
                    TimeSpan.FromMilliseconds(currentOptions.PollIntervalMilliseconds),
                    stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                // Do not include exception content: configuration or provider
                // failures can carry data that is not safe worker diagnostics.
                logger.LogWarning(
                    "Foundation operation-delivery dispatcher {WorkerId} encountered a loop fault and will retry after the bounded recovery delay.",
                    workerId);

                try
                {
                    await Task.Delay(FaultRecoveryBackoff, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
            }
        }
    }

    private async Task DispatchDueItemsAsync(
        FoundationOperationDeliveryDispatchOptions currentOptions,
        CancellationToken stoppingToken)
    {
        for (var processed = 0;
             processed < currentOptions.MaxItemsPerPoll && !stoppingToken.IsCancellationRequested;
             processed++)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var processor = scope.ServiceProvider.GetRequiredService<IFoundationOperationDeliveryOutboxProcessor>();
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            var result = await processor.ProcessNextAsync(
                workerId,
                nowUtc,
                nowUtc.AddSeconds(currentOptions.LeaseDurationSeconds),
                stoppingToken);
            if (result is null)
            {
                return;
            }
        }
    }
}
