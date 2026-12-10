namespace Foundation.Dotnet.OpenApi.Abstractions;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class ExcludeFromOpenApiAttribute : Attribute
{
}
