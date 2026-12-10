using Foundation.Dotnet.Application.TableQueries;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.TableQueries;

public sealed class SampleTableQueryProvider(
    IOptions<FoundationTableQueryOptions> options) : ITableQueryProvider
{
    public const string Key = "foundation.sample-table";
    private const int MaxMaterializedRows = 100;

    private static readonly IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows =
    [
        new Dictionary<string, object?> { ["id"] = 1, ["country"] = "GB", ["name"] = "United Kingdom", ["active"] = true, ["score"] = 91m },
        new Dictionary<string, object?> { ["id"] = 2, ["country"] = "IE", ["name"] = "Ireland", ["active"] = true, ["score"] = 88m },
        new Dictionary<string, object?> { ["id"] = 3, ["country"] = "FR", ["name"] = "France", ["active"] = false, ["score"] = 76m }
    ];

    public string TableKey => Key;

    public Task<TableDefinitionDto> GetDefinitionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GetDefinition(options.Value));

    public Task<TableQueryResultDto> QueryAsync(
        TableQueryRequest request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(TableQueryProcessor.Apply(GetDefinition(options.Value), Rows, request, options.Value));

    private static TableDefinitionDto GetDefinition(FoundationTableQueryOptions tableOptions) =>
        new(
            Key,
            "Foundation Sample Table",
            [
                new("id", "Id", TableFieldDataType.Integer, IsKey: true),
                new("country", "Country", TableFieldDataType.String),
                new("name", "Name", TableFieldDataType.String),
                new("active", "Active", TableFieldDataType.Boolean),
                new("score", "Score", TableFieldDataType.Decimal)
            ],
            CanExport: true,
            KeyFields: ["id"],
            Processing: new(
                TableQueryProcessingMode.SmallTableInMemoryAllowed,
                MaxMaterializedRows),
            SearchEnabled: true,
            SearchFields: ["country", "name"],
            StableSort: [new() { Field = "id" }],
            Paging: new(tableOptions.DefaultTake, tableOptions.MaxTake));
}
