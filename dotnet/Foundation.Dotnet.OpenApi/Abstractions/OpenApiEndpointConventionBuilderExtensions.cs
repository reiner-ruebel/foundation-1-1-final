using Microsoft.AspNetCore.Builder;

namespace Foundation.Dotnet.OpenApi.Abstractions;

public static class OpenApiEndpointConventionBuilderExtensions
{
    public static TBuilder ExcludeFromOpenApi<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Add(endpointBuilder =>
        {
            endpointBuilder.Metadata.Add(new ExcludeFromOpenApiAttribute());
        });

        return builder;
    }
}
