using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Reflection;

namespace Foundation.Dotnet.Hosting.Endpoints;

public static class EndpointWrapper
{
    public static async Task<Results<Ok<T>, ProblemHttpResult>> HandleOkAsync<T>(
        Func<CancellationToken, Task<T>> action,
        HttpContext httpContext,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            var result = await action(cancellationToken);
            return TypedResults.Ok(result);
        }
        catch (Exception exception) when (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
        {
            return TypedResults.Problem(ExceptionToProblemMapper.Map(exception, httpContext));
        }
        catch (Exception exception)
        {
            var unwrapped = Unwrap(exception);
            var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
            var exceptionType = unwrapped.GetType().Name;
            var problem = ExceptionToProblemMapper.Map(unwrapped, httpContext, traceId);
            var statusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

            using (logger.BeginScope(new Dictionary<string, object?>
            {
                ["TraceId"] = traceId,
                ["RequestPath"] = httpContext.Request.Path.Value,
                ["RequestMethod"] = httpContext.Request.Method,
                ["User"] = httpContext.User?.Identity?.Name ?? "anonymous",
                ["ClientKey"] = ResolveClientKey(httpContext)
            }))
            {
                if (statusCode >= StatusCodes.Status500InternalServerError)
                {
                    logger.LogError(
                        unwrapped,
                        "Unhandled exception {ExceptionType} for {Method} {Path}. TraceId={TraceId}",
                        exceptionType,
                        httpContext.Request.Method,
                        httpContext.Request.Path,
                        traceId);
                }
                else
                {
                    logger.LogWarning(
                        unwrapped,
                        "Handled exception {ExceptionType} for {Method} {Path}. TraceId={TraceId}",
                        exceptionType,
                        httpContext.Request.Method,
                        httpContext.Request.Path,
                        traceId);
                }
            }

            return TypedResults.Problem(problem);
        }
    }

    private static Exception Unwrap(Exception exception)
    {
        if (exception is TargetInvocationException invocationException && invocationException.InnerException is not null)
        {
            return Unwrap(invocationException.InnerException);
        }

        if (exception is AggregateException aggregateException && aggregateException.InnerExceptions.Count == 1)
        {
            return Unwrap(aggregateException.InnerExceptions[0]);
        }

        return exception;
    }

    private static string ResolveClientKey(HttpContext httpContext)
    {
        if (httpContext.Request.Headers.TryGetValue("X-Client-Key", out var clientKey) &&
            !string.IsNullOrWhiteSpace(clientKey))
        {
            return clientKey.ToString();
        }

        return "unknown";
    }
}
