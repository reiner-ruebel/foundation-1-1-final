namespace Foundation.Dotnet.Application.Audit;

public sealed class FoundationDatabaseOptions
{
    public const string SectionName = "Foundation:Database";

    public string ConnectionStringName { get; set; } = "Default";
}
