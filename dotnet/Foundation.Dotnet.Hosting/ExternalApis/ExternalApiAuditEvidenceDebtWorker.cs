using Foundation.Dotnet.Application.ExternalApis;
using Foundation.Dotnet.Infrastructure.ExternalApis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Foundation.Dotnet.Hosting.ExternalApis;

internal sealed class ExternalApiAuditEvidenceDebtWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ExternalApiAuditEvidenceDebtWorker> logger) : BackgroundService
{
    private static readonly TimeSpan FaultRecoveryDelay = TimeSpan.FromSeconds(1);
    private readonly string workerId = $"foundation-external-audit-{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessDueAsync(stoppingToken);
                await Task.Delay(ExternalApiAuditEvidenceDebtPolicy.DefaultPollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                logger.LogWarning(
                    "Foundation outbound audit evidence-debt worker {WorkerId} encountered a safe loop fault.",
                    workerId);
                try
                {
                    await Task.Delay(FaultRecoveryDelay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
            }
        }
    }

    private async Task ProcessDueAsync(CancellationToken stoppingToken)
    {
        await using (var cleanupScope = scopeFactory.CreateAsyncScope())
        {
            var debtStore = cleanupScope.ServiceProvider.GetRequiredService<IExternalApiAuditEvidenceDebtStore>();
            await debtStore.ExpirePayloadsAsync(
                ExternalApiAuditEvidenceDebtPolicy.DefaultMaximumItemsPerPoll,
                stoppingToken);
        }

        for (var processed = 0;
             processed < ExternalApiAuditEvidenceDebtPolicy.DefaultMaximumItemsPerPoll && !stoppingToken.IsCancellationRequested;
             processed++)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var processor = scope.ServiceProvider.GetRequiredService<ExternalApiAuditEvidenceDebtProcessor>();
            if (!await processor.ProcessNextAsync(workerId, stoppingToken))
            {
                return;
            }
        }
    }
}
