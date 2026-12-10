using Foundation.Dotnet.Application.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.Validation;

public static class ValidationEndpointExtensions
{
    public static RouteHandlerBuilder WithValidation<TRequest>(
        this RouteHandlerBuilder builder)
        where TRequest : class
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddEndpointFilter(static async (context, next) =>
        {
            var request = context.Arguments.OfType<TRequest>().FirstOrDefault();
            if (request is null)
            {
                return await next(context);
            }

            var validator = context.HttpContext.RequestServices.GetService<IValidator<TRequest>>();
            if (validator is null)
            {
                return await next(context);
            }

            var errors = validator.Validate(request);
            if (errors.Count == 0)
            {
                return await next(context);
            }

            return Results.ValidationProblem(
                errors.ToDictionary(),
                statusCode: StatusCodes.Status422UnprocessableEntity,
                extensions: new Dictionary<string, object?>
                {
                    ["traceId"] = context.HttpContext.TraceIdentifier,
                    ["timestampUtc"] = DateTime.UtcNow
                });
        });

        return builder;
    }
}
