namespace Foundation.Dotnet.Application.Cache;

public sealed class FoundationCacheOptions
{
    public const string SectionName = "Foundation:Cache";

    public bool Enabled { get; set; } = true;

    public FoundationCacheMode DefaultMode { get; set; } = FoundationCacheMode.Memory;

    public string DefaultScope { get; set; } = "Default";

    public int? DefaultAbsoluteExpirationSeconds { get; set; }

    public int? DefaultSlidingExpirationSeconds { get; set; }

    public FoundationSqlCacheOptions Sql { get; set; } = new();

    public FoundationMemoryCacheOptions Memory { get; set; } = new();

    public FoundationCompositeCacheOptions Composite { get; set; } = new();
}

public sealed class FoundationSqlCacheOptions
{
    public bool Enabled { get; set; } = true;

    public bool UpdateAccessMetadataOnRead { get; set; } = true;

    public int MaxJsonContentBytes { get; set; } = 1048576;
}

public sealed class FoundationMemoryCacheOptions
{
    public bool Enabled { get; set; } = true;

    public long? SizeLimit { get; set; }
}

public sealed class FoundationCompositeCacheOptions
{
    public bool Enabled { get; set; } = true;

    public bool PromoteSqlHitsToMemory { get; set; } = true;
}
