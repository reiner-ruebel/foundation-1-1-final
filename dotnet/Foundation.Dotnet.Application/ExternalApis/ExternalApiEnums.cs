namespace Foundation.Dotnet.Application.ExternalApis;

public enum ExternalApiAuthMode
{
    None = 1,
    ApiKeyHeader = 2,
    ApiKeyQuery = 3,
    Basic = 4,
    BearerStaticToken = 5,
    BearerTokenEndpoint = 6,
    TotpLogin = 7,
    Custom = 99
}

public enum TotpSecretEncoding
{
    Base32 = 1,
    Utf8 = 2,
    Hex = 3
}

public enum TotpAlgorithm
{
    // Preserve the existing serialized value for SHA-512 profiles.
    SHA512 = 3
}
