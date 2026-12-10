namespace Foundation.Dotnet.Application.Cache;

public enum FoundationCacheMode
{
    Memory = 1,
    Sql = 2,
    Composite = 3
}

public enum FoundationCacheStatus
{
    Active = 1,
    Expired = 2,
    Invalidated = 3,
    Failed = 4
}
