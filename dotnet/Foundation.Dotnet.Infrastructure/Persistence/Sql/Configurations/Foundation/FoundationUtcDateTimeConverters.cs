using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal static class FoundationUtcDateTimeConverters
{
    public static ValueConverter<DateTime, DateTime> Required { get; } = new(
        value => value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public static ValueConverter<DateTime?, DateTime?> Optional { get; } = new(
        value => value,
        value => value.HasValue
            ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)
            : value);
}
