using Foundation.Dotnet.Application.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace Foundation.Dotnet.Hosting.Endpoints;

public static class ExceptionToProblemMapper
{
    public static ProblemDetails Map(Exception exception, HttpContext httpContext, string? traceId = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(httpContext);

        var problem = exception switch
        {
            FoundationProblemException foundationProblem => new ProblemDetails
            {
                Status = foundationProblem.StatusCode,
                Title = foundationProblem.Title,
                Detail = foundationProblem.Message,
                Type = foundationProblem.Type,
                Instance = httpContext.Request.Path
            }.WithExtensions(foundationProblem.Extensions),
            ArgumentException or ArgumentNullException => new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid request",
                Detail = exception.Message,
                Type = "https://foundation.dotnet/problems/bad-request",
                Instance = httpContext.Request.Path
            },
            BadHttpRequestException badHttpRequest => new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid request",
                Detail = badHttpRequest.Message,
                Type = "https://foundation.dotnet/problems/bad-request",
                Instance = httpContext.Request.Path
            },
            JsonException jsonException => new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid JSON request body",
                Detail = jsonException.Message,
                Type = "https://foundation.dotnet/problems/invalid-json",
                Instance = httpContext.Request.Path
            },
            OperationCanceledException => new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Request cancelled",
                Detail = "The request was cancelled.",
                Type = "https://foundation.dotnet/problems/request-cancelled",
                Instance = httpContext.Request.Path
            },
            _ => new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Unexpected error",
                Detail = "An unexpected error occurred. Please try again later.",
                Type = "https://foundation.dotnet/problems/internal-server-error",
                Instance = httpContext.Request.Path
            }
        };

        problem.Extensions["traceId"] = traceId ?? httpContext.TraceIdentifier;
        problem.Extensions["timestampUtc"] = DateTime.UtcNow;

        return problem;
    }

    private static ProblemDetails WithExtensions(
        this ProblemDetails problem,
        IReadOnlyDictionary<string, object?>? extensions)
    {
        if (extensions is null)
        {
            return problem;
        }

        foreach (var extension in extensions)
        {
            problem.Extensions[extension.Key] = extension.Value;
        }

        return problem;
    }
}
