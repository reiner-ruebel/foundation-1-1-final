using Foundation.Dotnet.OpenApi.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.OpenApi.Extensions;

public static class OpenApiApplicationBuilderExtensions
{
    public static WebApplication UseFoundationOpenApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = app.Services
            .GetRequiredService<IOptions<FoundationOpenApiOptions>>()
            .Value;

        if (!options.Enabled)
        {
            return app;
        }

        app.UseSwagger();

        if (options.EnableSwaggerUi)
        {
            app.UseSwaggerUI(swagger =>
            {
                swagger.SwaggerEndpoint(
                    $"/swagger/{options.DocumentName}/swagger.json",
                    $"{options.Title} {options.Version}");
            });
        }

        return app;
    }
}
