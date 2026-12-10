using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Foundation.Dotnet.Hosting.Endpoints;

public static class EndpointConventions
{
    public static RouteHandlerBuilder WithStandardProblemResponses<TSuccess>(
        this RouteHandlerBuilder builder,
        int successStatusCode = StatusCodes.Status200OK)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder
            .Produces<TSuccess>(successStatusCode)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError);
    }

    public static RouteHandlerBuilder MapFoundationPost<TRequest, TResponse, TService>(
        this RouteGroupBuilder group,
        string pattern,
        Func<TService, TRequest, CancellationToken, Task<TResponse>> handler)
        where TService : notnull
        where TRequest : class
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        ArgumentNullException.ThrowIfNull(handler);

        return group.MapPost(
                pattern,
                (TRequest request, TService service, HttpContext httpContext, ILogger<TService> logger, CancellationToken ct) =>
                    EndpointWrapper.HandleOkAsync(
                        token => handler(service, request, token),
                        httpContext,
                        logger,
                        ct))
            .WithStandardProblemResponses<TResponse>();
    }
}
