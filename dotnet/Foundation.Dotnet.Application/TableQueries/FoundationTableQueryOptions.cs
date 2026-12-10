namespace Foundation.Dotnet.Application.TableQueries;

public sealed class FoundationTableQueryOptions
{
    public const string SectionName = "Foundation:TableQueries";

    public bool Enabled { get; set; } = true;

    public int DefaultTake { get; set; } = 100;

    public int MaxTake { get; set; } = 1000;

    public int MaxFilterValues { get; set; } = 100;

    public int MaxFilterValueLength { get; set; } = 512;

    public int MaxExportRows { get; set; } = 1_000_000;
}
