namespace Foundation.Dotnet.Infrastructure.Delivery;

internal static class FoundationDeliverySecretResolver
{
    public static string? Resolve(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        var trimmed = value.Trim();
        if (trimmed.StartsWith("${", StringComparison.Ordinal) &&
            trimmed.EndsWith("}", StringComparison.Ordinal) &&
            trimmed.Length > 3)
        {
            return Environment.GetEnvironmentVariable(trimmed[2..^1]);
        }

        return trimmed;
    }
}
