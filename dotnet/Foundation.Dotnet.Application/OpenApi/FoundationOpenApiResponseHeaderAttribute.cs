namespace Foundation.Dotnet.Application.OpenApi;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
public sealed class FoundationOpenApiResponseHeaderAttribute(
    int statusCode,
    string name,
    string description,
    string type = "string",
    string? format = null,
    bool required = false) : Attribute
{
    public int StatusCode { get; } = statusCode;

    public string Name { get; } = name;

    public string Description { get; } = description;

    public string Type { get; } = type;

    public string? Format { get; } = format;

    public bool Required { get; } = required;
}
