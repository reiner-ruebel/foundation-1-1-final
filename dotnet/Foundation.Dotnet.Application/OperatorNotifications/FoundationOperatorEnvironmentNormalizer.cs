namespace Foundation.Dotnet.Application.OperatorNotifications;

public static class FoundationOperatorEnvironmentNormalizer
{
    public static FoundationOperatorEnvironmentMode Normalize(string? environmentName)
    {
        if (string.IsNullOrWhiteSpace(environmentName))
        {
            return FoundationOperatorEnvironmentMode.Unknown;
        }

        var value = environmentName.Trim();

        if (value.Equals("Dev", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("Development", StringComparison.OrdinalIgnoreCase))
        {
            return FoundationOperatorEnvironmentMode.Development;
        }

        if (value.Equals("Sandbox", StringComparison.OrdinalIgnoreCase))
        {
            return FoundationOperatorEnvironmentMode.Sandbox;
        }

        if (value.Equals("Production", StringComparison.OrdinalIgnoreCase))
        {
            return FoundationOperatorEnvironmentMode.Production;
        }

        return FoundationOperatorEnvironmentMode.Other;
    }
}
