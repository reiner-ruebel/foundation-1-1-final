using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Hosting.TableQueries;

internal sealed class FoundationTableImportHandlerRegistry(
    IEnumerable<ITableImportHandler> handlers,
    ITableQueryProviderRegistry tableRegistry,
    ITableValueValidationService validationService,
    ITableValueBatchValidatorRegistry validatorRegistry) : ITableImportHandlerRegistry
{
    private readonly IReadOnlyDictionary<string, ITableImportHandler> handlersByKey = handlers
        .GroupBy(handler => handler.TableKey, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(
            group => group.Key,
            group => group.First(),
            StringComparer.OrdinalIgnoreCase);

    public ITableImportHandler? GetHandler(string tableKey)
    {
        var handler = handlersByKey.GetValueOrDefault(tableKey);
        return handler is null
            ? null
            : new FoundationTableValueValidatingImportHandler(
                handler,
                tableRegistry,
                validationService,
                validatorRegistry);
    }
}
