using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Foundation.Dotnet.Hosting.BackgroundJobs;

internal sealed class FoundationBackgroundJobWorker(
    IServiceScopeFactory scopeFactory,
    IBackgroundJobStore store,
    IBackgroundJobHandlerRegistry registry,
    IOptionsMonitor<FoundationBackgroundJobOptions> options,
    IHostEnvironment environment,
    IFoundationAmbientExecutionContextAccessor ambientExecutionContext,
    ILogger<FoundationBackgroundJobWorker> logger,
    string? dispatchJobType = null) : BackgroundService
{
    private readonly string workerId = string.IsNullOrWhiteSpace(options.CurrentValue.WorkerId)
        ? $"{Environment.MachineName}-{Guid.NewGuid():N}"
        : options.CurrentValue.WorkerId;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Foundation background job worker {WorkerId} starting.", workerId);

        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var activeJobs = new List<Task>();
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                foreach (var finished in activeJobs.Where(task => task.IsCompleted).ToArray())
                {
                    activeJobs.Remove(finished);
                    await finished;
                }

                var currentOptions = options.CurrentValue;
                var dispatchEnabled = dispatchJobType is null ? currentOptions.Enabled : !currentOptions.Enabled;
                var capacity = dispatchJobType is null ? currentOptions.MaxConcurrentJobs : 1;
                while (dispatchEnabled && activeJobs.Count < capacity && !stoppingToken.IsCancellationRequested)
                {
                    var now = DateTime.UtcNow;
                    var leaseEnd = now.AddSeconds(currentOptions.LeaseDurationSeconds);
                    var job = dispatchJobType is null
                        ? await store.ClaimNextAsync(workerId, now, leaseEnd, stoppingToken)
                        : await store.ClaimNextOfTypeAsync(dispatchJobType, workerId, now, leaseEnd, stoppingToken);
                    if (job is null) break;

                    activeJobs.Add(ExecuteJobAsync(job, currentOptions, lifetime.Token));
                }
                await DelayAsync(currentOptions, stoppingToken);
            }
        }
        finally
        {
            await lifetime.CancelAsync();
            await Task.WhenAll(activeJobs);
        }
    }

    internal async Task ExecuteJobAsync(
        BackgroundJobRuntimeItem job,
        FoundationBackgroundJobOptions currentOptions,
        CancellationToken stoppingToken)
    {
        using var jobCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var heartbeatTask = RunHeartbeatAsync(job, currentOptions, jobCancellation);
        var cancellationTask = WatchCancellationAsync(job.Id, jobCancellation, stoppingToken);

        try
        {
            if (job.HasInvalidImpersonationContext)
            {
                throw new UnauthorizedAccessException(
                    "The durable impersonation execution context is incomplete.");
            }

            job.ExecutionContext.EnsureValid();
            ambientExecutionContext.Current = job.ExecutionContext;
            var descriptor = registry.Find(job.JobType)
                ?? throw new InvalidOperationException($"No Foundation background job handler is registered for job type '{job.JobType}'.");

            if (await store.IsCancellationRequestedAsync(job.Id, jobCancellation.Token))
            {
                await jobCancellation.CancelAsync();
                jobCancellation.Token.ThrowIfCancellationRequested();
            }

            var payload = JsonSerializer.Deserialize(
                job.PayloadJson,
                descriptor.PayloadType,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new InvalidOperationException($"Could not deserialize payload for job type '{job.JobType}'.");

            await using var scope = scopeFactory.CreateAsyncScope();
            if (job.ExecutionContext.ImpersonationContext is not null)
            {
                var policy = scope.ServiceProvider
                    .GetRequiredService<IFoundationImpersonatedBackgroundJobPolicy>();
                if (!await policy.CanExecuteAsync(
                        new FoundationImpersonatedBackgroundJobAuthorizationRequest(
                            job.Id,
                            job.JobType,
                            job.PayloadJson,
                            job.ExecutionContext),
                        jobCancellation.Token))
                {
                    throw new UnauthorizedAccessException(
                        "The impersonated background operation is not currently authorized.");
                }
            }

            var handlerInterface = typeof(IBackgroundJobHandler<>).MakeGenericType(descriptor.PayloadType);
            var operationHandlerInterface = typeof(IBackgroundOperationHandler<>).MakeGenericType(descriptor.PayloadType);
            var handler = scope.ServiceProvider.GetRequiredService(descriptor.HandlerType);
            Task? task;
            if (operationHandlerInterface.IsInstanceOfType(handler))
            {
                var operation = store.CreateOperationContext(job, workerId, jobCancellation.Token);
                var method = operationHandlerInterface.GetMethod(nameof(IBackgroundOperationHandler<object>.ExecuteAsync))
                    ?? throw new InvalidOperationException($"Operation handler '{descriptor.HandlerType.FullName}' is missing ExecuteAsync.");
                task = (Task?)method.Invoke(handler, [payload, operation, jobCancellation.Token]);
            }
            else
            {
                var reporter = store.CreateReporter(job.Id);
                var method = handlerInterface.GetMethod(nameof(IBackgroundJobHandler<object>.ExecuteAsync))
                    ?? throw new InvalidOperationException($"Handler '{descriptor.HandlerType.FullName}' is missing ExecuteAsync.");
                task = (Task?)method.Invoke(handler, [payload, reporter, jobCancellation.Token]);
            }

            if (task is null)
            {
                throw new InvalidOperationException($"Handler '{descriptor.HandlerType.FullName}' did not return a Task.");
            }

            await task;
            if (!await store.MarkSucceededAsync(
                    job.Id,
                    workerId,
                    job.LeaseToken,
                    result: null,
                    DateTime.UtcNow,
                    CancellationToken.None))
            {
                logger.LogWarning(
                    "Foundation background job {JobId} completed after its fenced lease was lost; its stale terminal transition was rejected.",
                    job.Id);
            }
        }
        catch (Exception exception) when (IsCancellation(exception) && !stoppingToken.IsCancellationRequested)
        {
            if (!await store.MarkCancelledAsync(job.Id, workerId, job.LeaseToken, DateTime.UtcNow, CancellationToken.None))
            {
                logger.LogWarning(
                    "Foundation background job {JobId} observed cancellation after its fenced lease was lost; its stale transition was rejected.",
                    job.Id);
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            var unwrapped = Unwrap(exception);
            logger.LogError(
                unwrapped,
                "Foundation background job {JobId} of type {JobType} failed on attempt {AttemptCount}.",
                job.Id,
                job.JobType,
                job.AttemptCount);

            if (!await store.MarkFailedAsync(
                job.Id,
                workerId,
                job.LeaseToken,
                unwrapped,
                ShouldStoreStackTrace(currentOptions),
                [.. currentOptions.RetryDelaysSeconds],
                DateTime.UtcNow,
                CancellationToken.None))
            {
                logger.LogWarning(
                    "Foundation background job {JobId} failed after its fenced lease was lost; its stale transition was rejected.",
                    job.Id);
            }
        }
        finally
        {
            ambientExecutionContext.Current = null;
            await jobCancellation.CancelAsync();
            await IgnoreCancellationAsync(heartbeatTask);
            await IgnoreCancellationAsync(cancellationTask);
        }
    }

    private async Task RunHeartbeatAsync(
        BackgroundJobRuntimeItem job,
        FoundationBackgroundJobOptions currentOptions,
        CancellationTokenSource jobCancellation)
    {
        var interval = TimeSpan.FromSeconds(currentOptions.HeartbeatIntervalSeconds);

        while (!jobCancellation.IsCancellationRequested)
        {
            await Task.Delay(interval, jobCancellation.Token);
            var now = DateTime.UtcNow;
            var renewed = await store.HeartbeatAsync(
                job.Id,
                workerId,
                job.LeaseToken,
                now,
                now.AddSeconds(currentOptions.LeaseDurationSeconds),
                writeEvent: false,
                CancellationToken.None);
            if (!renewed)
            {
                logger.LogWarning(
                    "Foundation background job {JobId} lost its fenced lease while heartbeating; stopping the stale handler.",
                    job.Id);
                await jobCancellation.CancelAsync();
                return;
            }
        }
    }

    private async Task WatchCancellationAsync(
        Guid jobId,
        CancellationTokenSource jobCancellation,
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested && !jobCancellation.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), jobCancellation.Token);
            if (await store.IsCancellationRequestedAsync(jobId, jobCancellation.Token))
            {
                await jobCancellation.CancelAsync();
                return;
            }
        }
    }

    private bool ShouldStoreStackTrace(FoundationBackgroundJobOptions currentOptions) =>
        currentOptions.StoreExceptionStackTrace ||
        (currentOptions.StoreExceptionStackTraceInDevelopment &&
         (environment.IsDevelopment() || environment.IsStaging()));

    private static bool IsCancellation(Exception exception) =>
        Unwrap(exception) is OperationCanceledException or TaskCanceledException;

    private static Exception Unwrap(Exception exception)
    {
        if (exception is System.Reflection.TargetInvocationException invocationException &&
            invocationException.InnerException is not null)
        {
            return Unwrap(invocationException.InnerException);
        }

        if (exception is AggregateException aggregateException && aggregateException.InnerExceptions.Count == 1)
        {
            return Unwrap(aggregateException.InnerExceptions[0]);
        }

        return exception;
    }

    private static async Task IgnoreCancellationAsync(Task task)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static Task DelayAsync(
        FoundationBackgroundJobOptions currentOptions,
        CancellationToken stoppingToken) =>
        Task.Delay(TimeSpan.FromSeconds(currentOptions.PollIntervalSeconds), stoppingToken);
}
