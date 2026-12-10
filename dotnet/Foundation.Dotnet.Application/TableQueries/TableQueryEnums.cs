namespace Foundation.Dotnet.Application.TableQueries;

public enum TableFieldDataType
{
    String = 1,
    Integer = 2,
    Long = 3,
    Decimal = 4,
    Boolean = 5,
    Date = 6,
    DateTime = 7,
    Guid = 8,
    Json = 9,
    Other = 99
}

public enum TableFilterOperator
{
    Equals = 1,
    NotEquals = 2,
    Contains = 3,
    StartsWith = 4,
    EndsWith = 5,
    GreaterThan = 6,
    GreaterOrEqual = 7,
    LessThan = 8,
    LessOrEqual = 9,
    In = 10,
    NotIn = 11,
    IsNull = 12,
    IsNotNull = 13,
    Between = 14
}

public enum TableSortDirection
{
    Asc = 1,
    Desc = 2
}

public enum TableQueryProcessingMode
{
    ServerSide = 1,
    SmallTableInMemoryAllowed = 2,
    Mixed = 3
}
