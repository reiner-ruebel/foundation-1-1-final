using Foundation.Dotnet.Application.Exports;
using Foundation.Dotnet.Infrastructure.Exports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Foundation.Dotnet.Hosting.Exports;

public static class FoundationExportServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationExports(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        FoundationPdfExportRuntime.EnsureInitialized();
        services.TryAddScoped<IExcelWorkbookWriter, OpenXmlExcelWorkbookWriter>();
        services.TryAddScoped<IPdfDocumentWriter, MigraDocPdfDocumentWriter>();

        return services;
    }
}
