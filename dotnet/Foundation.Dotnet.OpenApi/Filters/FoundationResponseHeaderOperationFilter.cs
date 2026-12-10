using Foundation.Dotnet.Application.OpenApi;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Globalization;

namespace Foundation.Dotnet.OpenApi.Filters;

internal sealed class FoundationResponseHeaderOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(context);

        if (operation.Responses is not { } responses)
        {
            return;
        }

        var headers = context.ApiDescription.ActionDescriptor.EndpointMetadata
            .OfType<FoundationOpenApiResponseHeaderAttribute>();

        foreach (var header in headers)
        {
            if (!responses.TryGetValue(header.StatusCode.ToString(CultureInfo.InvariantCulture), out var response) ||
                response is not OpenApiResponse openApiResponse)
            {
                continue;
            }

            openApiResponse.Headers ??= new Dictionary<string, IOpenApiHeader>(StringComparer.OrdinalIgnoreCase);
            openApiResponse.Headers[header.Name] = new OpenApiHeader
            {
                Description = header.Description,
                Required = header.Required,
                Schema = new OpenApiSchema
                {
                    Type = Enum.Parse<JsonSchemaType>(header.Type, ignoreCase: true),
                    Format = header.Format
                }
            };
        }
    }
}
